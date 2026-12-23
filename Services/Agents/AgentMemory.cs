using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Agents;

/// <summary>One long-term fact, e.g. "User works in the Finance team", with its embedding.</summary>
public record MemoryFact(string Text, float[] Vector, DateTimeOffset SavedAt);

/// <summary>One chat message in short-term memory.</summary>
public class ChatLine
{
    public ChatLine(string role, string text)
    {
        Role = role;
        Text = text;
    }

    public string Role { get; }
    public string Text { get; }
}

/// <summary>The short-term memory of one user: the recent messages and a summary of older ones.</summary>
public class Conversation
{
    /// <summary>Lets only one message per user be handled at a time.</summary>
    public SemaphoreSlim Gate { get; } = new SemaphoreSlim(1, 1);

    public List<ChatLine> Messages { get; } = new List<ChatLine>();

    public string Summary { get; set; } = "";
}

/// <summary>
/// 7.5 storage.
/// SHORT-TERM: the current conversation, in RAM, lost on restart.
/// LONG-TERM: facts about the user, in a JSON file, found again by meaning (embeddings).
/// </summary>
public class AgentMemoryStore
{
    private const int MaxFactsPerUser = 100;

    // "my password is ...": the user is GIVING a secret.
    private static readonly Regex GivenSecret = new Regex(
        @"\bmy\b.{0,30}\b(password|passcode|pin|otp|api[ _-]?key|secret|card number)\b.{0,15}(\bis\b|[:=])\s*\S",
        RegexOptions.IgnoreCase);

    // Any secret-looking word, used before a fact is saved.
    private static readonly Regex Secret = new Regex(
        @"password|passcode|\bpin\b|\botp\b|api[ _-]?key|secret|card number|\b\d{12,}\b",
        RegexOptions.IgnoreCase);

    private readonly ConcurrentDictionary<string, Conversation> _conversations = new ConcurrentDictionary<string, Conversation>();
    private readonly SemaphoreSlim _fileGate = new SemaphoreSlim(1, 1);
    private readonly Dictionary<string, List<MemoryFact>> _facts;
    private readonly string _file;

    public AgentMemoryStore(IOptions<AgentOptions> options, IHostEnvironment environment)
    {
        _file = Path.Combine(environment.ContentRootPath, options.Value.MemoryFile);
        _facts = new Dictionary<string, List<MemoryFact>>();

        // Load what was saved before the last restart.
        if (File.Exists(_file))
        {
            var json = File.ReadAllText(_file);
            var saved = JsonSerializer.Deserialize<Dictionary<string, List<MemoryFact>>>(json);

            if (saved != null)
            {
                _facts = saved;
            }
        }
    }

    public Conversation Conversation(string userId)
    {
        return _conversations.GetOrAdd(userId, _ => new Conversation());
    }

    public async Task<List<MemoryFact>> FactsAsync(string userId, CancellationToken ct)
    {
        await _fileGate.WaitAsync(ct);

        try
        {
            if (_facts.TryGetValue(userId, out var facts))
            {
                return new List<MemoryFact>(facts); // a copy, so the caller cannot change ours
            }

            return new List<MemoryFact>();
        }
        finally
        {
            _fileGate.Release();
        }
    }

    /// <summary>Saves a fact. Returns false when it is a duplicate or looks like a secret.</summary>
    public async Task<bool> SaveAsync(string userId, string text, float[] vector, CancellationToken ct)
    {
        if (LooksSecret(text))
        {
            return false;
        }

        await _fileGate.WaitAsync(ct);

        try
        {
            if (!_facts.TryGetValue(userId, out var facts))
            {
                facts = new List<MemoryFact>();
                _facts[userId] = facts;
            }

            // Almost the same meaning as a fact we already have: do not save it twice.
            foreach (var existing in facts)
            {
                if (Cosine(existing.Vector, vector) > 0.95)
                {
                    return false;
                }
            }

            facts.Add(new MemoryFact(text, vector, DateTimeOffset.UtcNow));

            // Full: forget the oldest fact.
            if (facts.Count > MaxFactsPerUser)
            {
                facts.RemoveAt(0);
            }

            await WriteFileAsync();
            return true;
        }
        finally
        {
            _fileGate.Release();
        }
    }

