# Semantic Kernel in DocumentRAG — How It All Works

A study guide for Section 6, written against **this application's code**. Every concept is explained, drawn, and then pointed to the file that implements it.

> Diagrams use Mermaid. They render on GitHub. In VS Code, install the extension **"Markdown Preview Mermaid Support"** and press `Ctrl+Shift+V`.

---

## 0. Syllabus status

| Lesson | Topic | Status | Where in the code |
|---|---|---|---|
| 6.1 | Semantic Kernel fundamentals | ✅ Done | [Program.cs](../Program.cs) (`AddKernel`) |
| 6.2 | Kernel and plugins | ✅ Done | [Program.cs](../Program.cs), `/sk/plugins` |
| 6.3 | Native functions | ✅ Done | [DocumentSearchPlugin.cs](../Services/SemanticKernel/DocumentSearchPlugin.cs) |
| 6.4 | Prompt functions and templates | ✅ Done | [Prompts/DocumentPrompts/](../Prompts/DocumentPrompts/) |
| 6.5 | Function calling (auto and manual) | ✅ Done | [SemanticKernelRagService.cs](../Services/SemanticKernel/SemanticKernelRagService.cs), [ToolCallTraceFilter.cs](../Services/SemanticKernel/ToolCallTraceFilter.cs) |
| 6.6 | Practical: **CricketPlugin** | ⚠️ **Not built.** We built `DocumentSearchPlugin` instead, which uses the same pattern on real data. Section 6.6 shows the CricketPlugin version. | — |
| 6.7 | .NET dependency injection | ✅ Done | [Program.cs](../Program.cs) lines ~110–156 |
| 6.8 | LangChain concepts | ✅ Done (Python service, branch `feature/langchain-langgraph`) | [langgraph-service/app/chain.py](../langgraph-service/app/chain.py), [retriever.py](../langgraph-service/app/retriever.py) |
| 6.9 | LangGraph concepts | ✅ Done (agentic RAG graph with grade + rewrite loop) | [langgraph-service/app/graph.py](../langgraph-service/app/graph.py) |

---

## 1. The big picture

DocumentRAG answers questions in **two ways**. Both use the **same retrieval engine**.

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart LR
    U([User])
    U -->|"① POST /documents/search"| DC[DocumentsController<br/>classic RAG: code decides every step]
    U -->|"① POST /sk/ask, /sk/answer, /sk/classify"| SKC[SemanticKernelController<br/>SK: the model can decide steps]

    DC --> RP
    SKC --> SVC[SemanticKernelRagService]
    SVC --> K[[Kernel]]
    K -->|native function| PLG[DocumentSearchPlugin<br/>search_documents / list_documents]
    K -->|prompt function| PR[DocumentPrompts<br/>AnswerWithCitations / ClassifyQuestion]
    K -->|chat model| LLM[(Ollama llama3.2:3b<br/>OpenAI-compatible /v1)]
    PLG --> RP

    subgraph RP[RetrievalPipeline — shared]
      direction TB
      V[Vector search<br/>Qdrant + all-minilm] --> F[RRF fusion]
      B[BM25 keyword search] --> F
      F --> CE[Cross-Encoder rerank<br/>FastAPI :8000]
      CE --> PC[Parent context]
    end

    DC -.->|"② JSON answer + sources"| U
    SKC -.->|"② answer + toolCalls + sources"| U

    %% red = incoming request, pink = internal communication, green = response
    linkStyle 0,1 stroke:#ff4d4d,stroke-width:3px,color:#ff4d4d
    linkStyle 2,3,4,5,6,7,8,9,10,11,12 stroke:#ff79c6,stroke-width:2px,color:#ff79c6
    linkStyle 13,14 stroke:#50fa7b,stroke-width:3px,color:#50fa7b
    style RP fill:#1f2a3a,stroke:#8ab4f8,color:#ffffff
```

**Line colours:** 🔴 red = incoming request · 🩷 pink = internal communication · 🟢 green (dashed) = response to the user.

**Key idea:** Semantic Kernel did **not** replace the RAG pipeline. It adds an **orchestration layer** on top: a way to let the LLM call your C# code, plus reusable prompts.

---

## 2. Lesson 6.1 — Semantic Kernel fundamentals

### What it is
**Semantic Kernel (SK)** is Microsoft's open-source SDK for adding LLMs to .NET (and Python/Java) apps. It gives you:

| Building block | What it is | In DocumentRAG |
|---|---|---|
| **Kernel** | The central object: AI services + plugins + filters | Built by `AddKernel()` |
| **AI service** | A chat or embedding model behind an interface (`IChatCompletionService`) | Ollama through the OpenAI connector |
| **Plugin** | A named group of functions | `Documents`, `DocumentPrompts` |
| **Function** | Something the kernel can invoke: **native** (C#) or **prompt** (template + LLM) | `search_documents`, `AnswerWithCitations` |
| **Filter** | Middleware around function calls | `ToolCallTraceFilter` |
| **Function calling** | The LLM asks for a function; SK (or you) runs it | `/sk/ask` |

### Why use it (instead of raw HTTP calls to Ollama)?
- **Provider independence.** We point SK at Ollama's OpenAI-compatible endpoint. Switching to Azure OpenAI or OpenAI is a configuration change, not a rewrite.
- **Tool calling for free.** SK turns C# methods into JSON tool schemas, sends them, parses the model's tool calls, runs them, and loops.
- **Prompts as files.** Prompts live in `skprompt.txt` + `config.json`, versioned and testable, not as strings buried in code.
- **Middleware.** Filters give one place for logging, limits, approval and caching.
- **DI-native.** It fits ASP.NET Core's dependency injection.

### Why the OpenAI connector talks to Ollama
Ollama exposes `http://localhost:11434/v1`, which follows the OpenAI API. SK's OpenAI connector is the most mature one and supports tool calling, so we use it with a dummy API key:

