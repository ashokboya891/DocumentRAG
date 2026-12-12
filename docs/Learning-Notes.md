# My AI Learning Notes

One hour a day. One idea at a time. Read this before each session.

---

## Learning to-do (the road ahead)

**Rule: learn AI concepts in C# first, then learn Python by re-reading those same concepts in Python.**

- [x] **Foundations (Lessons 1–7)** in C#: LLM → prompts → HTTP → embeddings → RAG → tools → agents (ReAct).
- [ ] **Now, about 2 weeks: finish Stage 7 in C#**: planning (7.3) → tool calling + approval (7.4) → memory (7.5) → autonomous workflows (7.6) → agentic RAG (7.7) → multi-agent (7.8) → Microsoft Agent Framework (7.9).
- [ ] **Then, 2–3 weeks: Python basics only**: variables, lists, dicts, functions, classes, `pip`, virtual environments (`venv`). For a C# developer this is easy: Python is like C# without the types and braces.
- [ ] **Then: the same ideas, now in Python.** Read `langgraph-service` on branch `feature/langchain-langgraph`. It's the same RAG and agents, written with LangChain and LangGraph. Goal: "oh, I know this, it's just in Python."
- [ ] **Later:** FastAPI (start with my `CrossEncoderService`, a tiny first example), then Hugging Face models.

**Why Python matters (for later):**
- Most AI tools are written first in Python: LangChain, LangGraph, Hugging Face, PyTorch, the Cross-Encoder.
- Most tutorials, examples and new research are in Python.
- Some things only exist in Python. That's why this project needed a FastAPI service for the Cross-Encoder.

**Why not now:**
- **The ideas are the same in every language.** An LLM call is an HTTP POST, a tool is a function + description, and an agent is a loop + notebook. The language is just the pen.
- **Learning 2 new things at once is slow.** In C# I only fight the idea, not the syntax.
- **I'm close to the end of Stage 7.** Stopping in the middle means forgetting it.

### After Python: make this project "real-world ready"

**Where the project stands (checked 2026-12-12):** the AI part already matches real company systems: hybrid search, reranking, query rewriting, citations, evaluation, and agents with human approval. The **evaluation layer** (faithfulness, relevance, regression tests) is my strongest interview topic, because most beginners skip it.

**Layer 1: RAG, the "find and answer" part (already built)**
- **Reading documents:** PDF text extraction (`PdfTextExtractor`), plus OCR for scanned pages (`TesseractOcrService`).
- **Chunking:** split documents into small pieces (`TextChunker`), with parent chunks so the LLM gets more surrounding text.
- **No duplicates:** uploading the same file again replaces the old copy (`DocumentHashService`).
- **Embeddings + Qdrant:** pieces stored by meaning (`OllamaEmbeddingService`, `QdrantService`), and search can be limited to one document.
- **Hybrid search:** meaning search + keyword search together (`HybridSearchService`), which is what serious systems use.
- **Query rewriting / expansion:** the user's question is improved before searching (`QueryRewritingService`).
- **Reranking:** a Cross-Encoder (the Python FastAPI service) re-sorts the results so the best pieces come first (`CrossEncoderService`, `RerankerRouter`).
- **Answers with citations:** each answer says which document it came from (`PromptTemplates`, `AnswerWithCitations`).
- **Caching:** repeat questions are answered faster (`SearchResponseCache`).

**Layer 2: Evaluation, checking whether answers are good (already built)**
- **Retrieval metrics:** did search find the right pieces? (`RetrievalEvaluationService`)
- **Faithfulness:** did the answer stick to the documents, or did the LLM invent things? (`FaithfulnessEvaluationService`)
- **Answer relevance:** did the answer actually answer the question? (`AnswerRelevanceEvaluationService`)
- **Failure analysis:** when a test fails, explain why (`EvaluationFailureAnalyzer`).
- **Regression tests:** automatic tests against real policy PDFs (`tests/DocumentRAG.Tests/Evaluation`), so a code change can't silently make answers worse.

**What's missing is the "production shell" around the AI.** Real systems have it; mine doesn't yet. Learn these in order:

- [ ] **1. Streaming + Angular chat screen.** Words appear one by one, like ChatGPT. Quick win, close to my Angular skills.
- [ ] **2. Observability (watching the system).** Log every request: which chunks were found, tokens used, cost, time taken, which tools the agent called. Tools: OpenTelemetry, Langfuse. (I already have a start: `AgentTrace`.)
- [ ] **3. Security.**
  - Login (`[Authorize]`, there is none yet).
  - Per-user document permissions: HR must not see Finance documents. Each chunk gets a "who can see this" tag, and search filters by it.
  - Prompt-injection defence: a document that says "ignore your instructions" must not take control. Hide private data (phone numbers, emails).
- [ ] **4. Production basics.**
  - Retries when the LLM fails (Polly).
  - Rate limiting: every call costs money.
  - Durable storage: agent memory is in RAM + a JSON file, and the cache is in-memory. Move them to SQL / Redis so nothing is lost on restart or with 2 servers.
  - Background ingestion queue: big PDFs are processed in the background, not while the user waits.
- [ ] **5. Docker + Azure deployment.** Azure OpenAI and Azure AI Search are the cloud versions of Ollama and Qdrant.
- [ ] **6. MCP (Model Context Protocol).** The standard way to give agents tools. Turn my document search into an MCP server that Claude or VS Code can use.
- [ ] **7. Later topics:** GraphRAG (knowledge graphs), multimodal RAG (images and tables in PDFs), fine-tuning small models.

**Goal:** steps 1–4 done = a portfolio project I can explain in an interview.

---

## Part 1: The map (syllabus)

### Big picture in one sentence

> **The LLM is the brain that talks. Our code is the hands, the memory and the books.**

### Level A: Foundations (learn first, in order)

| # | Lesson | One-line idea | Status |
|---|--------|---------------|--------|
| 1 | What an LLM is | A smart autocomplete that guesses the next word | Done |
| 2 | Prompts | System message = rules, user message = question | Done |
| 3 | Calling the LLM from C# | It's just an HTTP POST | Done |
| 4 | Embeddings | Text becomes numbers; similar meaning gives similar numbers | Done |
| 5 | RAG | Find chunks, paste them into the prompt, let the LLM answer | Done |
| 6 | Tools | The LLM *asks*, our C# code *does* | Done |
| 7 | Agents | The LLM *chooses* which tool to use, maybe in a loop | Done |

### Level B: Stage 7, AI agents (after the foundations)

Each topic already has working code in `Services/Agents/` and a request in `DocumentRAG.http` (section 10).

| # | Topic | Main file | Try with |
|---|-------|-----------|----------|
| 7.1 | Agent fundamentals | `SimpleAgent.cs` | 10.1 |
| 7.2 | ReAct (think, act, observe loop) | `ReActAgent.cs` | 10.2 |
| 7.3 | Planning and reasoning | `PlanningAgent.cs` | 10.4 |
| 7.4 | Tool calling (+ human approval) | `ToolCallingAgent.cs`, `ApprovalStore.cs` | 10.5–10.8 |
| 7.5 | Agent memory (short and long term) | `AgentMemory.cs` | 10.9–10.13 |
| 7.6 | Autonomous workflows (background) | `AutonomousWorkflow.cs` | 10.14–10.16 |
| 7.7 | Agentic RAG | `AgenticRagAgent.cs` | 10.17–10.19 |
| 7.8 | Multi-agent systems | `MultiAgentTeam.cs` | 10.20 |
| 7.9 | Microsoft Agent Framework | `AgentFrameworkService.cs` | 10.21–10.23 |