    /// <summary>Forgets everything about a user: the conversation and the saved facts.</summary>
    public async Task ForgetAsync(string userId, CancellationToken ct)
    {
        _conversations.TryRemove(userId, out _);

        await _fileGate.WaitAsync(ct);

        try
        {
            if (_facts.Remove(userId))
            {
                await WriteFileAsync();
            }
        }
        finally
        {
            _fileGate.Release();
        }
    }

    private async Task WriteFileAsync()
    {
        var folder = Path.GetDirectoryName(_file);

        if (folder != null)
        {
            Directory.CreateDirectory(folder);
        }

        // Write to a temporary file, then swap: a crash cannot leave half a file.
        var temporaryFile = _file + ".tmp";
        await File.WriteAllTextAsync(temporaryFile, JsonSerializer.Serialize(_facts));
        File.Move(temporaryFile, _file, true);
    }

    public static bool LooksSecret(string text)
    {
        return Secret.IsMatch(text);
    }

    /// <summary>"My password is X" (but not a question about passwords).</summary>
    public static bool SharesSecret(string text)
    {
        return GivenSecret.IsMatch(text);
    }

    /// <summary>How similar two meanings are: 1 = the same, 0 = unrelated.</summary>
    public static double Cosine(float[] a, float[] b)
    {
        if (a.Length == 0 || a.Length != b.Length)
        {
            return 0;
        }

        double dot = 0;
        double lengthA = 0;
        double lengthB = 0;

        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            lengthA += a[i] * a[i];
            lengthB += b[i] * b[i];
        }

        if (lengthA == 0 || lengthB == 0)
        {
            return 0;
        }

        return dot / Math.Sqrt(lengthA * lengthB);
    }
}

/// <summary>7.5 Agent memory: a chat agent that remembers the conversation and the user.</summary>
public class MemoryAgent
{
    // With this many facts or fewer, every fact is shown to the model.
    private const int SmallMemory = 10;

    private static readonly Regex Word = new Regex(@"[\p{L}\d]{3,}");

    // Words that say nothing about the user, ignored when checking a fact.
    private static readonly HashSet<string> FillerWords = new HashSet<string>
    {
        "user", "users", "name", "works", "the", "has", "and"
    };

    private readonly AgentLlm _llm;
    private readonly AgentToolbox _tools;
    private readonly AgentWriter _writer;
    private readonly AgentRun _run;
    private readonly AgentMemoryStore _store;
    private readonly IEmbeddingService _embeddings;
    private readonly AgentOptions _options;

    public MemoryAgent(
        AgentLlm llm,
        AgentToolbox tools,
        AgentWriter writer,
        AgentRun run,
        AgentMemoryStore store,
        IEmbeddingService embeddings,
        IOptions<AgentOptions> options)
    {
        _llm = llm;
        _tools = tools;
        _writer = writer;
        _run = run;
        _store = store;
        _embeddings = embeddings;
        _options = options.Value;
    }

    private class Understanding
    {
        public string Type { get; set; } = "";
        public string Question { get; set; } = "";
    }

    private class Extracted
    {
        public List<string>? Facts { get; set; }
    }

    private class ScoredFact
    {
        public string Text { get; set; } = "";
        public double Score { get; set; }
    }