```csharp
// Program.cs
builder.Services.AddOpenAIChatCompletion(
    modelId: "llama3.2:3b",                       // from Llm:Ollama:ChatModel
    openAIClient: new OpenAI.OpenAIClient(
        new ApiKeyCredential("ollama"),           // Ollama ignores it, the client needs one
        new OpenAIClientOptions
        {
            Endpoint = new Uri("http://localhost:11434/v1"),
            NetworkTimeout = TimeSpan.FromSeconds(llmOptions.Ollama.TimeoutSeconds) // default 100 s is too short on CPU
        }));
```

---

## 3. Lesson 6.2 — Kernel and plugins

### Kernel architecture

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart TB
    subgraph Kernel
      direction LR
      S[Services<br/>IChatCompletionService]
      P[Plugins collection]
      FI[Filters<br/>IAutoFunctionInvocationFilter]
    end
    P --> P1["Documents (native)<br/>• search_documents(query)<br/>• list_documents()"]
    P --> P2["DocumentPrompts (prompt)<br/>• AnswerWithCitations(question, context)<br/>• ClassifyQuestion(question)"]
    S --> O[(Ollama /v1)]
    FI --> T[ToolCallTraceFilter]
    linkStyle default stroke:#ffffff,stroke-width:2px
    style Kernel fill:#1f2a3a,stroke:#8ab4f8,color:#ffffff
```

A **plugin** is a named container of functions (`KernelPlugin`). Its name becomes part of the function's identity: `Documents.search_documents` / `Documents-search_documents` in tool schemas.

### Three ways to create a plugin

| Method | Source | Used here |
|---|---|---|
| `KernelPluginFactory.CreateFromObject(obj, name)` | Methods marked `[KernelFunction]` on an existing object | ✅ `Documents` |
| `kernel.CreatePluginFromPromptDirectory(dir, name)` | One folder per function with `skprompt.txt` + `config.json` | ✅ `DocumentPrompts` |
| `kernel.CreateFunctionFromPrompt("...")` / `KernelPluginFactory.CreateFromFunctions` | Inline prompt strings / ad-hoc functions | Not used |

### Inspect the kernel at runtime
`GET /sk/plugins` lists every plugin, function, description and parameter. This is **exactly what the model is told** about your tools.

```json
[
  { "name": "Documents", "functions": [
      { "name": "list_documents", "description": "Lists the file names of all uploaded documents..." },
      { "name": "search_documents", "description": "Searches the company's uploaded policy documents...",
        "parameters": [{ "name": "query", "isRequired": true, "type": "String" }] } ] },
  { "name": "DocumentPrompts", "functions": [ "AnswerWithCitations", "ClassifyQuestion" ] }
]
```

### Invoking functions through the kernel
```csharp
// Native function, called by OUR code (not by the model):
var context = await _kernel.InvokeAsync<string>(
    "Documents", "search_documents",
    new KernelArguments { ["query"] = question });

// Prompt function:
var answer = await _kernel.InvokeAsync(
    "DocumentPrompts", "AnswerWithCitations",
    new KernelArguments { ["question"] = question, ["context"] = context });
```
Calling through the kernel (rather than `plugin.SearchDocumentsAsync(...)` directly) means filters, telemetry and argument conversion all apply.

---

## 4. Lesson 6.3 — Native functions

A **native function** is ordinary C# that the kernel (and the model) can call. Two attributes turn a method into one:

```csharp
// Services/SemanticKernel/DocumentSearchPlugin.cs
[KernelFunction("search_documents")]
[Description("Searches the company's uploaded policy documents (HR, leave, attendance, remote work, " +
             "IT security, travel and expenses) and returns the most relevant passages, each numbered " +
             "like [1]. Use it for any question about company rules, policies or procedures. " +
             "Cite the numbers in your answer.")]
public async Task<string> SearchDocumentsAsync(
    [Description("A focused search query in policy-document language, e.g. 'mileage reimbursement rate for personal car'.")]
    string query,
    CancellationToken cancellationToken = default)
{
    // The model already chose the query, so the pipeline's own LLM rewrite is off.
    var result = await _pipeline.RunAsync(query,
        new RetrievalSettings { EnableQueryRewriting = false, MultiQueryCount = 0 }, cancellationToken);

    if (result.Context.Count == 0) return NothingFound;
    // ... returns "[1] (file.pdf)\n<passage>\n\n[2] ..."
}
```

### What the model actually receives
SK converts that method into a **JSON tool schema**:

```json
{
  "type": "function",
  "function": {
    "name": "Documents-search_documents",
    "description": "Searches the company's uploaded policy documents ... Cite the numbers in your answer.",
    "parameters": {
      "type": "object",
      "properties": { "query": { "type": "string", "description": "A focused search query in policy-document language ..." } },
      "required": ["query"]
    }
  }
}
```

### Rules that matter
| Rule | Why |
|---|---|
| **Descriptions are prompts.** | The model chooses tools only from the name and description. Vague descriptions mean wrong or missing calls. |
| `CancellationToken`, `Kernel`, `ILogger` parameters are **injected by SK** | They are hidden from the model. Our unit test checks that `query` is the *only* visible parameter. |
| Return **text the model can use** | We return numbered passages so the model can cite `[n]`. |
| Do the "smart" work in C#, not in the model | Hybrid search, RRF and Cross-Encoder all happen inside the function. The model just picks the query. |
| Return failure as text, don't throw | `NothingFound` and a "low-confidence" note let the model react sensibly. |

### Shared per-request state: `AgentTrace`
`search_documents` may be called several times in one question. `AgentTrace` (scoped = one per HTTP request) gives every passage a **stable citation number** and records every call, so the API response can show `toolCalls` and `sources`.

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart LR
    C1["call 1: search_documents('mileage rate')"] -->|AddSource| T[(AgentTrace<br/>per request)]
    C2["call 2: search_documents('personal car reimbursement')"] -->|same chunk → same [1]| T
    T --> R["Response: toolCalls[], sources[]"]
    linkStyle default stroke:#ffffff,stroke-width:2px
```