### Level C: Things already built in this project (revisit later)

- **Better RAG**: query rewriting, hybrid search (vector + BM25), reranking (Cross-Encoder), small-to-big context, evaluation.
- **Semantic Kernel**: plugins, native vs prompt functions (`/sk/...` endpoints).
- **LangChain / LangGraph**: the Python version, on branch `feature/langchain-langgraph`.

These are all "make it better" layers on top of Level A. Learn them only once Level A feels easy.

### How each 1-hour session works

1. **Remember (5 min).** Write 3 lines from memory about the last lesson.
2. **Run it (15 min).** Call it, put a breakpoint, look at what goes in and what comes out.
3. **Change one thing (20 min).** Break it on purpose and see what happens.
4. **Explain it (15 min).** Write 3–5 lines in your own words.
5. **Stop (5 min).** Write one question for tomorrow.

---

## Part 2: Lessons

### Lesson 1: What an LLM really is

**Idea.** An LLM (Large Language Model) is software trained on huge amounts of text. It writes by **guessing the next word, again and again**. You type "The cat sat on the", it guesses "mat", then the next word, and so on.

**The 4 weaknesses.** Everything else in AI engineering exists to fix them:

| Weakness | Why | Fix (done by OUR code) |
|----------|-----|------------------------|
| No memory | Every call starts fresh | Save the chat and send old messages again each time (**memory**) |
| Bad at maths | It remembers patterns, it doesn't calculate | Give it a calculator **tool**; C# does the maths |
| Doesn't know your data | It never saw your company PDFs | Search the PDFs and paste the text into the prompt (**RAG**) |
| Can't do anything itself | It only produces text | Give it a list of tools; it picks one and C# runs it (**agent**) |

**Hallucination.** When the LLM doesn't know something, it may still invent a confident answer.

**Try it.** `ollama run llama3.2:3b`, then try: complete a sentence, ask "what did I ask before?" after restarting, ask `4837 * 2913` (the right answer is 14,090,181), and ask for your company's mileage rate.

**My Q&A**
- *What does an LLM do?* My answer: software trained on large data sets to understand human language and generate responses. ✅ Remember the key detail: it generates **one word at a time by guessing the next word**.
- *Why didn't it remember?* My answer: it has no memory. ✅
- *Why was the maths wrong?* It's like a child who memorised sums but never learned how to add. Small sums look right; big ones are guesses.
- *Why didn't it know the mileage rate?* My company's PDF was never in its training data, so it can only guess (hallucinate).
- *Which fix solves which weakness?* See the table above.

---

### Lesson 2: Prompts

**Idea.** A prompt is the text we send. It has two parts:
- **System message**: the rules ("You are an HR assistant. Answer in one sentence."). The user doesn't see it.
- **User message**: the question.

Analogy: a new employee. The system message is what the manager said on day 1; the user message is what a customer asks today.

**Try it (in `ollama run llama3.2:3b`).**
1. `What is leave?`: long, general answer.
2. `/set system You are a pirate. Answer in one short sentence.`: same question, different behaviour.
3. **RAG by hand:**
   `/set system Answer ONLY using the text below. If the answer is not in the text, say "I don't know". Text: Employees can claim INR 12 per km for their own car.`
   Ask about mileage and it says INR 12. Ask about the dress code and it says "I don't know".
4. `/set system Reply with JSON only, like {"tool": "calculate", "expression": "..."}`: it replies in JSON. **That's how agents pick tools.**

**My Q&A**
- *System vs user message?* My answer: the system message is an instruction for the LLM to follow. ✅ And the user message is the question; the LLM gets both together.
- *Why "I don't know" for the dress code?* My answer: the rule says that if the question is out of context, it should not give a wrong or irrelevant answer; instead it should say "I don't know". ✅
- *Why JSON?* My answer: our C# code reads JSON, so we tell the LLM to respond in that format. ✅

---

### Lesson 3: Calling the LLM from C#

**Idea.** Calling an LLM is **just an HTTP POST**, like any web API. Ollama is a small web server at `http://localhost:11434`.

**Try it.** In an `ollama-test.http` file:
```http
POST http://localhost:11434/api/chat
Content-Type: application/json

{
  "model": "llama3.2:3b",
  "stream": false,
  "options": { "temperature": 0 },
  "messages": [
    { "role": "system", "content": "Answer in one short sentence." },
    { "role": "user",   "content": "What is leave?" }
  ]
}
```
The answer is in `message.content` in the reply.

**Temperature** controls creativity. 0 is careful and repeatable; high values are creative and random. We use **0.1** for company answers, because they must be **correct and the same every time**.

**In the project:** `Services/OllamaChatService.cs`, method `SendAsync`.
- Lines 68–73: build `messages` with `role = "system"` and `role = "user"`.
- Lines 75–86: the request body (`model`, `stream`, `temperature`).
- Lines 90–91: `format = "json"`, used only when C# must read the reply.
- Line 93: `PostAsJsonAsync("api/chat", request)`, **the HTTP POST**.
- Line 106: read `message.content`.

This class is just the `.http` file written in C#.

**My Q&A**
- *How does C# talk to the LLM?* My answer: "Hand post call". Correct word: **HTTP POST**, the same thing Angular uses to call your API.
- *The two roles?* My answer: system for instructions, user for the question. ✅
- *Temperature?* My answer: it controls the LLM's creativity. ✅ We keep it low because company answers must be correct and repeatable.

---

### Lesson 4: Embeddings

**Problem.** The user asks "How much can I claim for driving my car?" but the PDF says "Mileage reimbursement: INR 12 per km". SQL `LIKE '%car%'` matches only **exact letters**, so it finds nothing.

**Idea.** An embedding model (`all-minilm`) turns any text into **384 numbers** (a vector). **Similar meaning gives similar numbers.** Think of it as a position on a map: "cat" and "kitten" are close together; "car" is far away, even though it's only one letter different from "cat".

**Cosine similarity** measures how close two vectors are: 1.0 is the same meaning, about 0 is unrelated. In the project: `AgentMemory.cs`, method `Cosine` (a simple loop of multiplications).

**Try it.**
```http
POST http://localhost:11434/api/embed
Content-Type: application/json

{ "model": "all-minilm", "input": ["cat", "kitten", "car"] }
```

**In the project:** `Services/OllamaEmbeddingService.cs`. The body is `model` + `input` + `keep_alive`, sent as an HTTP POST to `api/embed`, and it returns `float[][]`.
- `keep_alive` means "keep the model in memory for a while", so the next call is fast.
- My PC is slow because `OLLAMA_MAX_LOADED_MODELS=1` allows only one model at a time, so Ollama keeps swapping models.

**When a PDF is uploaded:**
1. It's cut into **chunks**.
2. Each chunk becomes 384 numbers.
3. **Qdrant** (a vector database) stores the chunk **text + its vector**.

Qdrant quickly answers one question: *"Which chunks are closest in meaning to my question?"*