    public async Task<AgentResult> ChatAsync(string userId, string message, CancellationToken ct)
    {
        using var span = _run.StartSpan("MemoryAgent");

        // A secret is refused before it reaches the model, the history or the file.
        if (AgentMemoryStore.SharesSecret(message))
        {
            _run.Step("guard", "The message contains a secret; nothing was stored");
            return _run.Finish("7.5 Memory", "Please don't share passwords or other secrets. I did not keep that message.");
        }

        var conversation = _store.Conversation(userId);
        await conversation.Gate.WaitAsync(ct); // one message at a time per user

        try
        {
            // 1. RECALL long-term facts related to this message.
            var recalled = await RecallAsync(userId, message, ct);

            if (recalled.Count == 0)
            {
                _run.Step("recall", "Nothing relevant in long-term memory");
            }
            else
            {
                _run.Step("recall", string.Join(" | ", recalled));
            }

            // 2. Put long-term and short-term memory together as text for the model.
            var memory = BuildMemoryText(conversation, recalled);

            // 3. UNDERSTAND the message: what kind is it, and what does "it"/"that" refer to?
            var understood = await _llm.JsonAsync<Understanding>(
                """
                Classify the user's new message and rewrite it so it makes sense on its own.
                type is one of:
                - "tell": the user states something about themselves (name, team, plans, preferences)
                - "recall": the user asks about themselves or about this conversation
                - "policy": the user asks about company rules, amounts, leave, travel, IT or security
                question: the message with words like "it", "that" or "what about" replaced by what they
                refer to. Do not add anything else.
                Reply with JSON only: {"type": "tell|recall|policy", "question": "<standalone message>"}
                """,
                $"{memory}\n\nNew message: {message}",
                ct,
                150);

            var question = message;
            var type = "policy";

            if (understood != null)
            {
                if (!string.IsNullOrEmpty(understood.Question) && understood.Question != "null")
                {
                    question = understood.Question;
                }

                type = understood.Type.Trim().ToLowerInvariant();
            }

            _run.Step("understand", $"{type}: {question}");

            // 4. ACT, depending on the kind of message.
            string answer;

            if (type == "tell")
            {
                answer = await RememberAsync(userId, message, ct);
            }
            else if (type == "recall")
            {
                var reply = await _llm.TextAsync(
                    "Answer the user's question using ONLY the memory below. \"User\" in it is the person asking; call them \"you\". " +
                    "If it is not there, say: \"I don't know that yet.\" One or two sentences.",
                    $"{memory}\n\nQuestion: {message}",
                    ct,
                    120);

                answer = _run.Guard(reply, memory, message);
                _run.Step("answer", "Answered from memory", answer);
            }
            else
            {
                await _tools.SearchAsync(question, ct);
                answer = await _writer.WriteAsync(question, _run.Evidence, ct);
            }

            // 5. Add this exchange to short-term memory, and summarize when it gets long.
            conversation.Messages.Add(new ChatLine("User", message));
            conversation.Messages.Add(new ChatLine("Assistant", answer));
            await SummarizeOldAsync(conversation, ct);

            var extra = new
            {
                recalled,
                shortTermMessages = conversation.Messages.Count,
                conversation.Summary
            };

            return _run.Finish("7.5 Memory", answer, extra);
        }
        finally
        {
            conversation.Gate.Release();
        }
    }

    /// <summary>The user's facts, most similar to the message first (at most 5).</summary>
    private async Task<List<string>> RecallAsync(string userId, string message, CancellationToken ct)
    {
        var vectors = await _embeddings.GenerateEmbeddingsAsync(new List<string> { message });
        var messageVector = vectors[0];

        var facts = await _store.FactsAsync(userId, ct);
        var scored = new List<ScoredFact>();

        foreach (var fact in facts)
        {
            var score = AgentMemoryStore.Cosine(fact.Vector, messageVector);

            // Few facts: show them all. ("What team am I in?" and "User works in Finance"
            // are not similar enough for the small embedding model.)
            // Many facts: only the ones related to the message.
            if (facts.Count <= SmallMemory || score >= _options.MemoryMinScore)
            {
                scored.Add(new ScoredFact { Text = fact.Text, Score = score });
            }
        }

        scored.Sort((a, b) => b.Score.CompareTo(a.Score)); // highest score first

        var result = new List<string>();

        foreach (var fact in scored)
        {
            if (result.Count >= 5)
            {
                break;
            }

            result.Add(fact.Text);
        }

        return result;
    }