---

## 5. Lesson 6.4 — Prompt functions and templates

A **prompt function** = a prompt template + execution settings. Invoking it renders the template and sends it to the LLM.

### Folder layout (convention SK understands)
```
Prompts/
└── DocumentPrompts/                  ← plugin name
    ├── AnswerWithCitations/          ← function name
    │   ├── skprompt.txt              ← the template
    │   └── config.json               ← description, settings, input variables
    └── ClassifyQuestion/
        ├── skprompt.txt
        └── config.json
```

### Template syntax
```text
<message role="system">
You are a document question-answering assistant. You answer strictly from the
numbered sources ...
5. If the sources do not contain the answer at all, reply exactly:
   "I could not find this information in the uploaded documents."
</message>
<message role="user">
Sources:
{{$context}}

Question: {{$question}}
</message>
```
- `{{$variable}}`: filled from `KernelArguments`.
- `<message role="...">`: splits one template into **system** and **user** chat messages.
- `{{plugin.function}}`: can call other functions inside a template (not used here).

### `config.json`
```json
{
  "schema": 1,
  "description": "Answers a question strictly from numbered sources, citing them as [n] ...",
  "execution_settings": { "default": { "max_tokens": 600, "temperature": 0.1 } },
  "input_variables": [
    { "name": "question", "is_required": true },
    { "name": "context",  "is_required": true }
  ]
}
```

### Rendering flow

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart LR
    A["KernelArguments<br/>question, context"] --> R[Template engine<br/>fills {{$...}}]
    TPL[skprompt.txt] --> R
    R --> M["Chat messages<br/>system + user"]
    CFG[config.json<br/>temperature, max_tokens] --> L
    M --> L[(LLM)]
    L --> OUT[FunctionResult → string]
    linkStyle default stroke:#ffffff,stroke-width:2px
```

### Structured output (JSON): `ClassifyQuestion`
The prompt describes the JSON shape. The **call** overrides settings to force JSON mode:

```csharp
var settings = new OpenAIPromptExecutionSettings
{
    ResponseFormat = "json_object",   // server-side JSON mode
    Temperature = 0,
    MaxTokens = 150
};
var result = await _kernel.InvokeAsync("DocumentPrompts", "ClassifyQuestion",
    new KernelArguments(settings) { ["question"] = question });

var classification = JsonExtraction.TryDeserialize<QuestionClassification>(result.ToString());
```
```json
// POST /sk/classify { "question": "Is 2FA required?" }
{ "classification": { "category": "CompanyPolicy", "needsDocuments": true, "confidence": 0.95,
  "reason": "Asks about the company's authentication policy" }, "parsed": true }
```
**Belt and braces:** the prompt shape, JSON mode, *and* tolerant parsing (`parsed: false` + `raw` when it still fails). Small models do break JSON sometimes.

---

## 6. Lesson 6.5 — Function calling

The model is given **tool schemas**. Instead of answering, it can reply "call `search_documents` with `query=...`". Someone runs the function, sends the result back, and the model continues.

### 6.5a Auto invocation: SK runs the loop (`invocation: "auto"`)

```mermaid
sequenceDiagram
    autonumber
    participant API as /sk/ask
    participant SK as Kernel (chat service)
    participant LLM as llama3.2:3b
    participant F as ToolCallTraceFilter
    participant P as DocumentSearchPlugin
    participant RP as RetrievalPipeline

    rect rgb(235, 238, 245)
        API->>SK: history [system, user] + tools + FunctionChoiceBehavior.Auto(autoInvoke: true)
        SK->>LLM: messages + tool schemas
        LLM-->>SK: tool_call search_documents("mileage rate personal car")
        SK->>F: OnAutoFunctionInvocationAsync
        F->>P: next(context)
        P->>RP: RunAsync(query) → hybrid + RRF + Cross-Encoder
        RP-->>P: top passages
        P-->>F: "[1] (Travel...pdf) ... INR 12 per kilometre"
        F->>F: record call, stop if round ≥ MaxToolRounds
        F-->>SK: result
        SK->>LLM: history + tool result
        LLM-->>SK: "The mileage rate is INR 12 per kilometre [1]."
        SK-->>API: final answer + trace
    end