**My Q&A**
- *Why can't `LIKE` find it?* (I skipped this.) `LIKE` matches exact letters, and the PDF never says "car". Embeddings match **meaning**.
- *What is an embedding?* My answer: converting normal text into numeric vectors. ✅ Add: **so that similar meaning gives similar numbers.**
- *What does Qdrant store?* My answer: raw data in chunks. Half right: it stores **chunk text + vector**, and answers "which chunks are closest in meaning to my question?"

---

### Lesson 5: RAG (everything joins together)

**RAG stands for Retrieve, Augment, Generate.**
1. **Retrieve**: find related chunks in Qdrant (Lesson 4).
2. **Augment**: **paste those chunks into the prompt**, above the question (Lesson 2, Test 3). "Augment" just means "add to".
3. **Generate**: send it to the LLM with an HTTP POST and get the answer (Lesson 3).

Analogy: an open-book exam. The librarian (Qdrant) finds the right pages, and the student (the LLM) answers from them.

**In the project:** `Controllers/DocumentsController.cs`, method `SearchCoreAsync`.
- Line 370, `RetrieveCandidatesAsync`: **Retrieve**.
- Line 414, `GenerateAnswerAsync(question, context)`: **Augment + Generate**.
- Line 427: return the answer.
- Ignore for now: rewriting, reranking and small-to-big. These are just "find better pages" improvements.

**The prompt:** `Services/PromptTemplates.cs`.
- Lines 15–30, the system message: "Answer strictly from the sources… if not found, reply 'I could not find…'".
- Lines 47–55, the user message:
  ```
  Sources:
  [1] (TravelPolicy.pdf)
  Mileage reimbursement: INR 12 per km...

  Question: What is the mileage rate...?
  ```
- The answer is **normal text, not JSON** (`JsonOutput = false`), because a human reads it. JSON is only for replies C# must read.

**Watch it live.**
1. Set breakpoints at `DocumentsController.cs:414` and `OllamaChatService.cs:93`.
2. Run request 3.1. Answers are cached, so change the wording a little.
3. Hover over `context`, then over `messages`, and look at the second item (`role = "user"`).

**My Q&A**
- *What do R, A, G mean?* My answer: retrieve related chunks, turn them into something meaningful (augment), generate the response using the LLM. Mostly right: **Augment = paste the chunks into the prompt.**
- *What's inside the user message?* My answer: "the response from the LLM in JSON". ❌ Not quite: it's the **chunks pasted above the question** ("Sources: [1]… Question: …"), and the answer is plain text, not JSON. Look again at line 93 → `messages` → item 2.
- *How is RAG like Lesson 2, Test 3?* My answer: we give the LLM the required information from the retrieved chunks; if it finds what it needs it answers, otherwise it says not found. ✅ RAG does the pasting **automatically**.

---

### Lesson 6: Tools (the LLM asks, C# does)

#### 6.1 The problem
From Lesson 1, the LLM is bad at maths and **cannot run any code**. It only writes text.

#### 6.2 The idea: a restaurant
We give the LLM a **menu of tools**. The LLM can't cook; it only **writes the order**. Our C# code is the **kitchen**.