    private static string BuildMemoryText(Conversation conversation, List<string> recalled)
    {
        var aboutUser = "(nothing known)";

        if (recalled.Count > 0)
        {
            aboutUser = string.Join("; ", recalled);
        }

        var historyLines = new List<string>();

        foreach (var line in conversation.Messages)
        {
            historyLines.Add($"{line.Role}: {line.Text}");
        }

        var history = string.Join("\n", historyLines);

        return $"About the user: {aboutUser}\n" +
               $"Earlier: {conversation.Summary}\n" +
               $"Recent messages:\n{history}";
    }

    private async Task<string> RememberAsync(string userId, string message, CancellationToken ct)
    {
        var extracted = await _llm.JsonAsync<Extracted>(
            """
            List the facts the user states about themselves, as short sentences starting with "User".
            Use only what the message says. Example: "I'm Sam and I lead the Sales department" -> "User's name is Sam", "User leads the Sales department".
            Keep the user's own nouns.
            Reply with JSON only: {"facts": ["<fact>"]}
            """,
            $"Message: {message}",
            ct,
            150);

        // Keep at most 5 facts, and only facts that really come from the message.
        // (This catches the model copying its example, "User's name is Sam".)
        var facts = new List<string>();

        if (extracted != null && extracted.Facts != null)
        {
            foreach (var fact in extracted.Facts)
            {
                if (facts.Count >= 5)
                {
                    break;
                }

                if (!string.IsNullOrWhiteSpace(fact) && IsFrom(fact, message))
                {
                    facts.Add(fact);
                }
            }
        }

        // Save each fact with its embedding, so it can be found by meaning later.
        var saved = new List<string>();

        if (facts.Count > 0)
        {
            var vectors = await _embeddings.GenerateEmbeddingsAsync(facts);

            for (var i = 0; i < facts.Count; i++)
            {
                if (await _store.SaveAsync(userId, facts[i], vectors[i], ct))
                {
                    saved.Add(facts[i]);
                }
            }
        }

        if (saved.Count == 0)
        {
            _run.Step("remember", "Nothing new saved");
            return "Okay.";
        }

        _run.Step("remember", string.Join(" | ", saved));
        return $"Okay, I'll remember: {string.Join("; ", saved)}.";
    }

    /// <summary>True when at least half of the fact's meaningful words come from the user's message.</summary>
    internal static bool IsFrom(string fact, string message)
    {
        var words = new List<string>();

        foreach (Match match in Word.Matches(fact.ToLowerInvariant()))
        {
            if (!FillerWords.Contains(match.Value))
            {
                words.Add(match.Value);
            }
        }

        if (words.Count == 0)
        {
            return false;
        }

        var foundInMessage = 0;

        foreach (var word in words)
        {
            if (message.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                foundInMessage++;
            }
        }

        return foundInMessage * 2 >= words.Count;
    }

    /// <summary>Keeps the last few messages word for word; older ones become a short summary.</summary>
    private async Task SummarizeOldAsync(Conversation conversation, CancellationToken ct)
    {
        var keep = Math.Max(2, _options.ShortTermMessages);
        var tooMany = conversation.Messages.Count - keep;

        if (tooMany <= 0)
        {
            return;
        }

        var oldLines = new List<string>();

        for (var i = 0; i < tooMany; i++)
        {
            var line = conversation.Messages[i];
            oldLines.Add($"{line.Role}: {line.Text}");
        }

        var oldText = string.Join("\n", oldLines);

        conversation.Summary = await _llm.TextAsync(
            "Update the summary of a conversation in at most 3 short sentences. Keep names, numbers and topics.",
            $"Summary so far: {conversation.Summary}\n\nNew messages:\n{oldText}\n\nUpdated summary:",
            ct,
            150);

        conversation.Messages.RemoveRange(0, tooMany);
        _run.Step("summarize", $"Summarized {tooMany} old message(s)", conversation.Summary);
    }
}