```

```csharp
var settings = new OpenAIPromptExecutionSettings
{
    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto(tools, autoInvoke: true),
    Temperature = 0.1
};
var reply = await chat.GetChatMessageContentAsync(history, settings, _kernel);
```

### 6.5b Manual invocation: OUR loop runs the tools (`invocation: "manual"`)

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart TD
    S([Start: history = system + user]) --> A[Ask model with tools<br/>autoInvoke: false]
    A --> B{Tool calls<br/>in reply?}
    B -- no --> Z([Return answer])
    B -- yes --> C[Add assistant message to history]
    C --> D[For each call:<br/>validate / approve / log<br/>call.InvokeAsync]
    D --> E[Add FunctionResultContent<br/>to history]
    E --> G{round < MaxToolRounds?}
    G -- yes --> A
    G -- no --> H[Ask once more WITHOUT tools:<br/>'Answer now using the results'] --> Z
    linkStyle default stroke:#ffffff,stroke-width:2px
```

```csharp
for (var round = 1; round <= _options.MaxToolRounds; round++)
{
    var reply = await chat.GetChatMessageContentAsync(history, settings, _kernel, ct);
    var calls = FunctionCallContent.GetFunctionCalls(reply).ToList();
    if (calls.Count == 0) return Build(...);           // the model answered

    history.Add(reply);                                // assistant message with tool calls
    foreach (var call in calls)
    {
        var result = await call.InvokeAsync(_kernel, ct);  // ← YOUR hook: approval, limits, validation
        history.Add(result.ToChatMessage());
    }
}
```

### Auto vs manual

| | Auto | Manual |
|---|---|---|
| Who runs tools | SK | Your code |
| Code needed | 1 call | A loop |
| Control | Through filters | Full: inspect every call before running it |
| Use when | Trusted, read-only tools | Tools with side effects (send email, delete), approval steps, custom retries |

### `FunctionChoiceBehavior` options
| Value | Meaning |
|---|---|
| `Auto()` | The model may call tools or answer directly *(used here)* |
| `Required()` | The model **must** call a tool |
| `None()` | Tools are described, but the model must not call them |

### Filters: middleware for function calls
```csharp
public sealed class ToolCallTraceFilter : IAutoFunctionInvocationFilter
{
    public async Task OnAutoFunctionInvocationAsync(AutoFunctionInvocationContext context,
        Func<AutoFunctionInvocationContext, Task> next)
    {
        await next(context);                       // run the function
        _trace.RecordCall(...);                    // log what the model did
        if (context.RequestSequenceIndex + 1 >= _maxRounds)
            context.Terminate = true;              // stop runaway loops
    }
}
```
| Filter type | Wraps |
|---|---|
| `IFunctionInvocationFilter` | Every function invocation |
| `IPromptRenderFilter` | Prompt rendering (e.g. redact PII before sending) |
| `IAutoFunctionInvocationFilter` | Only functions the model auto-calls *(used here)* |

### The three SK approaches in this app

| Endpoint | Who decides to search | Searches | Predictable? |
|---|---|---|---|
| `POST /sk/answer` | **Code** (always once) | Exactly 1 | ✅ Very |
| `POST /sk/ask` `auto` | **Model** | 0–4 | ⚠️ Depends on the model |
| `POST /sk/ask` `manual` | **Model** requests, **code** runs | 0–4 | ⚠️ but fully observable |

---

## 7. Lesson 6.6 — Practical implementation (CricketPlugin)

> ⚠️ **Not implemented in this repo.** The practical exercise was done with **`DocumentSearchPlugin`**, the same pattern applied to the app's real data. A CricketPlugin would be built exactly the same way:

```csharp
public sealed class CricketPlugin
{
    // Sample data for the exercise (not real, up-to-date statistics).
    private static readonly Dictionary<string, (int Matches, int Runs, double Average)> Players = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Virat Kohli"] = (295, 13906, 58.4),
        ["Rohit Sharma"] = (265, 10866, 49.1)
    };

    [KernelFunction("get_player_stats")]
    [Description("Gets ODI career statistics (matches, runs, average) for a cricket player.")]
    public string GetPlayerStats([Description("Full player name, e.g. 'Virat Kohli'")] string playerName) =>
        Players.TryGetValue(playerName, out var s)
            ? $"{playerName}: {s.Matches} matches, {s.Runs} runs, average {s.Average}"
            : $"No statistics found for {playerName}.";

    [KernelFunction("compare_players")]
    [Description("Compares the ODI statistics of two players.")]
    public string Compare(string playerA, string playerB) => $"{GetPlayerStats(playerA)}\n{GetPlayerStats(playerB)}";
}

// Registration (same as Documents):
builder.Services.AddSingleton<KernelPlugin>(_ => KernelPluginFactory.CreateFromObject(new CricketPlugin(), "Cricket"));
```

| Step | CricketPlugin | Our DocumentSearchPlugin |
|---|---|---|
| Native function | `get_player_stats(playerName)` | `search_documents(query)` |
| Data source | In-memory dictionary | Qdrant + BM25 + Cross-Encoder |
| Registered via | `CreateFromObject` | `CreateFromObject` (scoped) |
| Model calls it for | "How many runs has Kohli scored?" | "What is the mileage rate?" |
| Answer | Uses the tool result | Uses the tool result + `[n]` citations |

---

## 8. Lesson 6.7 — .NET dependency injection

### What is registered (Program.cs)

```csharp
builder.Services.Configure<SemanticKernelOptions>(config.GetSection("SemanticKernel"));

builder.Services.AddOpenAIChatCompletion(modelId, openAIClient);        // AI service (singleton)

builder.Services.AddScoped<AgentTrace>();                                // per-request state
builder.Services.AddScoped<DocumentSearchPlugin>();                      // uses scoped RetrievalPipeline
builder.Services.AddScoped<KernelPlugin>(sp =>                           // native plugin
    KernelPluginFactory.CreateFromObject(sp.GetRequiredService<DocumentSearchPlugin>(), "Documents"));

builder.Services.AddSingleton<KernelPlugin>(sp =>                        // prompt plugin (files read once)
    new Kernel().CreatePluginFromPromptDirectory(dir, "DocumentPrompts"));

builder.Services.AddScoped<IAutoFunctionInvocationFilter, ToolCallTraceFilter>();  // filter

builder.Services.AddKernel();                                            // Kernel (transient)
builder.Services.AddScoped<SemanticKernelRagService>();
```