- **Menu**: the list of tools, each with a name and a description.
- **Customer (the LLM)**: reads the menu and writes an order (JSON): `{"tool": "calculate", "expression": "17*23"}`.
- **Kitchen (C#)**: runs the real method and gets `17*23 = 391`.
- **Waiter**: brings the result back to the LLM, which writes the final answer.

> **The LLM never runs anything itself. It only asks.**

#### 6.3 The 3 parts of a tool (a menu card)
```csharp
[Description("Does arithmetic exactly. Always use it instead of calculating yourself.")]  // 2. DESCRIPTION
public static string Calculate(                                                         // 1. NAME
    [Description("Numbers with + - * / and parentheses, e.g. '3 * 250'")] string expression) // 3. PARAMETERS
{
    var value = Calculator.Evaluate(expression);   // the kitchen: real C# maths
    ...
    return $"{expression} = {valueText}";          // the result we give back
}
```
1. **Name**: `calculate`, what the LLM writes to choose it. It's registered in `AgentTools.cs` line 61.
2. **Description**: tells the LLM *when* to use it.
3. **Parameters**: tells the LLM *what to send*.

It's like a menu card: the dish name, what the dish is, and the choices to fill in ("spicy or mild?").

#### 6.4 The 3 message roles
- `system`: the rules.
- `user`: the question, or a tool result.
- `assistant`: **what the LLM said earlier**.

It's like showing someone a WhatsApp chat: they can see **who said what**, so it makes sense.

#### 6.5 Try it by hand: I am the kitchen (`ollama-test.http`)
**Round 1: the LLM reads the menu and orders.**
```http
POST http://localhost:11434/api/chat
Content-Type: application/json

{
  "model": "llama3.2:3b",
  "stream": false,
  "format": "json",
  "messages": [
    { "role": "system", "content": "You can use these tools:\n- calculate: does arithmetic exactly. arguments: {\"expression\": \"...\"}\n- get_date: returns today's date. arguments: {}\nReply with JSON only: {\"tool\": \"<name>\", \"arguments\": {...}}" },
    { "role": "user", "content": "What is 4837 * 2913?" }
  ]
}
```
→ `{"tool": "calculate", "arguments": {"expression": "4837 * 2913"}}`. **That's the order.**

**Round 2: I am the kitchen.** The Windows Calculator gives 4837 × 2913 = **14090181**.

**Round 3: give the result back to the LLM.**
```http
POST http://localhost:11434/api/chat
Content-Type: application/json

{
  "model": "llama3.2:3b",
  "stream": false,
  "messages": [
    { "role": "user", "content": "What is 4837 * 2913?" },
    { "role": "assistant", "content": "{\"tool\": \"calculate\", \"arguments\": {\"expression\": \"4837 * 2913\"}}" },
    { "role": "user", "content": "Tool result: 4837 * 2913 = 14090181. Now answer the question in one sentence." }
  ]
}
```
→ Now the answer is **correct**, because the maths was done **outside** the LLM.

#### 6.6 Why we send "the whole story" again (very important)
Each call to the LLM is like **talking to a new person who has never met you**.
- **Call 1:** "What is 4837 × 2913?" gets the reply "use calculate".
- **Call 2:** a *fresh* LLM. If we only send `Tool result: 14090181`, it thinks: *"What number? What question?"*

So in call 2 we **tell the whole story again**: the question, what it decided, and what the tool returned.

**Two ways to remind the LLM:**
1. **Send the whole chat** (`user`, `assistant`, `user`). This is how chatbots and "real" native tool calling work (later lessons).
2. **Pack the facts + question into one user message.** This is how **our project** does it, in `AgentWriter.cs` line 36:
   ```
   Facts:
   17 * 23 = 391

   Question: What is 17 * 23?

   Answer:
   ```
   This is the same trick as RAG (Lesson 5): paste the facts above the question.

> **The LLM has no memory, so we give it everything it needs in every call.** (One of the most important ideas in AI engineering.)

#### 6.7 Tools in the project: `Services/Agents/AgentTools.cs`
Each tool is **just a normal C# method with descriptions on it**, like a repository method with a comment the LLM can read.
- `Calculate` (line 217): real maths with `Calculator.Evaluate`. It returns `"17*23 = 391"`, not just `391`, so the answer step knows *what* was calculated.
- `GetDate` (line 228): just `DateTime.Today.AddDays(daysFromToday)`.
- `ListDocumentsAsync` (line 196): reads the file names from Qdrant.
- `SearchAsync` (line 71): **RAG from Lesson 5, turned into a tool.** (Skip its inside for now.)
- `Submit` (line 236): it does **not** submit; it waits for human approval.

  > **Never let an LLM do something important without a person checking.**

- Lines 56–63: `AIFunctionFactory.Create(...)` reads the `[Description]` attributes automatically and builds the menu. The descriptions become the same menu text I wrote by hand in Round 1.
- `AgentToolbox.Describe()` turns that menu into text for the prompt (`SimpleAgent.cs` line 45).

#### 6.8 `SimpleAgent.cs` step by step (example: "What is 17 * 23?")

**Line 45: the menu goes into the prompt.** We pass not just tool *names* but the **full menu**: name + description + which arguments each tool needs. So the LLM decides **two things at once**:
- **which tool**: `"calculate"`
- **what to send it**: `{ "expression": "17 * 23" }`

**Line 50: the LLM decides (Round 1).**
```
tool         = "calculate"
rawArguments = { "expression": "17 * 23" }
```

**Line 65: `ReadArguments`, reading the order properly.**
```csharp
var arguments = _tools.ReadArguments(tool, rawArguments);
```
→ `arguments = { expression: "17 * 23" }`

**Line 66: `InvokeAsync`, the kitchen cooks (Round 2).**
```csharp
var observation = await _tools.InvokeAsync(tool, arguments, ct);
```
It **looks up the tool by name** ("calculate") in the list from `AgentTools`, then **runs that C# method**.
→ `observation = "17 * 23 = 391"`

**"Observation"** just means **"what we saw after doing the action"**, which is the tool's result.

**Lines 69–74: did the kitchen fail?**
```csharp
var facts = observation;
if (AgentToolbox.IsFailure(observation))
{
    facts = "";
}
```
If a tool fails (search found nothing, or a broken expression), `observation` is an **error message, not a fact**. We empty `facts`, so the LLM never answers from an error message.

**Line 76: write the final answer (Round 3).**
```csharp
var answer = await _writer.WriteAsync(question, facts, ct);
```
It sends the question + the tool result to the LLM, which writes a nice sentence: "17 × 23 is 391."
If `facts` is empty, the writer **doesn't even ask the LLM**. It directly says "I could not find this information", so nothing gets invented.

**Line 77: `Finish`.**
```csharp
return _run.Finish("7.1 Simple agent", answer);
```
It packs the answer + the diary of steps (perceive, decide, tool...) into the JSON API response.

**The whole method in one picture:**
```
Question "17 * 23?"
   → LLM picks a tool       (line 50)    = Round 1: the order
   → clean up the order     (line 65)
   → C# runs Calculate      (line 66)    = Round 2: the kitchen
   → error? empty facts     (lines 69-74)
   → LLM writes the answer  (line 76)    = Round 3: the result goes back
```

#### 6.9 `ReadArguments` in detail (`AgentToolbox.cs` lines 225–310)

**Why it exists.** The C# method is `Calculate(string expression)`. To call it, C# needs a **clean dictionary** with the **exact parameter name**:
```
{ "expression": "17 * 23" }
```
**What is a dictionary?** `Dictionary<string, object?>` is a list of **name → value** pairs, like a form with labelled boxes. The name is the box label (`"expression"`) and the value is what's written in it (`"17 * 23"`).

The LLM is a small, sloppy model. We *asked* for that format, but it **doesn't always obey**. `ReadArguments` is like a **receptionist fixing a badly filled form**.

**First: find the tool's form** (lines 229–247). It looks up "calculate" and learns that **it needs one box, called `expression`**.

**Then, the 4 messy ways the LLM writes it:**

| Case | What the LLM wrote | Fixed to | Line |
|------|--------------------|----------|------|
| 1. Just the value, no name | `"17 * 23"` | `{ "expression": "17 * 23" }` | 258 |
| 2. Correct (happy path) | `{ "expression": "17 * 23" }` | copied as it is | 274 |
| 3. Wrong box name | `{ "input": "17 * 23" }` | `{ "expression": "17 * 23" }` | 293 |
| 4. Value inside the tool name | `tool = "calculate(expression=17*23)"` | `{ "expression": "17*23" }` | 299 |

Cases 1 and 3 work because there's **only one box**, so it's clear where the value goes.

> **ReadArguments converts "whatever the LLM wrote" into "exactly what the C# method needs."**

You can treat it as a helper. If the LLM were perfect, this method wouldn't be needed. It exists only because small models make mistakes.

#### 6.10 Debugging: how to watch it
1. Remove all breakpoints with **Ctrl+Shift+F9**.
2. Set only 3 breakpoints in `SimpleAgent.cs`:
   - **Line 50**: the LLM chooses.
   - **Line 66**: C# runs the tool.
   - **Line 76**: the LLM writes the answer.
3. Send the request from **Swagger**: `http://localhost:5017/swagger`, then **POST /agents/simple**, then **Try it out**, enter `{ "question": "What is 17 * 23?" }`, then **Execute**.
4. At each stop, press **F10** (step over) once, then hover over the new variable: `decision`, then `observation`, then `answer`. Press **F5** to go to the next stop.

#### 6.11 Problems I hit today and what they meant
**"Timeout of 20 seconds"**
- At a breakpoint, **the whole app is frozen**. The tool that sent the request waits 20 seconds, then gives up.
- The app itself doesn't give up (its Ollama timeout is 120 s). Only the waiting window stopped waiting.
- It's like ordering food, then hanging up because the cook was slow.
- **Fix:** use **Swagger** while debugging. It has no 20-second limit.

**"It keeps coming back to the same method"**
- In the simple agent, **the LLM is called 2 times**, so a breakpoint in `OllamaChatService.cs` line 93 (the HTTP POST) is hit twice:
  ```
  1st stop at line 93  →  from SimpleAgent line 50  (choose the tool)
  2nd stop at line 93  →  from SimpleAgent line 76  (write the answer)
  ```
- Same method, two different jobs, like calling the same waiter twice: once to order, once for the bill.

**"403 Forbidden" when calling Ollama from a browser website**
- It's not a CORS bug. **Ollama blocks websites on purpose.**
- A browser adds a note saying which website the request came from. Ollama only accepts requests from my own PC's programs.
- This protects me: otherwise any website I visit could secretly use my Ollama.
- **Fix:** use the `.http` file in VS Code ("REST Client" extension, then **Send Request**), or Postman desktop.
- **Don't** set `OLLAMA_ORIGINS` to allow websites.

**"cudaMalloc failed: out of memory"**
- The **graphics card (4 GB) was full**. The model needs about 1.8 GB free to load.
- Check with `nvidia-smi` (GPU processes) and `ollama ps` (loaded models). Free memory with `ollama stop <name>`, by stopping other apps, or by closing heavy GPU programs.
- How to read `ollama ps`:
  - `20%/80% CPU/GPU` means the model only partly fits in the GPU, so some runs on the CPU. That's fine, just slower.
  - `UNTIL 4 minutes from now` means Ollama unloads the model after 4 idle minutes, so the next request is slower while it reloads.
- The Cross-Encoder says `on cpu`, so it **doesn't** use the GPU and isn't the problem.

#### 6.12 My Q&A
- *Can the LLM run C# itself? Who runs the tool?* My answer: no, we run our code through our internal calls. ✅ Our C# runs it (`InvokeAsync` → `Calculate`).
- *The 3 parts of a tool?* My answer: decision, observation, final answer. ❌ Those are the **agent steps** (keep them for Lesson 7). The tool parts are **name, description, parameters**.
- *Why send the `assistant` message back in Round 3?* (I didn't run Round 3; it was blocked by the GPU error.) Because the LLM has no memory. `assistant` = "this is what YOU said earlier", so "Tool result: 391" makes sense.
- *My understanding of SimpleAgent:*
  1. We pass the question + the tool menu, and the LLM decides the tool. ✅ (It decides the **arguments** too.)
  2. `ReadArguments`: I didn't understand it at first. It's the receptionist fixing the form (6.9).
  3. `InvokeAsync`, then `RunAsync`: C# calculates. ✅
  4. The lines after that: understood. ✅
- *What is the purpose of sending the whole story again?* The LLM forgets between calls, so every call must carry everything it needs (6.6).

---

### Lesson 7: Agents (the LLM chooses, in a loop): ReAct

#### 7.1 The problem
The simple agent (Lesson 6) asks the LLM **once**: "Which tool?" Some questions need **more than one step**:
> *"I drove 150 km for work in my own car. How much can I claim?"*

1. **Search** the policy for the rate → INR 12 per km.
2. **Calculate** 150 × 12 = 1800.
3. **Answer**: INR 1800.

The LLM **can't know step 2 until it has seen the result of step 1**.

#### 7.2 The idea: Lesson 6 inside a loop (ReAct = REason + ACT)
```
repeat:
    THINK   → LLM: "What should I do next?"
    ACT     → C#: run that tool
    OBSERVE → write the result in a notebook
until the LLM says "finish"
```
Analogy, a detective:
- Thinks "I need the rate", looks in the file, writes it in a notebook.
- Thinks "Now multiply", uses the calculator, writes it in the notebook.
- Thinks "I have everything", answers.

**The notebook is the key.** The LLM has no memory, so **every round we send the whole notebook again**.

#### 7.3 System message vs user message in the loop
- **System message = the rules + the tool menu.** It **never changes** between rounds. It's built once, before the loop (`ReActAgent.cs` lines 49–57).
- **User message = Question + "Steps so far" (the notebook) + "Next step:".** It **grows every round**.

My mistake while trying: I put the new notebook entry into the **system** message. ❌ It belongs in the **user** message under "Steps so far".

#### 7.4 Try it by hand (`ollama-test.http`): I ran an agent myself
**Round 1**, user message:
```
Question: I drove 150 km for work in my own car. How much can I claim?

Steps so far:
(none)

Next step:
```
→ `search_documents` ("I need the mileage rate").

**Round 2**, the notebook gets one entry:
```
Steps so far:
Thought: I need the mileage rate
Action: search_documents(mileage rate)
Observation: Mileage: INR 12 per km for personal cars.
```
→ `calculate` with `150 * 12`.

**Round 3**, the notebook gets two entries:
```
Steps so far:
Thought: I need the mileage rate
Action: search_documents(mileage rate)
Observation: Mileage: INR 12 per km for personal cars.

Thought: multiply
Action: calculate(150*12)
Observation: 150*12 = 1800
```
→ My real result: `{"thought": "Calculate the amount that can be claimed", "action": "finish", "arguments": {"value": 1800}}` ✅

```
Round 1: empty notebook     → search_documents
Round 2: + rate INR 12      → calculate
Round 3: + 150*12 = 1800    → finish
```
> **Same system message all 3 times. Only the notebook changed, and that changed the LLM's choice. That's the whole secret of an agent.**

#### 7.5 Things I learned from the Ollama reply
- **`"arguments": {"value": 1800}` on `finish`.** Our code **ignores it**. On `finish` the loop stops, and the **writer** writes the answer from the real tool results (`ReActAgent.cs` line 132). That's safer than trusting the LLM's own number.
- **`prompt_eval_cached_count: 181` of 182.** Ollama reused 181 prompt pieces from the previous request, because the beginning was the same. That's why the system message comes **first** and stays **the same**: it's faster.
- **Durations are in nanoseconds** (divide by 1,000,000,000 to get seconds):
  - `total_duration` 1212619500 is 1.2 s.
  - `load_duration` 0.016 s means the model was already loaded.
- **Token** = a small word piece the LLM reads and writes, roughly ¾ of a word. `eval_count: 29` means it wrote 29 tokens. More tokens means more time.

#### 7.6 The loop in the project: `Services/Agents/ReActAgent.cs`
- Line 44: `notebook`, which starts empty.
- Lines 49–57: the system prompt (rules + `Describe()` menu), built once.
- Line 59: **the loop**, at most `MaxSteps` (5) rounds.
- **1. REASON**, lines 69–75: "Question + Steps so far + Next step:" is sent to the LLM. The reply is `turn` (thought, action, arguments).
- **2. Does it want to stop?** Lines 92–97: `finish` ends the loop.
- **3. Is it repeating itself?** Lines 112–119.
- **4. ACT**, line 122: `InvokeAsync`, the same as Lesson 6.
- **5. OBSERVE**, lines 125–128: Thought / Action / Observation are appended to the notebook.
- Line 132: after the loop, the writer writes the final answer from the evidence.

#### 7.7 The 3 safety guards (plain C# `if`s)
1. **At most 5 rounds** (line 59). Otherwise it could loop forever and cost a lot.
2. **It can't finish without looking first** (lines 102–109). If it says `finish` with an empty notebook, we search instead. Otherwise it would answer from its own guess, which is hallucination.
3. **Stop if it repeats a step** (lines 112–119). The same action gives the same result, so it's stuck.

> **The LLM chooses, but our code sets the rules.**

#### 7.8 What happens inside line 122 when the action is `search_documents`
It's like an API call going **Controller → Service → Repository → Database**:
```
ReActAgent.cs:122          InvokeAsync("search_documents", {query: "mileage rate"})
   ▼
AgentToolbox.cs:142        InvokeAsync     finds the tool by name, writes "tool" in the diary
   ▼
AgentToolbox.cs:327        RunAsync        checks the arguments, catches errors
   ▼
AgentToolbox.cs:368        function.InvokeAsync(...)   calls the real C# method
   ▼
AgentTools.cs:71           SearchAsync(query)          ← THE TOOL
   ▼
AgentTools.cs:120          FindAsync(query)            asks RAG, checks the results are good
   ▼
RetrievalPipeline.cs:100   RunAsync(query)             ← RAG from Lesson 5
   ├─ line 107  RetrieveCandidatesAsync   embed the question, ask Qdrant (RETRIEVE)
   ├─ line 109  RerankAsync               sort the chunks, best first (Cross-Encoder)
   └─ line 111  BuildContext              keep the top chunks
   ▼
SearchAsync numbers the chunks [1], [2]... → back at line 122: observation = "[1] Mileage: INR 12 per km..."
```
**The same chain in 3 groups:**
1. **The toolbox, the "receptionist"** (`AgentToolbox.cs`): `InvokeAsync` → `RunAsync`. "Which tool? Are the arguments OK? Run it safely." It's the same for every tool.
2. **The tool** (`AgentTools.cs`): `SearchAsync` → `FindAsync`. "Search, and only return results that are really good."
3. **RAG, already known** (`RetrievalPipeline.cs`): `RetrieveCandidatesAsync` → `RerankAsync` → `BuildContext`.

> **The search tool is just RAG's "Retrieve" step, wrapped as a tool, so the agent can choose to use it.**

Compare with `calculate`, where the chain is short:
`ReActAgent:122 → Toolbox InvokeAsync → RunAsync → AgentTools.Calculate → Calculator.Evaluate → "150*12 = 1800"`

**Debugging rule:**
- **Don't press F11** (step into) on line 122, or you'll fall down all the layers. Press **F10** (step over) and just look at `observation`.
- To see the search, set **one** breakpoint at `AgentTools.cs` line 76 and hover over `query`.
- At line 122, think only: *"The agent asked for a tool. C# ran it. `observation` is the result."* How the tool works inside is the tool's business, like calling a repository method without reading the SQL.

#### 7.9 Where the ranking call to FastAPI is made
The exact line is `Services/CrossEncoderService.cs` line 37:
```csharp
var response = await _httpClient.PostAsJsonAsync("rerank", request, cancellationToken);
```
It's an **HTTP POST again**: `POST http://127.0.0.1:8000/rerank` (the Python FastAPI service).

The chain from the agent:
```
ReActAgent.cs:122            InvokeAsync("search_documents")
  → AgentTools.cs:71         SearchAsync
  → AgentTools.cs:130        _pipeline.RunAsync
  → RetrievalPipeline.cs:109 RerankAsync
  → RetrievalPipeline.cs:246 _rerankerRouter.RerankAsync
  → RerankerRouter.cs:74     CrossEncoder mode → _crossEncoder.RerankAsync
  → CrossEncoderService.cs:37  POST /rerank
```
**`RerankerRouter`** is a small "switch" that picks **which** reranker (`Baseline`, `Llm`, `CrossEncoder`). If FastAPI is down, it **falls back** to the original order, so the app still works.

**What is sent** (lines 29–35):
```json
{ "question": "mileage rate", "documents": ["chunk 1...", "chunk 2...", "chunk 3..."], "top_k": 3 }
```
**What comes back:** a score per chunk, `{ "results": [ { "index": 1, "score": 0.92 }, ... ] }`. Lines 56–67 sort by score (highest first), keep the top ones, and set `RerankScore`.

**Why a second ranking?**
- **Qdrant (embeddings)** is **fast but rough**. It finds ~20 chunks that roughly match, like picking 20 books by their covers.
- **The Cross-Encoder** is **slower but much more accurate**. It reads the question **and** each chunk *together*, like reading the first page of each book.
- **Qdrant finds the candidates, then the Cross-Encoder picks the best.**
- The agent uses the score too. In `AgentTools.cs` line 148, a score of **≥ 0.3** means "trust this". Lower scores go to an extra check (the grader).

**Try it by hand:**
```http
POST http://127.0.0.1:8000/rerank
Content-Type: application/json

{
  "question": "How much can I claim for driving my car?",
  "documents": [
    "Employees must wear ID badges at all times.",
    "Mileage reimbursement: INR 12 per km for personal cars.",
    "The cafeteria opens at 8 am."
  ]
}
```
→ Index 1 (mileage) gets the highest score, even without the words "driving" or "claim".

#### 7.10 Watch it live
1. Start the app and the Cross-Encoder, then open Swagger.
2. Remove all breakpoints (Ctrl+Shift+F9).
3. Set breakpoints at `ReActAgent.cs` lines **75** (think), **122** (act) and **125** (notebook).
4. **POST /agents/react** with `{ "question": "I drove 150 km for work in my own car. How much can I claim?" }`
5. Each round, use F10 and hover over `turn`, `observation` and `notebook`. Watch the notebook grow.
6. In the response, `steps` is the whole diary.

#### 7.11 My Q&A
- *Difference between the simple agent and ReAct?* My answer: the simple agent can do only one task (search **or** calculate), but ReAct does several, with a loop and a notebook that tells it which steps are already done, so it continues with the next one. ✅
  - Small word fix: it's a **loop** (`for`), not *recursive*. Recursion means a method calling itself, which we don't do here.
- *Why send the whole notebook every round?* My answer: the LLM has no memory, so we tell it "up to here we've already done this, continue from here", giving it context with the notebook. ✅
- *The 3 safety guards, and why?* My answer: (a) check whether it's repeating one step; (b) it tries to finish without invoking tools. 2 of 3 ✅
  - Missing: **(c) at most 5 rounds** (`MaxSteps`), so it can't loop forever and burn time and money.
  - The "why" for each:
    - (a) **Repeat**: the same action gives the same result, so it's stuck. Stop.
    - (b) **Finish without looking**: it would answer from its own guess (hallucination). Search first.
    - (c) **Max rounds**: a small model may never say "finish". Stop after 5.

---

### Lesson 7.3: Planning (plan first, then do)

#### 7.3.1 The idea
- **ReAct** decides **one step at a time**: "What next?", act, "What next?", act...
- **Planning** thinks **ahead**. It **writes the whole to-do list first**, then does every item.

Analogy, shopping:
- **ReAct** = walking around the shop, and at each shelf thinking "what else do I need?"
- **Planning** = writing a **shopping list at home**, then picking up each item from its aisle.

#### 7.3.2 When is each one better?
- **ReAct**: when the next step **depends on the last result** (find the rate, *then* multiply).
- **Planning**: when the parts are **known from the start** (several separate questions in one).

Example: *"What is the minimum password length, **and** how early must I request an international trip?"* gives 2 separate searches. ReAct might answer part 1, say "finish", and forget part 2. Planning doesn't forget, because the list is written first.

#### 7.3.3 Try it by hand (`ollama-test.http`)
```http
POST http://localhost:11434/api/chat
Content-Type: application/json

{
  "model": "llama3.2:3b",
  "stream": false,
  "format": "json",
  "messages": [
    { "role": "system", "content": "You plan searches in the company policy documents. Split the question into its separate parts and write one complete short question per part. Do not answer.\nReply with JSON only: {\"searches\": [\"<question>\", \"<question>\"]}" },
    { "role": "user", "content": "Question: What is the minimum password length, and how early must I request an international trip?" }
  ]
}
```
→ A list of 2 questions. That's the plan. **One LLM call makes the whole plan.** Try a 3-part question and see if you get 3 items.

#### 7.3.4 The code: `Services/Agents/PlanningAgent.cs` (5 steps)
1. **PLAN** (line 43): `PlanAsync` sends the planning prompt (lines 118–121, the same text as Part A) and returns a `List<string>`.
   - Guards: **at most 4 items** (line 135) and no duplicates (line 145).
   - If the plan is empty, the question itself becomes the plan (line 47).
2. **EXECUTE** (lines 55–63): a normal C# `foreach` walks the list and calls `SearchAsync` for each item. Items that found nothing go into `failed`.
3. **RE-PLAN** (lines 66–100): if some searches failed, ask the LLM **once** for different words ("biscuits" → "cookies"). It's only once (a guard), and only **new** words it hasn't tried yet (line 81).
4. **CALCULATE if needed** (lines 154–196):
   - First, **C# checks** whether the question has a digit (lines 157–171). No number means no maths, so we don't waste an LLM call.
   - If there is one, the LLM **writes** the sum (e.g. `150 * 12`) but doesn't solve it (line 177).
   - The calculator tool solves it (line 195). The LLM orders, and C# cooks.
5. **ANSWER** (line 109): the writer combines all the facts into one answer.

#### 7.3.5 My good catch: "the LLM IS called inside the foreach!"
I first said "the LLM is not asked anything in the `foreach`". That was too simple. The correct version:

> In the `foreach`, the LLM is **not asked to DECIDE anything** (not "which tool?", not "what next?", not "am I done?"). **C# decides** to search every item. But **inside** the search tool there are AI **helpers**.

Inside `SearchAsync` (`AgentTools.cs`):
- **Always:**
  - The **embedding model** (`all-minilm`) turns the query into numbers. It's not the chat LLM and never decides anything.
  - The **Cross-Encoder** (FastAPI) ranks the chunks. Also not the chat LLM.
- **Sometimes, the chat LLM (llama3.2) is called:**
  - **The grader** (line 185), only if the Cross-Encoder score is **below 0.3** (the result looks doubtful). It asks "are these chunks really about the question?"
  - **The query rewriter** (lines 93–95), only if the first search found **nothing**. It tries again with better words.

**The real difference is who is the boss of the loop:**
```
ReAct:     LLM is the boss every round
           LLM decides → "search X" → C# runs it
           LLM decides → "calculate" → C# runs it
           LLM decides → "finish" → stop

Planning:  LLM is the boss only once, at the start
           LLM decides once → plan [A, B]
           C# foreach: search A, search B   (the tool may use AI helpers inside)
```
The grader and rewriter are like a **librarian's assistant**: they help find a good book, but they don't choose what to do next.

> **Lesson: always follow the method calls down to see what really runs.**

#### 7.3.5b Who decides to search each item? (explained simply)
**The question:** in step 2 (execute), who decides "now search this item": the LLM or C#?

```csharp
foreach (var query in plan)                             // for each item on the list...
{
    var result = await _tools.SearchAsync(query, ct);   // ...search it
}
```
Is the LLM asked "should I search this?" anywhere here? **No.** The `foreach` just goes down the list:
```
plan = [ "minimum password length", "international trip request timeline" ]

foreach → item 1 → search it
foreach → item 2 → search it
foreach → list finished → stop
```
**C# decides.** It's a normal loop, like looping through a `List<Order>` in my app.

- **ReAct**: every round, the LLM is asked "what next?" (`ReActAgent.cs` line 75). **The LLM decides each step.**
- **Shopping**:
  - The **LLM** = me at home, writing the list. That's step 1, done once.
  - **C#** = a helper who takes the list to the shop and picks each item. The helper doesn't call me at every aisle to ask "what next?".
- The **`grade`** steps are a quality check *inside* each search. They don't decide what to do next.

> **C# decides to search each item, using the `foreach`. The LLM only made the list at the start.**

#### 7.3.6 The grader, explained properly
- It's asked: *"Do these chunks really answer the question?"* It must reply with **Relevant: yes/no** plus an **Evidence quote** copied from the chunk.
- **C# checks the quote really exists in the chunk** (`PassageGrader.IsQuoteFrom`: at least 3 words, 80% matching). That stops the grader from inventing facts.
- **Relevant** → the chunks are returned to the agent as the observation.
- **Not relevant** → the search returns "nothing found". The planner marks that item as **failed**, so it goes to step 3 (**re-plan** with different words).
- It doesn't "reassign" or change the chunks. It only says **keep them or throw them away**.

#### 7.3.7 My real run (POST /agents/plan)
```
Step 1  plan    "minimum password length | international trip request timeline"
Step 2  grade   relevant   "Passwords must be at least 14 characters long..."   ← item 1
Step 3  tool    search_documents(minimum password length)
Step 4  grade   relevant   "International travel ... at least 14 days before departure."  ← item 2
Step 5  tool    search_documents(international trip request timeline)
Step 6  answer  both facts combined
```
- **No `calculate` step**: there are no digits in the question, so C# skipped it without asking the LLM.
- **The final answer is cleaner than step 6**: `CleanAnswer` removed the opening "According to the facts,".
- **`llmCalls: 4`**: plan + grade (password) + grade (trip) + write the answer. That's fewer than ReAct would need.
- **`elapsedMs: 1885826`** is about 31 minutes, **because the app was frozen at my breakpoints**. `atMs` shows the plan was ready at 5 minutes, while I was reading line 50. Without breakpoints it takes about 20–40 seconds.
- **`sources`**: 5 chunks were found, but the answer cites only [1] and [3], the ones with the facts.

#### 7.3.8 Watch it live
Breakpoints: line 50 (`plan`), line 57 (once per item, `query`), line 109 (`_run.Evidence`). Use F10 only. Optionally add `AgentTools.cs` line 185 to see the grader being hit.

#### 7.3.9 My Q&A
- *ReAct vs planning?* My answer: ReAct is useful when the second step depends on the first one ("what next, what next"). Planning makes a to-do list from the user's input first, then works through it, which is more efficient. ReAct = shopping by circling around picking items; planning = writing the list and picking each item from its aisle. ✅
  - Add: planning is **more efficient** (fewer LLM calls) but **less flexible**, because the plan is fixed at the start. If item B depends on the result of item A, planning can't adapt; ReAct can.
- *Who decides to search each item, and what were the `grade` steps?* My answer: the grader is used when the relevance score is low; it checks relevance and, if relevant, it's used. Mostly ✅
  - The part I didn't understand: **C# decides** to search each item (the `foreach`), not the LLM.
  - The grader doesn't "reassign". It says **keep** (relevant) or **throw away** (not relevant → failed → re-plan). See 7.3.6.
- *A planning example and a ReAct example?* ✅ Both good.
  - Planning: "What is my current WFH policy, how do I apply for shift allowance, and how much is deducted for company welfare from my payslip?" These are 3 separate parts, all known at the start.
    - Note: "**my** payslip" is personal data. Policy documents may say the welfare *rule*, but not *my* deduction. That part would end in "not found" (or need a payroll tool).
  - ReAct: "If I use my personal vehicle for company purposes, how much can I claim for 150 km?" ✅ I must find the rate first, **then** multiply.

---

### Lesson 7.4: Tool calling (built-in) + human approval

Two ideas: **(A)** the model's built-in tool calling, and **(B)** human approval for actions.

#### 7.4.1 (A) Old way vs built-in way
**In both ways, the LLM still decides which tool to use.** Only **how the menu and the order travel** changes.

**Old way (Lessons 6–7.3), "by hand":**
- Menu: written as **text** inside the system prompt.
- We beg: "Reply with JSON only: {"tool": ...}".
- The LLM writes the order as **JSON text**. We parse it ourselves, and `ReadArguments` fixes the mess.

**Built-in way (7.4):**
- Menu: sent in a **special `tools` field** (not in the prompt).
- The LLM fills a **special `tool_calls` field**.
- The library gives us `FunctionCallContent`, which is **already clean**. No parsing.

It's like shouting your order across the room (the waiter guesses) vs **filling in an order form** with fixed boxes. The customer (LLM) chooses the dish either way.

#### 7.4.2 Try it by hand (`ollama-test.http`)
**Round 1: the menu goes in `tools`.**
```http
POST http://localhost:11434/api/chat
Content-Type: application/json

{
  "model": "llama3.2:3b",
  "stream": false,
  "messages": [
    { "role": "user", "content": "What is 4837 * 2913?" }
  ],
  "tools": [
    {
      "type": "function",
      "function": {
        "name": "calculate",
        "description": "Does arithmetic exactly. Always use it instead of calculating yourself.",
        "parameters": {
          "type": "object",
          "properties": {
            "expression": { "type": "string", "description": "e.g. '3 * 250'" }
          },
          "required": ["expression"]
        }
      }
    }
  ]
}
```
- There's no menu in the prompt and no "reply with JSON".
- The 3 parts of a tool (name, description, parameters) are now clean fields.

→ Reply:
```json
"message": {
  "role": "assistant",
  "content": "",
  "tool_calls": [ { "function": { "name": "calculate", "arguments": { "expression": "4837 * 2913" } } } ]
}
```
`content` is **empty**: it isn't talking, it's **ordering**.

**Round 2: the result goes back with role `"tool"`.**
```http
POST http://localhost:11434/api/chat
Content-Type: application/json

{
  "model": "llama3.2:3b",
  "stream": false,
  "messages": [
    { "role": "user", "content": "What is 4837 * 2913?" },
    { "role": "assistant", "content": "", "tool_calls": [ { "function": { "name": "calculate", "arguments": { "expression": "4837 * 2913" } } } ] },
    { "role": "tool", "content": "4837 * 2913 = 14090181" }
  ]
}
```
→ Normal text answer: 14,090,181.

#### 7.4.3 The 4 roles
- `system`: the rules.
- `user`: the question.
- `assistant`: the LLM's reply, or its **order** (`tool_calls`).
- **`tool`**: **the tool's result, carried back to the LLM**. It means "this is the result of the tool you asked for".

```
user:       What is 4837 * 2913?
assistant:  (tool_calls: calculate "4837 * 2913")   ← the order
tool:       4837 * 2913 = 14090181                 ← the kitchen's result
```

#### 7.4.4 The code: `Services/Agents/ToolCallingAgent.cs`
The loop looks like ReAct, but uses the clean format. **The notebook became a chat.**
- Lines 82–84: `messages`, a list of chat messages (system + user). This replaces the text notebook.
- Lines 87–93: the tools go into `chatOptions.Tools`. That's the `tools` field.
- Line 102: ask the model (`GetResponseAsync`).
- Line 110: add its reply to `messages` (the `assistant` message).
- Lines 113–124: collect the `FunctionCallContent` items, which are the `tool_calls`. No JSON parsing by us.
- Lines 126–141: guard. If it stopped without any facts, we search once ourselves.
- Lines 144–148: no tool calls means the model is done.
- Line 167: C# runs the tool (`InvokeAsync`, as always).
- Lines 169–170: add a `ChatRole.Tool` message, the tool's result.

#### 7.4.5 (B) Human approval ("human in the loop")
**The danger:**
- Reading tools (search, calculate) are **safe**: they only look.
- `submit_request` **does something in the real world**. The LLM could misunderstand and submit leave nobody asked for, or with the wrong details.

**The rule:** **an agent can only PROPOSE an action. A person must APPROVE it.** It's like a junior employee: they can prepare the form, but the manager signs it.

**The guards:**
1. **Order or question?** `MayAct` (lines 47–63).
   - "Submit a leave request for Friday" is an order, so actions are allowed.
   - "How do I request leave**?**" is a question (it ends with `?`), so `submit_request` is **hidden from the menu** (line 90).
   - The LLM can't call a tool it can't see. **C# decides, not the LLM.**
2. **The tool only proposes.** `Submit` (`AgentTools.cs` lines 236–242) calls `_approvals.Propose(...)` and returns "WAITING FOR HUMAN APPROVAL".
   - `ApprovalStore.cs` keeps the waiting list.
   - There is **deliberately no tool that approves**. The LLM can never approve its own request.
3. **C# writes the final message, not the LLM** (lines 197–208). The model must never say "Done, your leave is submitted!"
4. **Approve once only.** `Decide` uses `TryRemove` (`ApprovalStore.cs` line 47). The first click removes it, so a second click gets 404. A double click can't approve twice.

**Try it:**
1. **10.5**: POST /agents/tools `{ "question": "Submit a leave request for next Friday" }`. The answer is "I prepared 1 request(s)..."; copy the **id**.
2. **10.6**: GET /agents/approvals. It's waiting there.
3. **10.7**: POST /agents/approvals/{id} `{ "approve": true }`. Approved. Send it again: **404**.
4. Bonus: `{ "question": "How do I request leave?" }`. It's a question, so nothing is proposed; it just searches and answers.

#### 7.4.6 My Q&A
- *Old JSON way vs built-in tool calling?* My answer: "before, we exposed tools for the LLM to decide; now we call tools directly / assign tasks that wait for approval." ❌
  - Correct: in **both** ways **the LLM decides**. The difference is the **format**: text menu + JSON text that we parse, vs a `tools` field + `tool_calls` field (`FunctionCallContent`, already clean).
  - Approval is a **separate idea**, only for action tools.
- *What is the `tool` role for?* My answer: "which can perform the task". Half right ✅
  - It's **the message that carries the tool's RESULT back to the LLM**: "this is the result of the tool you asked for" (`ChatRole.Tool`, lines 169–170).
- *Why only propose, and one guard?* My answer: because it could approve wrongly, or submit leave nobody asked for or with the wrong details. It should act only when the user gives an order, and wait for a human; it should never say "successfully submitted". ✅

---

## Part 3: Quick revision (read before sleep)

1. An LLM guesses the next word. It has no memory, is bad at maths, doesn't know my data, and can't act.
2. A prompt is a system message (rules) plus a user message (question).
3. Calling the LLM is an HTTP POST to `/api/chat`. Temperature is set low for correct answers.
4. An embedding is text turned into 384 numbers, where similar meaning gives similar numbers. Qdrant finds the closest chunks.
5. RAG means Retrieve chunks, Augment (paste them into the prompt), Generate (the LLM answers).
6. Tools: the LLM asks, C# does. A tool is a name + description + parameters. `ReadArguments` fixes the LLM's messy order into a clean dictionary. The LLM has no memory, so every call must carry everything it needs.
7. Agents (ReAct): a loop of THINK → ACT → OBSERVE until "finish". The system message stays the same; the notebook (user message) grows every round. Guards: max 5 rounds, can't finish without looking, stop on a repeat. The search tool = RAG wrapped as a tool; the Cross-Encoder ranks chunks via POST /rerank.

8. Planning (7.3): the LLM writes the to-do list once, then a C# foreach runs every item (the LLM is the boss only at the start). Re-plan failed items once. Calculate only if the question has a digit. Fewer LLM calls than ReAct, but less flexible.

9. Tool calling (7.4): the LLM still decides, but the menu goes in a `tools` field and the order comes back in `tool_calls` (no parsing). Role `tool` carries the result back. Actions (submit) are only PROPOSED; a human approves; C# writes the message; approve works once.

## Part 4: Open questions for later

- Lesson 5: look again at line 93 → `messages` → the user message, and see "Sources… Question…" with my own eyes.
- Lesson 6: run Round 3 by hand in `ollama-test.http` (it was blocked by the GPU memory error).