### How `AddKernel()` assembles the kernel

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart TB
    DI[(DI container<br/>per HTTP request scope)] -->|all IChatCompletionService| K
    DI -->|all KernelPlugin registrations| K
    DI -->|all IAutoFunctionInvocationFilter| K
    K[[Kernel — transient<br/>new one per resolve]] --> SVC[SemanticKernelRagService]
    SVC --> CTRL[SemanticKernelController]
    linkStyle default stroke:#ffffff,stroke-width:2px
```
`AddKernel()` registers `Kernel` as **transient**. Every time one is created, it collects **every** `KernelPlugin`, AI service and filter from the container. So to add a plugin, you only register a `KernelPlugin`.

### Lifetimes, and why

| Registration | Lifetime | Reason |
|---|---|---|
| Chat completion (OpenAI client) | Singleton | Thread-safe HTTP client, reuse connections |
| Prompt plugin | Singleton | Parsing files once is enough; prompt functions are stateless |
| `DocumentSearchPlugin` + its `KernelPlugin` | **Scoped** | Depends on scoped `RetrievalPipeline` and `AgentTrace` |
| `AgentTrace` | **Scoped** | One trace per request, shared by plugin, filter and service |
| Filter | Scoped | Writes into the scoped `AgentTrace` |
| `Kernel` | Transient | Cheap; a fresh view of plugins per resolve |

### Lesson learned: the DI deadlock 🐞
The first version built the prompt plugin with `new Kernel(sp)`. That kernel tried to resolve **all** `KernelPlugin`s, including the one being created, so `/sk/plugins` hung forever. Fix: `new Kernel()` (an empty kernel is enough to parse prompt files).

### Configuration (`appsettings.json`)
```json
"SemanticKernel": {
  "Endpoint": "http://localhost:11434/v1",
  "ModelId": "",              // empty = use Llm:Ollama:ChatModel (llama3.2:3b)
  "ApiKey": "ollama",
  "MaxToolRounds": 4,
  "PromptsDirectory": "Prompts"
}
```

---

## 9. Lesson 6.8 — LangChain concepts

> LangChain is a **Python/JS** framework, so it runs as a separate Python service: [langgraph-service/](../langgraph-service/) (port 8001). It reads the **same Qdrant collection** the .NET app fills and uses the **same Ollama models**. The table below maps each LangChain idea to its .NET equivalent; section 9.1 shows the real code.

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart LR
    L[Document Loaders] --> S[Text Splitters] --> E[Embeddings] --> VS[(Vector Store)] --> R[Retriever]
    R --> CH[Chain / LCEL<br/>prompt | model | parser]
    PT[Prompt Template] --> CH
    M[Chat Model] --> CH
    CH --> OP[Output Parser] --> A([Answer])
    T[Tools] --> AG[Agent] --> CH
    MEM[Memory] --> CH
    linkStyle default stroke:#ffffff,stroke-width:2px
```

| LangChain component | What it does | DocumentRAG equivalent |
|---|---|---|
| Document loaders | Read PDFs, web pages… | `PdfTextExtractor` + `TesseractOcrService` |
| Text splitters | Chunk text | `TextChunker` (parent/child chunks) |
| Embeddings | Text → vectors | `OllamaEmbeddingService` (all-minilm) |
| Vector store | Store and search vectors | `QdrantService` |
| Retriever (+ EnsembleRetriever) | Return relevant docs (hybrid) | `HybridSearchService` + RRF |
| Reranker / ContextualCompression | Rerank / compress | `RerankerRouter` (Cross-Encoder, LLM) |
| MultiQueryRetriever | Several query variants | `GenerateQueryVariantsAsync` + RRF |
| PromptTemplate | Templated prompts | SK prompt functions (`skprompt.txt`) |
| Chat model | LLM wrapper | `IChatCompletionService` |
| Output parser | Text → structured | `JsonExtraction.TryDeserialize` + JSON mode |
| Chain / LCEL (`prompt \| llm \| parser`) | Fixed sequence | `RetrievalPipeline` → generation; `/sk/answer` |
| Tools | Functions for the model | `[KernelFunction]` native functions |
| Agent (`AgentExecutor`) | LLM decides tool calls in a loop | `/sk/ask` (auto or manual) |
| Callbacks / LangSmith | Tracing, evaluation | `AgentTrace`, filters, `/evaluation/*` |
| Memory | Chat history | `ChatHistory` (per request; no long-term memory yet, see Stage 7) |

**SK vs LangChain in one line:** LangChain = a big **component library** (Python-first, many integrations); SK = a lean **orchestration SDK** (.NET-first, enterprise DI, filters). Same concepts, different ecosystem.


### 9.1 Implementation: the LangChain service

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart LR
    NET[DocumentRAG .NET :5017] -->|"upload: chunks + vectors"| Q[(Qdrant 'documents')]
    PY[langgraph-service :8001] -->|"QdrantPolicyRetriever"| Q
    PY -->|"ChatOllama / OllamaEmbeddings"| O[(Ollama llama3.2:3b + all-minilm)]
    PY -->|"rerank"| CE[Cross-Encoder :8000]
    linkStyle default stroke:#ffffff,stroke-width:2px
```

**The retriever** ([retriever.py](../langgraph-service/app/retriever.py)) is a custom `BaseRetriever`. `langchain_qdrant.QdrantVectorStore` expects `{page_content, metadata}` payloads, but the .NET app stores a flat payload (`text`, `fileName`, `parentText`…). Subclassing `BaseRetriever` is LangChain's extension point for your own search, and the result is a `Runnable` that works in chains and graphs:

```python
class QdrantPolicyRetriever(BaseRetriever):
    def _get_relevant_documents(self, query, *, run_manager):
        vector = self.embeddings.embed_query(query)                       # all-minilm via Ollama
        points = self.client.query_points(self.collection, query=vector, limit=self.candidate_k).points
        documents = [Document(page_content=p.payload["text"],
                              metadata={"file_name": p.payload["fileName"], "parent_text": p.payload["parentText"]})
                     for p in points]
        return self._rerank(query, documents)[: self.top_k]               # existing Cross-Encoder service
```

**The chain** ([chain.py](../langgraph-service/app/chain.py)) is composed with LCEL:

```python
answer_chain = ANSWER_PROMPT | llm | StrOutputParser()

rag_chain = (
    RunnableParallel(documents=retriever, question=RunnablePassthrough())   # fan out
    .assign(context=RunnableLambda(lambda x: format_documents(x["documents"])))
    .assign(answer=answer_chain)                                            # add the answer
)
result = rag_chain.invoke("What is the mileage rate?")   # dict: documents, question, context, answer
```

| LCEL piece | Meaning |
|---|---|
| `a \| b` | Pipe: the output of `a` is the input of `b` |
| `RunnableParallel(x=..., y=...)` | Run several runnables on the same input, return a dict |
| `RunnablePassthrough()` | Pass the input through unchanged |
| `.assign(key=...)` | Add a key to the dict flowing through |
| `.invoke / .batch / .stream` | Every runnable gets all three for free |

**Endpoints:** `POST /lc/retrieve` (retriever only) and `POST /lc/ask` (the full chain). Requests 9.2–9.4 in [DocumentRAG.http](../DocumentRAG.http).

---

## 10. Lesson 6.9 — LangGraph concepts

LangGraph models an AI workflow as a **graph**:
- **State**: a typed object passed between steps (question, documents, answer, attempts…).
- **Nodes**: functions that read the state and return updates.
- **Edges**: fixed transitions. **Conditional edges**: route on the state.
- **Cycles**: loops (retry, re-search), which plain chains can't express.
- **Checkpointer**: persists state per thread (memory, human-in-the-loop, resume).

### Our `/documents/search` flow, drawn as a LangGraph

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart TD
    S([Start: question]) -->|question| Retrieve
    Retrieve -->|"top vector score < 0.45"| Rewrite
    Rewrite -->|rewritten query| Retrieve2[Retrieve again]
    Retrieve -->|"score ≥ 0.45"| Rerank
    Retrieve2 --> Rerank
    Rerank --> Grade{Grade}
    Grade -->|answerable| Generate
    Grade -->|weak match| Classify{Classify}
    Classify -->|company question + candidates| GenerateFromCandidates[Generate from candidates]
    Classify -->|company question, nothing relevant| NotFound[Not found]
    Classify -->|general knowledge| GeneralAnswer[General answer]
    Generate --> E([End])
    GenerateFromCandidates --> E
    NotFound --> E
    GeneralAnswer --> E
    linkStyle default stroke:#ffffff,stroke-width:2px
```

In LangGraph this would be explicit nodes plus `add_conditional_edges`. In our app the same routing is C# `if` statements in `DocumentsController` and `RetrievalPipeline`.

### SK function calling vs LangGraph

| | SK function calling (`/sk/ask`) | LangGraph |
|---|---|---|
| Who controls the flow | **The model** (implicit loop) | **You**: an explicit graph |
| Loops / retries | Model decides; capped by `MaxToolRounds` | Explicit cycles with conditions |
| State | `ChatHistory` | Typed state object |
| Persistence / resume | Build it yourself | Built-in checkpointers |
| Human-in-the-loop | Manual invocation loop / filters | `interrupt()` nodes |
| Best for | Simple tool use, .NET apps | Complex multi-step / multi-agent workflows |
| .NET equivalent | — | SK **Process Framework** / Agent Framework |

**Observed in this app:** for *"What is the company dress code?"*, the auto-invoked agent sometimes **made up** an answer from unrelated passages. The fixed pipeline correctly said "not found". That's the core trade-off: **model-controlled flow = flexible but less predictable; graph/code-controlled flow = predictable.** LangGraph-style designs add an explicit *grade* step to fix exactly this (Stage 7: Agentic RAG).


### 10.1 Implementation: agentic RAG with LangGraph

[graph.py](../langgraph-service/app/graph.py) builds this graph. `GET /lg/graph` returns the compiled graph as Mermaid.

```mermaid
%%{init: {'theme':'dark', 'themeVariables': {'lineColor':'#ffffff', 'signalColor':'#ffffff', 'signalTextColor':'#ffffff', 'transitionColor':'#ffffff', 'edgeLabelBackground':'#2b2b2b', 'primaryTextColor':'#ffffff', 'clusterBkg':'#1f2a3a', 'clusterBorder':'#8ab4f8'}}}%%
flowchart TD
    S([START]) --> route
    route -->|documents| retrieve
    route -->|general| general_answer
    retrieve --> grade
    grade -->|"≥1 relevant"| generate
    grade -->|"none relevant, rewrites < 2"| rewrite
    grade -->|"none relevant, out of retries"| not_found
    rewrite -->|"new query (the cycle)"| retrieve
    generate --> check_grounded
    check_grounded -->|grounded| E([END])
    check_grounded -->|hallucinated| not_found
    not_found --> E
    general_answer --> E
    linkStyle default stroke:#ffffff,stroke-width:2px
    linkStyle 5,7 stroke:#ffb86c,stroke-width:3px
```

The orange lines are the retry **cycle**: rewrite the query and search again.

**State with reducers:** each node returns only the keys it changes. `Annotated[list, operator.add]` means updates are **appended**, not replaced, so `steps` builds up the path taken:

```python
class RagState(TypedDict, total=False):
    question: str
    search_query: str
    search_queries: Annotated[list[str], operator.add]   # every query tried
    documents: list[Document]
    relevant: list[Document]
    rewrites: int
    answer: str
    steps: Annotated[list[str], operator.add]            # "route -> retrieve -> grade -> ..."
```

**Nodes and conditional edges:**

```python
def after_grade(state) -> str:                 # a conditional edge = a function returning the next node
    if state["relevant"]:                      return "generate"
    if state["rewrites"] < max_rewrites:       return "rewrite"     # loop back
    return "not_found"

graph = StateGraph(RagState)
graph.add_node("retrieve", retrieve)
graph.add_node("grade", grade)
# ... the other nodes
graph.add_edge(START, "route")
graph.add_conditional_edges("grade", after_grade, ["generate", "rewrite", "not_found"])
graph.add_edge("rewrite", "retrieve")         # the CYCLE
app = graph.compile()
```

**Structured output** for the router, grader and grounding check uses Ollama's JSON-schema mode:

```python
class Grade(BaseModel):
    evidence: str   # written FIRST: forces the model to read the passage
    relevant: bool

grader = GRADE_PROMPT | llm.with_structured_output(Grade, method="json_schema")
grades = grader.batch([...])   # one input per passage
```

### 10.2 Results on the live index (llama3.2:3b)

| Question | `/lc/ask` (chain) | `/lg/ask` (graph) | Graph path |
|---|---|---|---|
| Mileage rate, own car | ✅ INR 12 | ✅ INR 12 | route → retrieve → grade → generate → check_grounded |
| Is 2FA required? | not run | ✅ MFA mandatory | …grade → **rewrite** ("multi-factor authentication mandatory") → retrieve → grade → generate… |
| Pen drive in work laptop | not run | ✅ prohibited | route → retrieve → grade → generate → check_grounded |
| What about wfh? | not run | ✅ remote-work rules | route → retrieve → grade → generate → check_grounded |
| Company dress code | Said "no mention of a dress code" | ✅ Not found | grade → rewrite → retrieve → grade → rewrite → retrieve → grade → **not_found** |
| Maternity leave weeks | not run | ✅ Not found | 2 rewrites → not_found |
| Capital of France | not run | ✅ Paris | route → general_answer |

### 10.3 Lessons learned building it

| Problem | Cause | Fix |
|---|---|---|
| Grader rejected the mileage passage | With a bare `true/false` schema, the 3B model decided before reading; the answer was in the passage's **last** sentence | Schema with `evidence` **before** `relevant`, and a prompt telling it to read every sentence |
| "Is 2FA required?" → not found, even after a good rewrite | The grader compared passages with the **original** question; it doesn't know 2FA = MFA | Pass the rewritten query to the grader too |
| "mileage rate" rewritten to "…WFH… 2FA…" | The example abbreviations in the rewrite prompt leaked into unrelated queries (same bug as the C# rewriter) | Glossary applies *only if the term is in the question*; "never add topics" |
| Pen drive routed to general knowledge | The router didn't see "work laptop" as a company topic | List devices, USB, Wi-Fi etc. in the router prompt; "if unsure, choose documents" |
| Slow: ~45–90 s for document questions, up to ~3 min with 2 rewrites | Every grade is an LLM call (3 per retrieval) plus router, generate and grounding: 6–12 calls per question on a 4 GB GPU | Acceptable for learning. In production: a bigger or faster model, grade in one call, or skip grading when the reranker is confident |
| Citation numbers like `[6]` with only 3 sources | The 3B model sometimes copies section numbers from the policy text | Known limitation; a bigger model, or post-checking citations, fixes it |

**Takeaway:** the graph is **slower but safer**. The explicit `grade` and `check_grounded` nodes are exactly what the Semantic Kernel agent (`/sk/ask`) was missing when it made up a dress code.

---

## 11. Try it yourself

All requests are in [DocumentRAG.http](../DocumentRAG.http), section 7.

| Request | What to look at |
|---|---|
| `GET /sk/plugins` | What the model is told about your tools |
| `POST /sk/ask` `{"question":"What is the mileage rate if I drive my own car for work?","invocation":"auto"}` | `toolCalls[0].arguments.query`: the model's **own** search wording; `answer` has INR 12 |
| Same with `"invocation":"manual"` | `invokedBy: "Code (manual)"`: your loop ran it |
| `POST /sk/ask` `{"question":"What is the capital of France?","invocation":"auto"}` | `toolCalls: []`: the model chose **not** to search |
| `POST /sk/answer` `{"question":"How long does reimbursement take?"}` | Always exactly 1 search, then the prompt function; `[n]` citations |
| `POST /sk/classify` `{"question":"Is 2FA required?"}` | Structured JSON output |

### Response anatomy (`/sk/ask`, example values)
```json
{
  "question": "What is the mileage rate if I drive my own car for work?",
  "answer": "Employees are reimbursed INR 12 per kilometre [1].",
  "approach": "Function calling (auto invocation)",
  "model": "llama3.2:3b",
  "toolCalls": [
    { "round": 1, "plugin": "Documents", "function": "search_documents",
      "arguments": { "query": "mileage reimbursement rate for personal car" },
      "resultPreview": "[1] (Travel_and_Expense_Reimbursement_Policy.pdf) ...",
      "elapsedMs": 412.5, "invokedBy": "Model (auto)" }
  ],
  "sources": [ { "citation": 1, "fileName": "Travel_and_Expense_Reimbursement_Policy.pdf", "chunkIndex": 3 } ],
  "modelRounds": 2,
  "elapsedMs": 4310.2
}
```

---

## 12. Testing (how SK is tested without an LLM)

| Test | File | What it proves |
|---|---|---|
| `DocumentSearchPlugin_ExposesDescribedFunctions` | [SemanticKernelTests.cs](../tests/DocumentRAG.Tests/Unit/SemanticKernelTests.cs) | Function names, descriptions; only `query` visible to the model |
| `PromptFunctions_LoadFromDirectory_WithInputVariables` | same | Prompt folder loads; variables declared |
| `AnswerPrompt_RendersVariables` | same | Template fills `{{$question}}` / `{{$context}}` |
| `ManualFunctionCalling_RunsRequestedTool_ThenReturnsFinalAnswer` | same | Manual loop with a **scripted fake model** (`ScriptedChat`) |
| `ManualFunctionCalling_NoToolCall_AnswersDirectly` | same | No tool call → direct answer |
| `SemanticKernel_FunctionCalling_SearchesAndCites` | [EvaluationRegressionTests.cs](../tests/DocumentRAG.Tests/Evaluation/EvaluationRegressionTests.cs) | Live: the real model calls `search_documents`, answer has "12" |
| `SemanticKernel_StructuredOutput_ClassifiesQuestions` | same | Live: JSON classification is parseable and correct |

**Trick:** `ScriptedChat` implements `IChatCompletionService` and replays canned replies (first a `FunctionCallContent`, then text). You can test the whole function-calling loop in milliseconds, deterministically.

```powershell
dotnet test --filter "FullyQualifiedName~SemanticKernelTests"     # unit, no services
dotnet test --filter "Category=Evaluation"                         # live, needs Ollama + Qdrant
```

---

## 13. Interview questions

1. **What is Semantic Kernel?** An SDK that orchestrates LLMs with your code: kernel (services + plugins + filters), native/prompt functions, function calling, DI integration.
2. **Native vs prompt function?** Native = C# method marked `[KernelFunction]`; prompt = template + settings that call the LLM. Both are `KernelFunction`s invoked the same way.
3. **How does the model know what tools exist?** SK converts each function's name, `[Description]` and parameters into a JSON tool schema sent with the request.
4. **Auto vs manual invocation?** Auto: SK runs requested tools and loops. Manual: you get `FunctionCallContent`, decide, run, and return `FunctionResultContent`. Choose manual for side effects or approval.
5. **How do you stop an infinite tool loop?** An `IAutoFunctionInvocationFilter` that sets `context.Terminate = true` after N rounds (our `MaxToolRounds = 4`).
6. **How do you get reliable JSON?** Schema in the prompt + `ResponseFormat = "json_object"` + tolerant parsing with a fallback.
7. **Why scoped plugins?** They depend on scoped services (DB contexts, per-request trace). A singleton holding scoped dependencies is a captive-dependency bug.
8. **How do you unit-test SK without an LLM?** Register a fake `IChatCompletionService` that returns scripted `ChatMessageContent` (including `FunctionCallContent`).
9. **Can SK use local models?** Yes: any OpenAI-compatible endpoint (Ollama `/v1`), or the Ollama connector.
10. **SK vs LangChain vs LangGraph?** LangChain: Python component library. LangGraph: explicit stateful graphs with cycles and checkpoints. SK: .NET orchestration with model-driven tool calling; its graph-style counterpart is the Process/Agent Framework.
11. **When NOT to let the model decide?** When correctness matters more than flexibility: a fixed pipeline (`/sk/answer`, `/documents/search`) is predictable and easier to evaluate.

---

## 14. Notes and pitfalls (from building this)

- **Descriptions are prompt engineering.** Saying "Use it for any question about company rules…" made llama3.2 call the tool reliably.
- **Small models (3B) are weak at tool calling.** They sometimes skip the tool, drop citations, or make things up from weak passages. Guard with a fixed pipeline, a grading step, or a bigger model.
- **Timeouts:** the OpenAI connector defaults to 100 s. A local model on CPU can exceed that, so we set `NetworkTimeout` explicitly.
- **GPU check:** `ollama ps` should show GPU. If Ollama fell back to CPU, every SK call gets ~5× slower.
- **Don't double-rewrite:** the model already writes the search query, so `search_documents` turns the pipeline's LLM rewrite off.
- **DI deadlock:** never build a `Kernel` from the service provider inside a `KernelPlugin` factory.
- **Prompt files must be copied to output.** The csproj includes `Prompts/**` as content.

### Next: Stage 7 (Agentic AI)
ReAct loop (reason → act → observe), agentic RAG with a **grade-and-retry** step (fixes the dress-code hallucination), conversation memory across requests, and multi-agent collaboration.
