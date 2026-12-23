# My AI Learning Notes

One hour a day. One idea at a time. Read this before each session.

---

## Learning to-do (the road ahead)

**Rule: learn AI concepts in C# first, then learn Python by re-reading those same concepts in Python.**

- [x] **Foundations (Lessons 1–7)** in C#: LLM → prompts → HTTP → embeddings → RAG → tools → agents (ReAct).
- [x] **Finish Stage 7 in C#**: planning (7.3) → tool calling + approval (7.4) → memory (7.5) → autonomous workflows (7.6) → agentic RAG (7.7) → multi-agent (7.8) → Microsoft Agent Framework (7.9) → a real agent: the file assistant (7.10). Done 2026-12-14.
- [x] **Join it into a product**: the router (one front door), Employee/Admin/Developer windows, chat history.
- [ ] **Lock it in (2–3 sessions)**: click through the app, revise Part 3, write a README on how to start everything.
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
- [x] **2. Observability (watching the system).** Log every request: which chunks were found, tokens used, cost, time taken, which tools the agent called. Tools: OpenTelemetry, Langfuse. (I already have a start: `AgentTrace`.) → **Done 2026-12-22 with OpenTelemetry (Part 7, Stage 9).**
- [ ] **3. Security.** → **Partly done:** JWT login for FlowPilot (Part 6), plus a 57-scenario security test suite including prompt injection (Part 7, Stage 10). Still open: login on the old pages, per-user document permissions, hiding private data.
  - Login (`[Authorize]`, there is none yet).
  - Per-user document permissions: HR must not see Finance documents. Each chunk gets a "who can see this" tag, and search filters by it.
  - Prompt-injection defence: a document that says "ignore your instructions" must not take control. Hide private data (phone numbers, emails).
- [ ] **4. Production basics.**
  - Retries when the LLM fails (Polly).
  - Rate limiting: every call costs money.
  - Durable storage: agent memory is in RAM + a JSON file, and the cache is in-memory. Move them to SQL / Redis so nothing is lost on restart or with 2 servers.
  - Background ingestion queue: big PDFs are processed in the background, not while the user waits.
- [ ] **5. Docker + Azure deployment.** Azure OpenAI and Azure AI Search are the cloud versions of Ollama and Qdrant.
- [x] **6. MCP (Model Context Protocol).** The standard way to give agents tools. Turn my document search into an MCP server that Claude or VS Code can use. → **Done 2026-12-22, server AND client (Part 7, Stage 8).**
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

### Lesson 7.5: Agent memory (short-term + long-term)

#### 7.5.1 The problem
The LLM has **no memory** (Lesson 1). "I'm Ravi, I work in Finance" … later "What team am I in?" → it can't know, unless **we send that information again**.
**Memory is not inside the LLM. It's C# keeping notes and pasting them into the prompt**, just like RAG pastes chunks.

#### 7.5.2 The idea: a doctor's whiteboard and patient file
- **Whiteboard = SHORT-TERM memory**: today's conversation.
  - Kept in **RAM**, so it's **LOST on restart**.
  - Only the **last 6 messages** are kept word for word (`"ShortTermMessages": 6`). Older ones are **squeezed into a 3-sentence summary**.
- **Patient file = LONG-TERM memory**: facts about the user ("User works in the Finance team").
  - Kept in a **JSON file** (`App_Data/agent-memory.json`), so it **survives a restart**.
  - Each fact is saved **with its embedding**, so it can be found by **meaning**.
  - At most 100 facts per user; when full, the oldest is forgotten.

#### 7.5.3 Try it by hand (`ollama-test.http`, "7.5 Call A / Call B")
- **Call A**: just "What team am I in?" → it doesn't know.
- **Call B**: the same question + "About the user: … works in the Finance team" pasted in → "Finance".
- Same LLM. The only difference: **we pasted the memory in**. Everything else is about **what** to paste and **how much**.

#### 7.5.4 The code: `Services/Agents/AgentMemory.cs`
`AgentMemoryStore` = the **filing cabinet** (stores). `MemoryAgent` = the **doctor** (uses it).

`ChatAsync` (line 278), step by step:
- **Step 0, secret guard** (line 281): "My password is …" is refused with a C# regex. It never reaches the LLM, the history or the file.
- **Step 1, RECALL** (`RecallAsync`, line 384): embed the message, compare it with every saved fact (cosine), keep the top 5. With 10 facts or fewer, show them all, because the small embedding model doesn't see "What team am I in?" and "User works in Finance" as similar enough.
- **Step 2, memory text** (`BuildMemoryText`, line 422): "About the user: … / Earlier: (summary) / Recent messages: …". This is exactly what I pasted by hand in Call B.
- **Step 3, UNDERSTAND** (line 308): the LLM sorts the message into `tell` / `recall` / `policy`, and rewrites "it" or "that" into real words.
- **Step 4, ACT** (line 341):
  - `tell` → `RememberAsync` pulls out short facts, embeds them and saves them.
  - `recall` → answer from memory only ("I don't know that yet" if missing).
  - `policy` → normal search + write.
- **Step 5** (line 364): add the question + answer to short-term memory. `SummarizeOldAsync` (line 536) squeezes messages older than the last 6 into the summary.

**The cabinet's 4 safety rules:**
1. No secrets saved (`LooksSecret`).
2. No duplicates: a fact more than 95% similar to an old one is skipped.
3. At most 100 facts per user.
4. Safe file write: write a `.tmp` file, then swap it in.

**Plus one rule against LLM lies:** `IsFrom` (line 505). At least half of a fact's words must really be in the user's message. This catches the LLM copying its own example ("User's name is Sam").

#### 7.5.4b Where exactly is RAM and where is the JSON file? (`AgentMemory.cs`)

**SHORT-TERM = RAM only**
- **Line 56**: `_conversations`, a dictionary where the key is the userId ("demo") and the value is that user's `Conversation`.
- **Lines 27–35**, the `Conversation` class: `Messages` (the last messages) + `Summary` (older ones, squeezed).
- **Why it's RAM:** it's just a normal C# variable, and variables live in RAM. Nothing ever writes it to disk.
  - Stop the app → Windows throws away its RAM → the dictionary is gone.
  - Start again → line 56 runs again → a new, **empty** dictionary.
- **Why it isn't lost between 2 messages:** `AgentServiceRegistration.cs` line 38 has `services.AddSingleton<AgentMemoryStore>()`.
  - **Singleton** = the app makes **one** object and keeps it alive until it stops. Every request uses that same object.
  - Compare `MemoryAgent` (line 61), which is `AddScoped`: a new one for **every request**, thrown away after. That's why memory can't live inside `MemoryAgent`.

**LONG-TERM = RAM + a copy in the JSON file**
- **Lines 58–59**: `_facts` (the facts, in RAM) and `_file` (the file path).
- **Line 63**: builds the path from `"MemoryFile": "App_Data/agent-memory.json"` (appsettings.json).
- **LOAD at startup, lines 67–76** (the constructor, runs once when the app starts):
  - `File.ReadAllText(_file)` reads the file from disk.
  - `JsonSerializer.Deserialize` turns the text into C# objects.
  - `_facts = saved`. **This is how facts come back after a restart.**
- **SAVE on every new fact**: line 138 (`SaveAsync`) calls `WriteFileAsync()`, **lines 167–180**:
  - Line 173: create the `App_Data` folder if it's missing.
  - Line 178: `JsonSerializer.Serialize(_facts)` turns C# objects into text, written to `agent-memory.json.tmp`.
  - Line 179: `File.Move(..., true)` swaps the `.tmp` file in for the real file.
  - **Why the .tmp file?** If the app crashes in the middle of writing, only the .tmp file is half-written. The real file stays whole.

**The important detail**
- Short-term: **RAM only**. Never written to disk, so **lost on restart**.
- Long-term: **RAM (fast to read) + a copy on disk**, written after every save and read back at startup, so it **survives**.
- Like notes on my desk: short-term notes stay only on the desk, and the cleaner throws them away at night. Long-term notes are on the desk too, but each one is **photocopied into a drawer**, and every morning the copies come back out.

**See it myself**
1. Open `App_Data/agent-memory.json`. Ravi's facts are there; the long list of numbers is each fact's embedding.
2. Breakpoint on **line 69**, then restart the app. It stops there, reading the file.
3. Search the file for `Messages` or `Summary`. **Not found**: short-term memory is never written there.

#### 7.5.5 Problem I hit: "timeout of 20 seconds"
- My GPU (GTX 1650, 4 GB) keeps **only one model loaded**. A memory chat needs 2 models (all-minilm for embeddings, llama3.2:3b for chat), so they **swap**, about 11 s each time. One `/agents/chat` takes **about 55 s**.
- The VS Code .http editor gives up after 20 s, but **the app keeps working**. Sending 10.8 again and again queued up several 1-minute jobs in Ollama, so even the simple 7.5 calls timed out.
- **Fix:** run agent calls from **Swagger** (`https://localhost:7145/swagger`). It waits as long as needed. Send once and wait.
- Real-world lesson: **memory costs time** (an extra embedding call + extra LLM calls). Companies pay for big GPUs or cloud models.

#### 7.5.6 My Q&A
- *Short-term vs long-term: where is each kept, and what happens on restart?* My answer: short-term is the last 6 messages in RAM and persists after a restart; long-term is a JSON file that survives restarts. Half right ✅❌
  - Correct: RAM is **wiped on restart**, so short-term memory is **LOST**. (RAM = a whiteboard; a JSON file on disk = a notebook in the drawer.)
  - Short-term holds the **conversation** (any messages). **Facts about the user** ("I'm Ravi") go to **long-term**.
  - Old messages aren't just deleted; they're **squeezed into the summary**.
  - Long-term is limited too: 100 facts per user, and duplicates are skipped.
- *Why save facts with an embedding?* My answer: about vector ids and chunks losing relations when a long paragraph is split. ❌ (I mixed this up with **chunking**, Lesson 5.)
  - Correct: so a fact can be **found by MEANING, not exact words**. "What team am I in?" and "User works in the Finance team" share no important words, but their meanings are close.
  - With many facts, only the **top 5 related** ones go into the prompt, which keeps it small.
  - It also powers the **duplicate check** (more than 95% similar = same fact).
- *Why summarize old messages instead of sending the whole conversation?* My answer: to keep the last 6 messages, and new ones replace old ones. Half right ✅
  - Old messages aren't thrown away; their **meaning is kept** in a 3-sentence summary.
  - **The real WHY**: a long prompt is (1) **slower**, since every word costs time; (2) **costly** with paid models, since tokens = money; (3) **limited**, because llama3.2 here reads at most 4096 tokens (`CONTEXT 4096` in `ollama ps`); (4) **confusing** for small models, which lose track in long text.

---

### Lesson 7.6: Autonomous workflows (the agent works alone, in the background)

#### 7.6.1 The problem
- Big jobs take long ("Prepare me for an international business trip" took about 10 min on my GPU). Waiting blocks me, and the .http editor gives up at 20 s.
- A **question** has one answer. A **goal** needs the agent to work out **by itself** what to find, and when it's finished.

#### 7.6.2 The idea: a personal assistant + a dry cleaner's ticket
- "Prepare me for my trip." I go back to work. The assistant **writes a checklist → does each item → reviews ("missed anything? the visa!") → decides alone when it's done**.
- I get a **ticket number** straight away and can **peek** or **cancel** later.
- **Two SEPARATE ideas:**
  - **Background** = WHERE / WHEN it runs: in the back room, not while I wait (`BackgroundService`).
  - **Autonomous** = WHO decides: the **LLM** picks its own tasks and when to stop.
  - A background job can be non-autonomous (a fixed nightly report), and an autonomous agent can run while I wait.
- **But** C# sets hard limits the LLM can't change.

#### 7.6.3 Try it by hand (`ollama-test.http`, "7.6 Call A / Call B")
- **Call A**: only a goal → the LLM writes its own checklist (JSON).
- **Call B**: the **review**. Show it finished tasks and ask "anything missing?". It suggests one, or returns `"tasks": []` = "I'm done". (The findings in Call B are made-up examples.)

#### 7.6.4 The code: `Services/Agents/AutonomousWorkflow.cs`, a dry cleaner's shop
- **`WorkflowStore`** = the **counter**: takes the order, gives a ticket.
- **`WorkflowRunner`** = the **back-room worker**: does the orders one by one.
- **`AutonomousAgent`** = **the work** on one order.

**The counter:**
- `POST /agents/autonomous` (`AgentsController.cs` line 105) → `store.Start(goal)` → **202 Accepted** + an `id`, in milliseconds. (202 = "accepted, still working"; 200 = "here's the answer".)
- `Start` (line 301): status `"Queued"`, put in the waiting line (`_queue`, line 293). At most **5** waiting, otherwise **429**, which protects my small GPU.
- `GET /agents/autonomous/{id}` = status + live progress. `DELETE` = cancel (line 337).

**The back-room worker** (`WorkflowRunner`, line 357):
- A **`BackgroundService`**: starts with the app, runs until it stops (`AddHostedService`, `AgentServiceRegistration.cs` line 41).
- Line 379: `await foreach (... ReadAllAsync ...)` = "wait for the next order, forever". It sleeps when the line is empty. **One order at a time**, because the GPU can only serve one.
- Lines 382–383: stops on app shutdown, user cancel, or the **10-minute** limit.
- Line 390: `CreateAsyncScope()`. There's no HTTP request back here, so it makes its own scope = a fresh budget + diary per order.
- Status: Queued → Running → Completed / Cancelled / TimedOut / Failed. Line 410: one crashed order is marked Failed and the worker **keeps going**.

**The work** (`RunAsync`, line 93):
1. **Checklist** (line 98): the LLM splits the goal into 2–4 questions → a `Queue`.
2. **Loop** (line 115): take a task → search → write a finding → save it in `done`. Line 117 checks "was I cancelled?".
3. **Review** (line 143), only when the list is empty: "anything missing?" → **line 158 `todo.Enqueue(missing)` = the LLM GIVES ITSELF NEW WORK**. Or lines 151–153: "Goal covered, stopping".
4. **Report** (line 169): **C# glues the findings together**, so nothing is lost or invented.

**The LLM decides when it's DONE. C# decides when it MUST STOP:**
- Max 5 tasks (`MaxSteps`, line 115).
- Max 14 LLM calls (`MaxLlmCalls`). When reached, `AgentBudgetExceededException` (line 162) **keeps the findings so far**.
- Max 10 minutes (line 383).
- User cancel (DELETE).
- No circles: `FirstNewTask` + `Similar` (lines 173, 244) ignore a suggestion more than half the same as a finished task.

#### 7.6.5 My real run, and how to read the response
**Only 3 things matter:**
1. **`status`**: Queued → Running → Completed.
2. **`result.answer`**: the report. (`result` is `null` while running.)
3. **`steps`**: the diary, only if curious. Each step has `number`, `kind`, `detail`, `result` and `atMs` (when, in ms from the start; ÷1000 = seconds).

The other parts:
- `sources` = which PDF pieces were used (like the references in a school report).
- `llmCalls` = how many times it asked the LLM.
- `elapsedMs` = total time.
- `extra.notStarted` = tasks left undone (empty = all done).
- **`progress` is a copy of `steps`**: it's useful only WHILE running (when `result` is still null). Skip it when finished.

**My run as a story:**
1. **checklist**: 4 questions (documents, business class, meals, emergencies).
2. Then 4 × (**tool** search → **answer** → **task done**), with **grade** = the relevance checker (7.3).
3. **review**: "Goal covered, stopping". This time it added no new task.

**What I noticed:**
- **Honest**: travel documents → "could not find"; meals → the rule, but "no exact amount given". No guessing.
- `llmCalls: 8` (budget 14), 4 tasks (limit 5), `elapsedMs: 622137` ≈ 10.4 min, right at the edge. The time is only checked at certain points (line 117 + inside LLM calls), so the last bit slipped just past. A fast machine would take under 1 minute.
- **Retrieval weakness**: 2 different questions got the same top chunk ("Page 1, Purpose and scope"), and the emergency search found a **Leave**-policy chunk. Answers were still right thanks to multiple chunks + the grader. Tuning this is what evaluation (Layer 2) is for.
- **Improvement idea:** on **TimedOut**, `result` stays null. A timeout throws `OperationCanceledException`, which skips the "keep findings" catch (line 162) and lands at line 399. A real system would build a partial report.
- **Real world:** "Deep research" features in AI products work this way: goal → job id → plan, search, self-review in the background → report.

#### 7.6.6 My Q&A
- *Warm-up: after a restart, which memory is lost?* (I skipped it.) **Short-term** is lost, because it's only in RAM. **Long-term** survives, because it's also in the JSON file.
- *Why 202 + an id instead of waiting?* My answer: the job can take several minutes, so instead of blocking the application we give a task id, it keeps working in the background, and we use GET with the id to see what it did. ✅
  - Add: 202 = "accepted, still working" (200 = "here's the answer"). That's why the 20 s editor timeout didn't hit this time.
- *What makes it autonomous? Which line gives itself new work?* My answer: the background interface makes it run in the background, but the LLM plans the to-do work and assigns tasks itself. Half right ✅
  - **Background ≠ autonomous**: background = where/when it runs; autonomous = WHO decides (the LLM).
  - Autonomous shows in 3 places: line 98 (own checklist), **line 158 `todo.Enqueue(missing)`** (gives itself new work), lines 151–153 (decides it's done).
- *Why does C# also have limits? Name 2.* My answer: it may keep doing several irrelevant tasks for hours, which costs us. ✅
  - Also: small LLMs repeat questions or never say "done", and a long run blocks the GPU for everyone.
  - The limits: max 5 tasks, max 14 LLM calls, max 10 minutes, user cancel, no repeats (`Similar`).

---

### Lesson 7.7: Agentic RAG (RAG that checks its own work)

#### 7.7.1 The problem
- Normal RAG (Lesson 5): **search once → paste the chunks → answer.** It never asks "are these chunks really about my question?"
- **Word mismatch:** I ask "Is **2FA** required?"; the policy says "**Multi-factor authentication** is mandatory". Same meaning, different words, so the search can miss it.

#### 7.7.2 The idea: a careful student in a library
1. **Route**: is this even a library question? ("Capital of France?" — I know that, no search.)
2. **Search + grade**: does this page really answer it? **Show me the exact sentence.**
3. **Rewrite**: if not, ask again with the **book's words** ("2FA" → "multi-factor authentication").
4. **Give up honestly** after 3 tries: "it's not in the library".
5. **Check the answer**: did I only write what the book says?

**Agentic** = the LLM **makes decisions in between** (route, grade, rewrite, check), not just "search → answer".

#### 7.7.3 Try it by hand (`ollama-test.http`, "7.7 Call A / B / C")
- **Call A, ROUTE**: "capital of France" → `general`; "leave days" → `company`.
- **Call B, GRADE**: "Is 2FA required?" against the real MFA sentence. It must copy the proof (`evidence`) first, then decide `relevant`.
- **Call C, REWRITE**: "Is 2FA required?" → something like "multi-factor authentication requirement".

#### 7.7.4 The code: `Services/Agents/AgenticRagAgent.cs` (`RunAsync`, line 53)
**Part 1, ROUTE** (lines 59–78):
- `general` → answer with no search, and C# adds "(General knowledge, not from the company documents.)" (line 75).
- If unsure, choose `company`: it's safer to search than to invent a company rule.

**Part 2, SEARCH → GRADE → REWRITE loop** (lines 85–138):
- Line 89: search. Line 95: grade. Line 98: relevant → Part 3.
- Line 112: out of tries (`MaxRewrites: 2`) → give up.
- Line 120: rewrite. It's told what was **already tried**.
- Line 131: same query as before → stop.
- Line 140: "Nothing relevant found, so not answering".
- At most **1 search + 2 rewrites = 3 searches**.

**Part 3, ANSWER → CHECK** (lines 101–108, `CheckAsync` line 145):
- Line 150: almost word for word from the chunks → approved, no LLM needed.
- Line 156: otherwise the LLM checks "is every claim in the passages?".
- Line 167: **"An unreadable verdict is not an approval"**. A garbled reply = blocked.
- Not supported → blocked → "not found" (line 176). Better to say nothing than something wrong.

**The grader: `Services/Agents/PassageGrader.cs`**
- Lines 24–26: `Evidence` comes **before** `Relevant` in the JSON. The LLM writes in order, so it must **look for the proof first, then judge** ("show your working").
- Line 45: relevant **only if** the LLM says yes **AND** C# confirms the quote exists.
- `IsQuoteFrom` (line 66): at least **80%** of the quote's words must be in the chunks. A quote of fewer than 3 words ("yes", "none") doesn't count.
- The usual pattern: **the LLM decides, C# verifies.**

#### 7.7.5 My real runs
**Run 1: "Is 2FA required?"** → "Multi-factor authentication is mandatory for email, the VPN and all cloud applications." ✅
- The search was weak: the top chunk was **Travel** (flights), because "2FA" isn't in any document. Chunk [3] (Security policy) had the answer.
- ⚠️ **The grader said "relevant" with the WRONG proof**: "Expense claims must be submitted… within 30 days". The sentence is real, so the C# quote check passed. **C# checks that the proof is REAL, not that it's RIGHT.** It worked out by luck: the chunks did contain the answer.
- Because the grade passed, **there was no rewrite** (`tried` = 1 query). Rewriting happens only when the grade fails.
- `check answer`: "taken almost word for word" → approved without the LLM.
- Two identical `answer` steps + `llmCalls: 4` = `WriteAsync` ran twice. The code calls it once (line 101), so this was most likely the **debugger** (moving the yellow arrow back / Set Next Statement). The ~15 min was breakpoint pauses.

**Run 2: "What is the company dress code?"** → "I could not find this information." ✅ (There's no dress code in the documents.)
- Try 1: security chunk → grade "not relevant" ✅ → rewrite "standard **attire** requirement" (different words).
- Try 2: leave chunk → "not relevant" ✅ → rewrite "standard **dress code** for employees". ⚠️ Almost the first question again. `AlreadyTried` (line 179) only catches **exact** repeats. (`Similar` in 7.6 would catch it.)
- Try 3: classification chunk → ❌ grader said "relevant" with a **working hours** sentence (the same mistake as Run 1).
- The **writer** found nothing about dress code and said "could not find". **The writer was the safety net.**
- Planned road: 3× not relevant → `give up` (line 140). Actual road: wrong "relevant" → the writer refused. **The same honest answer by a different road. That's why there are several safety layers.**
- `llmCalls: 7` = route + (grade + rewrite) × 2 + grade + answer. `sources: []` because no chunk was used.

**Big lesson:** in both runs, the **grader was the weak link** (a small 3B model judges badly). Real systems use a **bigger model for grading**, or the **Cross-Encoder score** instead of the LLM's yes/no, plus a **fuzzy** repeat check.

#### 7.7.6 My Q&A
- *Normal RAG vs agentic RAG? The extra decisions?* My answer: agentic RAG reframes the question and tries again, while normal RAG searches and retrieves once; route, grade, rewrite. ✅ Mostly.
  - Missing 2 decisions: **check answer** (block unsupported claims) and **give up honestly** after 3 failed tries.
- *Why must the grader copy a proof sentence? What does C# do with it?* My answer: it checks that at least 80% of the matching words are there. Half right ✅ (that's the HOW).
  - **WHY:** (1) the LLM must **look before it judges** (`Evidence` comes before `Relevant`); (2) C# can **catch a made-up proof**.
  - What it **can't** catch: a **real** sentence that doesn't answer the question (both my runs).
- *Why rewrite instead of giving up after one search?* My answer: agentic RAG can retry 3 times to rewrite the question and generate a relevant response. Half right ✅ (that's the WHAT).
  - **WHY:** people and documents use **different words**: "2FA" vs "multi-factor authentication". The rewrite uses the document's words ("spell out abbreviations").
  - It doesn't always produce an answer: after 3 failed tries it **gives up honestly** (the dress code run).

#### 7.7.7 Improvement idea: make the grader judge better (do later)
**Do I need an expensive model? No.** A bigger model helps, but cheaper fixes often work better.

**Why it failed:** we gave a small 3B model a **hard job**: read 3–5 long chunks at once, find one sentence, judge it. It got lost and grabbed a real but unrelated sentence. So: **make the job smaller, use a better-suited tool, check more strictly.**

From cheapest to most expensive:
- [x] **1. Cross-Encoder as the judge** (best value, I already have it: the FastAPI service on port 8000).
  - A model **trained for exactly one job**: "how well does this passage answer this question?". It gives a **score**, not a yes/no.
  - LLM = a general talker; Cross-Encoder = a **specialist** (a thermometer vs asking a friend "do I feel hot?").
  - Fast (milliseconds), consistent (same input = same score). Score above a threshold = relevant; below = rewrite.
- [x] **2. Check the proof is ABOUT the question, not just REAL.**
  - Today C# only checks the quote **exists** (`IsQuoteFrom`).
  - Add: is the quote **close in meaning** to the question? Embedding + cosine (Lesson 4), or the Cross-Encoder score.
  - "Is 2FA required?" vs "Expense claims… within 30 days" → very low score → rejected. **This would have caught both mistakes in my runs.**
- [ ] **3. Grade one chunk at a time.** 5 small questions instead of 1 big one. Small models do better on small jobs. Costs more LLM calls (slow on my GPU), so try 1–2 first.
- [ ] **4. Better prompt with examples (few-shot).** Show a good and a bad example (2FA question + an expense chunk → `relevant: false`). Small models copy examples very well.
- [ ] **5. A bigger model only for grading.**
  - Local: my 4 GB GPU can't fit 7B well, so it would be slow.
  - Cloud: the project has `ClaudeChatService`, and `"JudgeProvider"` already switches the **evaluation** judge to Claude (not the agent's grader yet; the same idea could apply).
  - Most accurate, but **costs money per call** and the data leaves my machine.
  - Real companies **mix**: a cheap model for everyday work, a strong model only where mistakes are costly.
- [ ] **6. Measure, don't guess (Layer 2).** A small test set: ~20 × (question, chunk, relevant yes/no), including my 2 failed cases. Count correct answers **before and after** a change.

**Plan:** do **1 + 2 together** (tools I already have, no new model, free, faster than today's LLM grader). A bigger model only if the tests (6) show it's still not good enough.

**✅ Fixes 1 + 2 were built on 2026-12-13, plus a quote fallback. The full before/after story is in 7.7.8 below.**

#### 7.7.8 The fix story: what went wrong, what I changed, what happens now

**The agent's road (remember this picture):**
```
question → ROUTE → SEARCH → GRADE ("is this chunk relevant? copy the proof sentence")
                      ↑         ↓ no
                      └─ REWRITE (max 2 times) ──→ GIVE UP ("not found")
                                ↓ yes
                             WRITE the answer → CHECK the answer → user
```
Two places on this road were broken: **GRADE** (problem 1) and **after CHECK** (problem 2).

---

**PROBLEM 1: the grader accepted a WRONG proof**

*What it was like before:* the grader had only **2 checks**:
1. the LLM says `relevant: true` and copies a proof sentence;
2. C# checks the sentence **really exists** in the chunks (`IsQuoteFrom`, 80% of the words).

*Where it went wrong (my real runs):*
- Question: "Is 2FA required?"
  - Proof the LLM copied: *"Expense claims must be submitted through the expense system within 30 days…"*
  - Check 1 ✔ (the LLM said yes). Check 2 ✔ (the sentence really is in a travel chunk).
  - → **Accepted!** A sentence about expenses "proved" a question about passwords.
- Question: "What is the company dress code?"
  - Proof: *"Employees are expected to follow the working hours…"* → **accepted** the same way.
- **Why:** check 2 only proves the sentence is **REAL**. It can't tell if it's the **RIGHT** sentence. The small 3B model picked a real but unrelated sentence.
- The final answers were OK only **by luck** (the writer happened to save them).

*The fix: a 3rd check, the Cross-Encoder* (my FastAPI service on port 8000, a small model trained only to score "does this text answer this question?", 0 to 1).
- I measured first:
  - wrong proofs from my runs → **0.00**;
  - right proofs (business class, hotel limit, mileage) → **0.76 to 1.00**;
  - so the pass mark was set to **0.3**.
  - ⚠️ **Later (7.9) this proved too strict:** "What is the mileage rate if I drive my **own car for work**?" vs "**personal car** … INR 12 per kilometre" (a RIGHT proof in different words) scored only **0.25** and was rejected. Wrong proofs score about **0.00002**, so the pass mark is now **0.05** (`"GraderMinScore": 0.05`). **Lesson: I measured too few right examples. Test with the user's everyday words too, not only the document's words.**
- Surprise: "Is **2FA** required?" vs the real MFA sentence → **0.00** (the model doesn't know the abbreviation), but "**multi-factor authentication**" → **1.00**.
  - So check 3 scores the proof against the **question AND the search query**, and keeps the **better** score. After a rewrite, the query has the document's words.
- If the Cross-Encoder service is not running → use checks 1 + 2 only (the step says "Cross-Encoder unavailable"). The app never breaks because of it.

*What happens now:*
- 2FA: *"Taxis, ride-hailing services… are reimbursed"* → **"not relevant: the proof is not about the question (score 0.00)"** → rewrite → the MFA sentence → **"relevant (proof score 1.00)"** ✅
- Dress code: the "working hours" proof → **rejected (0.00)** → `give up` ✅ (the planned road, not luck).

*Where in the code:* `PassageGrader.cs` → `IsRelevantAsync` (check 3), `ProofScoreAsync` (question vs query, keep the best), `ScoreAsync` (calls the Cross-Encoder).

*Trade-off:* stricter means a right sentence with a low score can be rejected (the helpline sentence scored 0.001 for "emergencies abroad"). Then it rewrites or says "not found". **It's safer to miss than to accept a wrong proof.**

---

**PROBLEM 2: the right sentence was found, but the user got "not found"**

*What it was like before:* after the grader said "relevant", the **writer** wrote an answer in its own words, and the **checker** verified it. If the checker blocked it → "I could not find this information." Nothing else.

*Where it went wrong (my real run, AFTER fix 1):*
- The grader found the perfect proof: *"Multi-factor authentication is mandatory for email, the VPN and all cloud applications."* (score **1.00**)
- The writer wrote: *"According to fact [4], **section 9, 'Policy review'** states that… This **implies**… but it **does not explicitly state**…"*
  - It made up a section name, cited the wrong number ([4] instead of [3]), and added its own guessing.
- The checker: **"NOT supported, blocked"** (correct: those claims aren't in the chunks).
- The user got **"I could not find this information"**, which is **wrong**: the answer was there, already found and verified.
- **Lesson: fix one weak link, and the next one becomes visible** (grader fixed → now the writer is the weak link).

*The fix: a quote fallback* (an "extractive fallback"): **if writing in your own words fails, quote the source.**
- The grader now **remembers** the proof it accepted: `PassageGrader.LastProof`.
  - Saved **only when all 3 checks passed** (real AND right).
  - Not saved when the Cross-Encoder is down, because a proof checked only by the LLM isn't safe (remember the expense sentence!).
- New step 4 in `AgenticRagAgent.cs`: if the answer ended as "not found" **but** a verified proof exists → answer with **that exact sentence + its citation**.
- `QuoteAnswer` looks through the passages (`[3] (File.pdf)` headers) to find **which one** the sentence came from, and adds `[3]`.
- Why it's safe: the sentence is word for word from the document, and it was checked twice (it's real + Cross-Encoder ≥ 0.3). It can't invent anything.

*What happens now:*
- 2FA: … → grade **1.00** → writer invents "section 9" → check **blocks** it → **`quote fallback`** → *"Multi-factor authentication is mandatory for email, the VPN and all cloud applications. [3]"*, and [3] = `Information_Security_Acceptable_Use_Policy.pdf` ✅ the right file.
- Dress code: no verified proof → **nothing to quote** → still `give up` ✅. The fallback can't make up an answer.

---

**BEFORE vs AFTER in one look**
- **2FA:**
  - Before: a wrong proof (expenses) accepted → right answer only by luck.
  - After fix 1: right proof found, but the writer blocked → "not found" ❌.
  - After fix 2: **the correct quote + [3]** ✅.
- **Dress code:**
  - Before: a wrong proof (working hours) accepted → saved by luck at the writer.
  - After: wrong proof **rejected (0.00)** → `give up` on purpose ✅.
- **The grader's checks:** before = 2 (the LLM says yes + the quote is real); after = **3** (+ the Cross-Encoder says it's about the question).
- **When the written answer is blocked:** before = "not found"; after = **the verified quote** (if there is one).

**Files changed:**
- `Services/Agents/PassageGrader.cs`: check 3 + `LastProof`.
- `Services/Agents/AgenticRagAgent.cs`: step 4 quote fallback + `QuoteAnswer`.
- `Models/Options/AgentOptions.cs` + `appsettings.json`: `GraderMinScore`.
- `tests/.../AgentTests.cs`: 5 new tests (rejects a wrong proof, accepts a right proof, Cross-Encoder down, the quote fallback, citation finding) + 1 changed (no verified proof → still blocked).

**Bigger lessons to remember**
1. **Measure before choosing a number.** I sent real cases to the Cross-Encoder before picking 0.3.
2. **Use a specialist for judging.** A small model trained for one job (Cross-Encoder) beats a general LLM saying yes/no.
3. **C# checks "real"; a scorer checks "right".** Both are needed.
4. **Fix one weak link → the next one shows.** Improve one layer at a time, and re-run real questions each time.
5. **When unsure, quote; don't paraphrase.** A quote can't invent.
6. **Safety must never make up answers.** The fallback only quotes what passed every check, so the dress code still says "not found".

### Lesson 7.8: Multi-agent systems (a team instead of one agent)

#### 7.8.1 The problem
One question can hold **two topics**: *"What is the minimum password length, and how early must I request an international trip?"*
- `/agents/rag` searches **once** with the whole question. The router said "general", so it answered from general knowledge (wrong for our company).
- One search for two topics finds chunks for **one** topic at best.

#### 7.8.2 The idea: a hospital
- **Reception (supervisor)** reads your problem and sends each part to the right department. It doesn't treat you.
- **Departments (specialists)** each handle one part.
- **The doctor writing the discharge letter (writer)** merges the reports into one letter.
- **The senior doctor (critic)** checks the letter against the reports before it goes out.
- It's the **same LLM** in every role. Only the instructions and the input change.

#### 7.8.3 Try it by hand (`ollama-test.http`, "7.8 Call A / B / C")
- **Call A (supervisor):** the LLM splits the question into `[{agent, question}]` JSON.
- **Call B (critic):** I gave it a draft with an invented "must be changed every 90 days". ❌ **It approved it**, even at temperature 0. (Temperature 0 = the same answer every time, not a smarter answer.)
- **Call C (claim-by-claim critic):** "Split the draft into short claims. For EACH claim, say whether the reports state it." ✅ It caught "90 days" twice and approved the clean draft. It cost more: about 70 tokens (~3.3 s) vs 12 (~0.4 s). **Make the judge do small, concrete checks instead of one big yes/no.**

#### 7.8.4 The code: `Services/Agents/MultiAgentTeam.cs`
1. **Supervisor** (`SuperviseAsync`, line 165): the specialist list (lines 15–20) goes into the prompt (lines 167–182). Then **C# checks the plan** (lines 185–212): at most 3 tasks, no empty questions, only known specialist names (`ContainsKey`). If nothing valid is left, everything goes to `hr`.
2. **Specialists** (lines 79–96): for each task, search (line 81) → write an answer from the found passages (line 89) → keep the report unless it's "not found".
3. **Three doors** after the specialists:
   - 0 reports → "not found" (lines 98–101);
   - 1 report → return it directly, **no writer and no critic** (lines 104–107);
   - 2+ reports → merge and check.
4. **Writer** (lines 110–118): C# glues "From the hr specialist: …" blocks together, and the same `AgentWriter` merges them into one draft.
5. **Critic** (lines 121–131): it gets the question + reports + draft. `"problem"` comes **before** `"approved"` (evidence before verdict, as in 7.7). Line 131: approved only if the draft isn't "not found" **AND** the JSON is valid **AND** approved = true.
6. **Fallback** (lines 146–158): if rejected, C# joins the **original reports** (no LLM).
7. `_run.Finish` (line 161) → `AgentGuard.CleanAnswer` (`AgentRun.cs:156`) strips "According to fact [n]," from each line. That's why the final answer has no [1]/[4].

#### 7.8.5 My good catch: "the specialist role is never used in a prompt" ⭐
I read the code and noticed it myself. **True:**
- The role description is used **only** in the supervisor's prompt (line 169), to help it choose.
- The role name is used only as a **label**: the team list (line 73), step names (lines 85, 90), "From the hr specialist:" (line 114).
- Every specialist runs the **same** generic `AgentWriter` prompt (line 89) and searches **all** documents. **The only difference is the question each gets.**
- So the benefit here comes **entirely from splitting** the question, not from specialist knowledge.

**Real specialists** would each have: (1) **their own system prompt** ("You are the IT security specialist…"), (2) **their own documents** (IT searches only the IT policy), (3) **their own tools** (and can't touch other teams' tools, which is safer).
**⚠️ But routing must be fixed first:** the supervisor sent passwords to `hr` in **3 out of 3 runs**. Today that's harmless (everyone searches everything). With real specialists, HR would search only HR documents and find **nothing**. Fix: C# double-checks with keywords ("password", "MFA" → `it`). **Strengthen one part, and the weak part next to it starts to matter.** (Possible exercise for later.)

#### 7.8.6 My real run (`POST /agents/team`, 10.20) and how to read it
| Steps | What happened |
|---|---|
| 1 | supervisor: passwords → `hr` ⚠️ (should be `it`), trip → `travel` |
| 2–5 | hr: search found the Security policy, grade 0.98, report "14 characters" |
| 6–8 | travel: search found the Travel policy (strong score, so no grade), report "department head approval + 14 days" |
| 9 | writer merge: ⚠️ **lost "approval from the department head"** |
| 10 | critic: rejected, "does not acknowledge the approval requirement" ✅ correct this time |
| 11 | supervisor: "Using the specialists' reports as they are" → the final answer is complete ✅ |

- `llmCalls: 6` = supervisor + grade + hr write + travel write + merge + critic. `/agents/rag` uses ~3–4. **Multi-agent costs more, so use it only for multi-part questions.**
- `elapsedMs: 602287` (10 min) = mostly **my breakpoint pauses**. Look at the `atMs` gaps (87 s, 123 s, 301 s). One LLM call takes ~3–20 s.
- **The critic is unreliable both ways:** it approved invented "90 days" (Call B) but caught a lost fact here. That's why the **C# fallback** exists, and why the claim-by-claim prompt (Call C) is the better critic.

#### 7.8.7 My Q&A
**Part 1 (specialists):**
- *What does the supervisor do?* My answer: it splits the task to the task-specific specialists. ✅ Missing: it **doesn't search or write** itself; it only decides who does what.
- *Q2:* left blank. Answer given: C# validates the supervisor's plan (max 3, known names, fallback to `hr`) because the LLM's JSON can't be trusted.
- *How are the specialists different?* My answer: same LLM, but a different system prompt per task. ❌ Half right: same LLM ✅, but the **system prompt is the same**. Only the **question** differs. (That led to my good catch in 7.8.5.)

**Part 2 (writer, critic, fallback)**, answered for me this time:
1. *Why does 1 report skip the writer and critic?* There's nothing to merge. Rewriting one report would cost **2 extra LLM calls** (~10–20 s) and give a chance to **lose or invent** something, for no gain.
2. *What did the merge lose, and how was it still correct?* It lost **"approval from the department head"**. The critic rejected the draft, and C# fell back to the original reports, which still had it.
3. *Why are plain reports safe but the rejected draft not?* Each report was written **directly from the passages** and passed the checks (grade, number guard). The draft is a **rewrite of a rewrite**, so each extra LLM pass can drop or add facts, and the critic already said it was wrong. The plain reports look less polished but are **complete and true**. **Correct beats pretty.**
4. *Critic sends broken JSON: approved or rejected?* **Rejected.** `review` is null, so `review != null` fails on **line 131** and the step says "rejected: no usable verdict". Right choice: **when unsure, say no**. Rejecting only costs polish (we still have the safe reports), while approving blindly could ship an invented fact.

**Bigger lessons**
1. **Splitting is the main win** of multi-agent. One search per topic finds better chunks.
2. **Each LLM rewrite can lose or add facts.** Fewer rewrites = fewer chances to go wrong.
3. **An LLM judge needs a C# safety net** (fallback), and works better with small concrete checks (claim by claim).
4. **Costs more calls**, so only use a team for questions that really have several parts.

### Lesson 7.9: Microsoft Agent Framework (the ready-made kit)

#### 7.9.1 The whole lesson in one statement ⭐
**Microsoft Agent Framework is Microsoft's ready-made kit for everything we built by hand in 7.1–7.8: the agent loop, tools, memory (session) and teams (workflows). It does the work in a few lines, but it does NOT check whether answers are true. That stays our job.**
- Cooking from scratch (7.1–7.8) vs a ready meal kit (7.9): same food, less work. I learned to cook first so I know what's inside the box when it goes wrong.

#### 7.9.2 The 3 things it gives (and my runs)
1. **An agent that decides by itself**: `new ChatClientAgent(llm, rules, "PolicyAgent", tools)` + `agent.RunAsync(question)`. I asked for the mileage rate, it searched by itself, and it answered INR 12. One line = the whole 7.4 loop.
2. **Memory = a session**: "How much is that for 150 km?" with the same `sessionId` → it remembered INR 12, called `calculate(12*150)` → 1800. A different `sessionId` = no memory → "not found".
   - The memory is NOT in the LLM. It's the old chat that gets **sent again** (my by-hand Calls A/B/C in `ollama-test.http` showed this: 68 vs 110 tokens sent).
   - `sessionId` is our app's label for "which saved chat". Ollama never sees it.
3. **A team in a line = a workflow**: `AgentWorkflowBuilder.BuildSequential(...)`: the Writer writes → the Editor cleans up. (The Editor dropped the [1] citation even though it was told to keep it. Small LLMs don't follow every rule.)

#### 7.9.3 What MAF covers from my lessons
- ✅ Ready-made: simple agent (7.1), the ReAct-style tool loop (7.2), tool calling + approval (7.4), short-term memory (7.5), teams (7.8: sequential, concurrent, handoff, group chat).
- 🟡 Partly: planning (7.3), long-term memory (7.5), background jobs (7.6, has checkpoints), agentic RAG (7.7, build it as a workflow).
- ❌ Still ours: checking answers (number guard, grader, quote check), deciding what's safe to remember, choosing good limits.

#### 7.9.4 Two bugs found today (fixed by Claude)
- **$93 bug:** a blocked invented number (0.62) was saved inside our own error message in the session, and the next turn trusted the whole saved chat → "$93". **Fix:** the session now keeps a separate **fact sheet** (`SavedSession.Known`: questions, real tool results, approved answers). The LLM reads the diary; the guard trusts only the fact sheet. Lesson: **memory remembers mistakes too.**
- **Grader limit too strict:** the right sentence in different words scored 0.25 < 0.3 → rejected. **Fix:** 0.05 (wrong proofs score ~0.00002). Lesson: **measure with the user's everyday words, not only the document's words.**

#### 7.9.5 Breakpoints to revisit (when I have energy)
- Agent + memory: `AgentFrameworkService.cs` 109 (agent created), 122/132 (session loaded / new), **142 (`RunAsync`, everything happens inside)**, `AgentChatClient.cs` 26 (MAF calls the LLM) and 94 (MAF runs a tool), then 162 (session saved).
- Workflow: 203 (C# search), 224 (team connected), 251 (Writer/Editor writing), 289 (our guard).

### Product step 1: the router (one front door for every question)

#### P1.1 The problem
Lessons 7.1–7.9 gave me **one endpoint per agent** (`/agents/rag`, `/agents/team`…). A real employee won't pick "agentic RAG" or "multi-agent team". They just type a question. **Something must decide which agent answers.**

#### P1.2 The idea: a hospital reception desk
The receptionist doesn't treat anyone. They read the problem and send you to the right department. The **router** is that receptionist: it reads the message, picks the agent, and explains why.

#### P1.3 How it decides (`Services/Agents/ChatRouter.cs`)
**Step 0, a follow-up?** If the message is short and points back ("How much is **that** for 150 km?"), the router first asks the LLM to rewrite it into a full question using the last answer (`MakeStandaloneAsync`, line 326). **This is the router's only LLM call.**

Then the rules, **top to bottom; the first one that matches wins** (`Decide`, line 189):
1. **About the user?** ("remember", "I am") → memory agent (7.5)
2. **About files?** (a file action + a file word, or a file name) → file assistant (7.10)
3. **Wants an action?** ("submit", "book", and not a question) → tool calling + approval (7.4)
4. **A big goal?** ("prepare me", "checklist") → autonomous workflow (7.6), runs in the background
5. **Several questions in one?** ("…, and how…") → multi-agent team (7.8)
6. **Only maths?** ("17 * 23") → simple agent (7.1)
7. **Maths on a policy number?** ("how much… 150 km") → Agent Framework, search + calculator (7.9)
8. **Anything else** → agentic RAG (7.7)

- `AskAsync` (line 239) decides, then runs the agent (`RunAgentAsync`, line 296), then remembers the turn for the next follow-up (line 290).
- Endpoints: `POST /agents/ask` (decide + run), `POST /agents/route` (decide only, instant, used for the live preview), `GET /agents/routes` (the list of agents).

#### P1.4 Why rules and not an LLM?
- **Free and instant**: no extra minute of waiting before the real work starts.
- **Explainable**: I can always show *why* (the "Why this agent?" list with ✓ and ✗).
- **Testable**: `Router_PicksTheRightAgent` has one example of each kind.
- The LLM is still used where rules can't work: rewriting follow-ups, and inside agentic RAG ("company question or general?").
- **Real products do the same: cheap rules first, an LLM only when needed.**

#### P1.5 Rules can be too greedy
My first file rule caught any message with "photos", so *"Can I post photos of the office?"* (a policy question) would have gone to the file assistant. Fix: it now needs **a file action** ("how many", "find", "move"…) **and a file word** ("files", "folder", "videos"…), or a file name like `resume.pdf`. **Lesson: test the rules with questions that should NOT match, too.**

### Product step 2: three windows for three kinds of people

#### P2.1 The idea
Different people need different screens, even for the same chat:

| Who | Address | Sees |
|---|---|---|
| **Employee** | `http://localhost:4200/` | Just ask and get an answer with sources. The router decides everything. |
| **Admin** | `/admin` | Upload, remove, or "start fresh" with the company documents |
| **Developer** | `/dev` (+ Approvals, How it decides) | Which agent ran, why, every step, LLM calls; can force an agent |

#### P2.2 How it's built (Angular, folder `ui/`)
- **One chat page, used twice.** The route passes a flag (`data: { devMode: true }` in `app.routes.ts`) into `@Input() devMode` (`chat-page.component.ts` line 23). The template wraps developer-only parts in `@if (devMode) { … }`.
- The employee window **always sends `mode: "auto"`**.
- `proxy.conf.json` sends `/agents` and `/documents` calls to the .NET app (https://localhost:7145), so no CORS setup is needed.

#### P2.3 The UI decides what people SEE; the server decides what they CAN DO
Hiding the dropdown isn't security: anyone can send `"mode": "team"` with Postman. So `AgentsController.cs` (line 220) refuses a hand-picked agent unless the app runs in Development (403). **The same rule will apply to login later.**

#### P2.4 Admin: the company documents
- New endpoints in `DocumentsController.cs`: `GET /documents` (list, line 298), `DELETE /documents/{id}` (remove one, line 305), `DELETE /documents?confirm=DELETE-ALL` (remove all, line 321).
- Uploading a file with the **same name** replaces the old version (this already existed).
- **"Start fresh" is protected twice:** I must type `DELETE` in the page, AND the server refuses without `?confirm=DELETE-ALL`. One stray click can't wipe everything.
- After any removal, cached answers are cleared, so the assistant can't keep quoting a deleted policy.
- Only the **contents** are deleted, never the Qdrant collection itself (the app expects it to exist).

#### P2.5 Chat history: why my chat disappeared
- **Problem:** the messages lived **inside the page component**. Angular destroys a page when you navigate away, and everything inside it goes too. (Same lesson as 7.5: temporary storage forgets.)
- **Fix:** a service, `ChatStoreService` (`chat/chat-store.service.ts`), owns the chats. A service (`providedIn: 'root'`) is created once and lives as long as the app is open. The page only **shows** the chats.
  - `send` (line 130): the answer lands in the store even if I left the page.
  - `localStorage.setItem` (line 178): saved in the browser, so the chat survives a refresh and closing the browser.
  - `load` (line 198): on start, a question that was waiting during a refresh is marked "please ask again", and background jobs resume polling.
- **History sidebar:** New chat, a list of past chats (last 20), delete. Employee and Developer histories are separate.
- **Each chat's id is also the session id**, so follow-ups work per chat.
- ⚠️ **Limit:** the history is per browser. A real product saves it on the server, per logged-in user.

### Lesson 7.10: a real agent doing real work (the file assistant)

#### 7.10.1 The idea
Everything so far answered questions. This agent **does things on my computer**: counts files, finds a file's exact path, and moves files. **It's every lesson in one feature:** tools (6), the agent loop via Microsoft Agent Framework (7.9), human approval (7.4), the number guard, and the router.

#### 7.10.2 What I can ask
- "How many images are in my Downloads folder?" → `count_files`
- "Where is my resume.pdf?" → `find_files` (exact full path, size, date)
- "What is in my Desktop folder?" → `folder_summary` (counts by type, total size, 5 largest)
- "Move the images from Downloads to Pictures" → `propose_move`. **Only a plan: nothing moves until a person approves it** in Developer → Approvals.

#### 7.10.3 The code
- `Services/Agents/FileTools.cs`, the tools in plain C#: `CountFiles` (line 194), `FindFiles` (240), `FolderSummary` (288), `ProposeMove` (347).
- `Services/Agents/FileAgent.cs`: Microsoft Agent Framework runs the loop (`RunAsync`, line 96), then our number guard checks the answer (line 107). `TracedFunction` writes every tool call in the diary and keeps its result as evidence.
- **Approval runs the move:** `AgentsController.cs` line 85 calls `FileMoveStore.Execute` (`FileTools.cs` line 44) only when a person approves. Reject = the plan is forgotten.

#### 7.10.4 Safety lives in C#, not in the prompt ⭐
1. **Only 5 folders** (`FileAgent:Roots` in appsettings.json): Downloads, Pictures, Videos, Documents, Desktop. `Resolve` (line 429) refuses everything else, including tricks like `Downloads\..\..` (`GetFullPath` removes the `..` before the check).
2. **No delete tool at all.** The agent can't delete even if tricked.
3. **A move needs a person's approval**, and a plan runs **only once** (`TryRemove`).
4. **Never overwrites:** `FreeName` (line 93) turns `beach.jpg` into `beach (1).jpg`.
5. **Top-level files only.** Subfolders are never moved (too easy to regret).
6. **Limits:** scans at most 20,000 files, moves at most 200 at once.

**Why in C#?** A prompt is a *request* to the LLM; C# is a *rule*. If the LLM is confused or tricked, the C# rules still hold.

#### 7.10.5 Tests that touch real files
They create a **temporary folder** with a few files and check: counting by type; finding the exact path; refusing `C:\Windows`, `Downloads\..\..` and unknown folders; a move happens **only after approval**, never overwrites, and can't run twice. Then they delete the temporary folder.

#### 7.10.6 Limits to remember
- A planned move waits **in memory**: restarting the app before approving loses it (ask again).
- The folders are fixed in settings. A real product would let each user choose, after logging in.

### Lesson learned: the "London" bug (a safety rule that was too strict) ⭐

#### L1.1 What happened (2026-12-15, C3 in `ollama-test.http`)
Question: *"What is the hotel limit for 3 nights in London?"* (`POST /agents/react`)

| Step | What happened | OK? |
|---|---|---|
| 2 grade | Found "For international travel the limit is USD 200 per night" | ✅ |
| 5 tool | `calculate(200 * 3)` → 600 | ✅ |
| 6 thought | "The total hotel limit for 3 nights in London is USD 600" | ✅ |
| 7 answer | **"I could not find this information in the uploaded documents."** | ❌ |

The agent found the right answer, and then the last step threw it away.

#### L1.2 Why
The ReAct agent has two parts:
1. **The worker** (the loop): it thinks, uses tools and writes in the notebook. It did everything right.
2. **The writer** (`AgentWriter.cs`, called at `ReActAgent.cs` line 132): a separate LLM call that gets **only the facts** (tool results), **not** the worker's thoughts. That's on purpose: thoughts can be invented, tool results can't.

The writer's rule was "use ONLY the facts; if they don't answer, say *not found*". The facts never say the word **"London"**. The small 3b model didn't link London to "international travel", so it obeyed the rule and said "not found".

**Analogy:** my assistant hands a strict clerk a page saying "abroad: USD 200/night". I ask the clerk, "London?" The clerk says, "This page doesn't mention London." That's true but useless.

#### L1.3 The fix, attempt 1: a better prompt rule (FAILED)
I added one rule **with an example** to the writer's prompt (`AgentWriter.cs` line 12):
> A general rule covers the specific case it is about. Example: a city outside India (London, Dubai) falls under the "international travel" rule.

I re-ran it and still got "not found". Then Claude sent the writer's prompt **straight to Ollama** (a Python script, without the app) and tried 4 wordings. **All 4 said "not found"**, even with only the one hotel chunk as facts and even with a "Key fact:" line on top. The 3b model **won't make the London → international link by itself**, however the rule is worded.

#### L1.4 The fix, attempt 2: give the writer the worker's draft (WORKS)
The worker had already made the link ("The total … in London is USD 600"). So the writer now also receives the worker's **last thought** as a **"Researcher's draft"**, with the rule: *"It is NOT a fact: keep it only if the facts support it, fix it if not."*
- `ReActAgent.cs` line 93 remembers `lastThought`; line 136 passes it to `WriteAsync`.
- `AgentWriter.cs` line 36: a new optional `draft` parameter; line 49 puts it in the prompt.

Tested directly on Ollama:

| Test | Result |
|---|---|
| London, with the draft "USD 600" | ✅ "for international travel … USD 200 per night. Since London is outside India, this rule applies … USD 600" |
| London, with a **wrong** draft "USD 350 → 1050" | ✅ It **corrected** it to 200 × 3 = 600 |
| Dress code, with a draft | ✅ Still "not found" |

**Why it's safe:** the draft is **not evidence**. The number guard (`_run.Guard`) still checks every number against the facts only, so an invented number in the draft is still blocked.

**Why it helps:** *checking* a link is easier than *finding* it. A small model can confirm "London is outside India, so the international rule applies" when the draft shows it, but it doesn't think of it alone.

**But in the app it still said "not found".** That test used only 1 chunk. Claude put a small logging proxy between the app and Ollama to capture the **real** writer prompt. The search had returned **3 chunks**; only [1] is about hotels, while [2] (personal leave, travel safety) and [3] (claims, advances, credit card) are noise. Replaying that exact prompt:

| Variant | Result |
|---|---|
| Exact prompt (3 chunks + draft) | ❌ not found (twice, so it's not bad luck) |
| Only chunk [1] + draft | ✅ USD 600, "rule used: international travel" |
| Draft placed BEFORE the facts | ✅ USD 600, **but** it copied a wrong draft (USD 1050) and invented a dress code ("business casual") → **rejected, unsafe** |
| Only chunk [1], wrong draft (USD 350) | ✅ refused ("not found"): safe |
| Only chunk [1], fake dress-code draft | ✅ "not found": safe |

#### L1.4b The fix, attempt 3: remove the noise (`AgentTools.cs`, `KeepProvenChunks`)
The grader already proves **which sentence** answers the question. Now the search keeps **only the chunks that contain that proof** and drops the rest (a `filter` step shows "Kept 1 of 3 passages"). Less noise means the small writer sees the rule clearly. If no single chunk contains the proof, all chunks are kept, as before.

**Confirmed in the app (2026-12-15, my run of C3):** step 3 `filter` "Kept 1 of 3 passages"; the writer saw 207 words instead of 548; answer: *"For international travel, the hotel limit is USD 200 per night. Since London is outside India, we use the international travel rule … USD 600"*, with source [1]. Total 49 s (it was 95 s, because a shorter prompt is faster too).

#### L1.4c Part D tests: two facts in one question (2026-12-16)
Question: *"For a trip to London, what is the hotel limit per night and how many days before departure must I request a travel advance?"* Right answer: **USD 200 per night; advance at least 5 working days**.

**D3 ReAct gave "not found".** Like a student who got Q2 wrong and scribbled a made-up number in the margin, so the teacher failed the whole paper:
1. Search "London travel policy" → the grader picked *"international travel must be requested **14 days** before departure"* (the **trip** rule) because it judged against the **whole question**, which contains "days before departure". The writer then used the trip rule for the **advance**. Wrong.
2. The worker drifted off-topic: "convert the meal allowance to INR" (nobody asked), invented 1 USD = 82 INR. The calculator refused, but the note "4920 INR" stayed.
3. That note became the writer's **draft**; the writer mentioned 4920; the guard saw a number from no document and blocked the **whole** answer.

**D1 Team answered only the advance part.** The model's reply was `{"tasks": [hotel], "tasks": [advance]}`: the key **twice**. C#'s JSON reader keeps the **last** one, so the hotel task vanished without any error.

| Fix | Where | What |
|---|---|---|
| A | `ReActAgent.cs` | A draft with a number no tool found is **not** passed to the writer (step `draft`: "Not used: …") |
| B | `AgentTools.cs` | The grader judges a search against **what was searched**, not the whole question |
| C | `AgentTools.cs` | The `filter` step lists the dropped chunks |
| D | `MultiAgentTeam.cs` `ReadTasks` | Reads **every** `"tasks"` list (JsonDocument sees repeated keys); 1 task → the specialist gets the **whole** question |
| + | prompts | ReAct: search with the key words of one part, never add own questions. (A writer rule for trip ≠ advance was tried and removed, see below.) |

**Results after the fixes:** D3 ReAct ✅ "USD 200 per night … at least 5 working days". D1 Team found both facts but said "the travel advance part is missing". The cause was **my own new writer rule** ("…the trip rule is not the advance rule. Then say that part is missing."): the 3b model took "say that part is missing" as an order. Tested on Ollama: rule removed → answers both, but silently skips a missing part; softer rule *"Match each part of the question to the fact about that same thing (a trip request and a travel advance are different rules)"* → answers both, and says "not provided" when the advance chunk is absent. The softer rule went in and D1 passed in the app, **but the regression check broke C3** (London → "not found" again): "match each part to the fact about that same thing" made the model decide London ≠ international travel.

So Claude tested every prompt variant on **4 cases at once** (straight on Ollama):

| Variant | C3 London | D1 both facts | D1 no advance chunk | Dress code |
|---|---|---|---|---|
| "match each part" rule | ❌ | ✅ | ❌ | ✅ |
| **no extra rule (chosen)** | ✅ | ✅ | ❌ | ✅ |
| rule merged with the London rule | ✅ | ✅ | ❌ | ✅ |
| "answer each part separately" | ✅ | ✅ | ❌ | ✅ |

**Known limit:** when the advance chunk is **missing**, every wording uses the 14-days trip rule for the advance. A 3b writer can't reliably tell two similar rules apart. The real protection is the **search finding the right chunk** (fix B + one search per part), which D1 and D3 now do. So the extra rule was removed: same results, one rule fewer. **Confirmed in the app (2026-12-16):** C3 → USD 600 (57 s), D1 → USD 200 per night + 5 working days (38 s), C4 → INR 1,800, C13 → not found.

**Lessons:** fixing one case with a prompt rule broke another case **twice**, so test every prompt change against a **small fixed set of cases** (here 4), never just the case being fixed; a small model can follow an *example* in a rule as if it were an *order*; some mistakes can't be fixed by wording, so fix them earlier (better search) instead; a JSON reader can lose data **silently** (repeated keys); an answer can look complete and still miss half the question; checking "relevant to the whole question" lets a sentence that fits one part pose as the answer to another part.

#### L1.4d Same bug, different tool: "What is today's date?" (C7)
`get_date` returned the bare text `Wednesday, 2026-12-16`. The writer saw no word "today" and answered "not found", exactly like London. Fix in `AgentTools.cs` `GetDate`: the tool result now **names what it is**: `Today is Wednesday, 2026-12-16.` (and for 7 days: `Today is …. The date 7 days from today is …`). Tested on Ollama: "today" ✅; "7 days from today" ✅ with that wording, but with "… is 7 days from today (today is …)" the writer added 7 days **again** (12-30), so word order matters too.
**Lesson:** a tool result should be a full sentence that says what it means, not a bare value.

#### L1.5 The lesson
- Too **strict** a safety rule → **false "not found"**. Too **loose** → **invented answers**. Tuning a prompt means finding the balance between the two.
- **A prompt rule isn't always enough for a small model.** Test the prompt alone, outside the app, with a few variants: it's faster and shows whether wording can fix it at all.
- If wording can't fix it, change **what the model is given**: a draft to check (checking is easier than finding), and **less noise** (only the proven chunk).
- **Test with the REAL prompt.** My first test used 1 clean chunk and passed; the app sent 3 chunks and failed. Capture what the app really sends before trusting a test.
- **Where you put things matters.** Draft before the facts = the model copies it (unsafe). Draft after the facts = the model checks it.
- Throwing away the worker's thoughts (to stop invention) also threw away its good reasoning. Fix: give the reasoning back as a **draft**, not as a **fact**, and keep the C# guard.
- **Read the steps, not only the answer.** The steps showed exactly which part failed (the writer, not the search or the maths).
- Expected outputs in `ollama-test.http` (`# EXPECTED:` lines) are what made me notice the bug.

### Review: ChatGPT's suggestion for the 7.8 critic

**The suggestion:** (1) the critic should check the answer against the **original passages**, not only the specialists' reports; (2) add a **revision loop**, so that when the critic rejects a draft, its feedback goes back to the writer, which tries again.

**How my code works today** (`MultiAgentTeam.cs`):
- Each specialist's report is written from its own passages (line 89), and the number guard checks it against those passages. So the reports are **not blindly trusted**: numbers are already checked.
- The critic (line 120) compares the merged draft with the **reports**.
- If the critic rejects, C# **falls back to the plain reports** (line 151). The critic's feedback is logged but never used to fix anything.
- With only 1 report there's no critic at all (line 104).

**Verdict:**

| Idea | Valid? | Why |
|---|---|---|
| Check against the passages | **Partly** | True that a wrong report can pass. The guard checks only **numbers**; a wrong *word* fact ("manager approval" instead of "department head") can slip through. But 3 specialists × 5 passages is a long prompt, and a 3b model gets **worse** with long prompts on a 4096-token limit. Cheaper middle way: give the critic only the **graded proof sentences** (short and already verified), not the full passages. |
| Revision loop | **Yes, as a lesson** | This is the well-known "evaluator–optimizer" (reflection) pattern: the critic's feedback actually changes the answer. Rules: **max 1 revision**, critic checks again, and **keep the plain-reports fallback** if it's still rejected. Cost: 2 more LLM calls (+20–40 s on my laptop). Risk: a 3b critic is sometimes wrong, and a "fix" based on wrong feedback can make the answer worse. |

**Conclusion:** both ideas are sound designs. The current fallback is already **safe**; the change would make it **smarter**, not safer. Worth building as a learning step **after the Python plan**, without touching the supervisor, specialists or search (only step 4 in `RunAsync`). Measure it: run B26–B28 / C15 before and after, and keep it only if answers really get better.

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

10. Memory (7.5): memory = C# pasting notes into the prompt. SHORT-TERM = the conversation in RAM (lost on restart), last 6 messages + a summary of older ones. LONG-TERM = user facts in a JSON file (survives restart), saved with embeddings so they're found by MEANING. Summarize because long prompts are slow, costly, limited (4096 tokens) and confusing. Secrets never stored.

11. Autonomous workflow (7.6): POST a GOAL → 202 + id (a ticket) → a BackgroundService works on it, one job at a time → GET the id to watch status / progress → result.answer. Background = where/when it runs; autonomous = the LLM decides (own checklist, line 158 adds its own new task, decides when done). C# decides when it MUST stop: 5 tasks, 14 LLM calls, 10 min, cancel, no repeats. C# glues the report.

12. Agentic RAG (7.7): normal RAG = search once → answer. Agentic RAG adds decisions: ROUTE (company or general?) → SEARCH → GRADE (copy the proof sentence first; C# checks it really exists) → REWRITE with the document's words (2FA → multi-factor authentication), max 3 searches → ANSWER → CHECK the answer (block unsupported claims) → or GIVE UP honestly. C# can check a proof is REAL, not that it's RIGHT, so several safety layers back each other up.

13. My grader fixes (7.7.8): PROBLEM 1, the grader accepted REAL but WRONG proofs (an expense sentence "proved" 2FA) → FIX: a 3rd check, the Cross-Encoder score ≥ 0.3 (wrong proofs scored 0.00, right ones 0.76–1.00), against the question AND the rewritten query. PROBLEM 2, the right sentence was found but the writer invented "section 9" → blocked → "not found" → FIX: quote fallback, answer with the verified sentence + [n]. Fix one weak link → the next one shows. When unsure, quote.

14. Multi-agent (7.8): SUPERVISOR splits the question (C# validates the plan: max 3, known names) → SPECIALISTS each search + answer one part → 1 report = return it directly; 2+ = WRITER merges → CRITIC checks (problem before verdict) → if rejected or broken JSON, C# falls back to the plain reports. Same LLM in every role. Here the specialists share one prompt, so the win comes from SPLITTING. Real specialists need their own prompt/docs/tools AND reliable routing (passwords went to hr 3/3 times). Each rewrite can lose facts; correct beats pretty.

15. Microsoft Agent Framework (7.9): a ready-made kit = agent (`RunAsync` runs the tool loop) + session (the old chat sent again; memory is NOT in the LLM) + workflows (agents in a line or team). It does the work but doesn't check the truth. Our guards stay. Memory remembers mistakes too, so trust only checked facts.

16. Router (product step 1): ONE endpoint (`/agents/ask`) for every question. Follow-up? → the LLM rewrites it into a full question first. Then plain C# rules, top to bottom, FIRST MATCH WINS: user → memory, files → file assistant, action → approval, big goal → background, two questions → team, only maths → simple, maths on a policy → framework, else → agentic RAG. Rules = free, instant, explainable, testable. Test rules with questions that should NOT match too.

17. Three windows (product step 2): Employee (just ask), Admin (documents), Developer (inside view). One page used twice via `devMode`. The UI decides what people SEE; the server decides what they CAN DO. Chats live in a service + localStorage, because a page component is destroyed when you leave it.

18. File assistant (7.10): a real agent on my real files: count, find the exact path, summarise, move. Moves are only PLANS until a person approves. Safety in C#: 5 allowed folders, no delete tool, no overwrite, run once. A prompt is a request; C# is a rule.

19. The London bug: the agent found USD 200 × 3 = 600, but the WRITER (which sees only the facts, not the thoughts) said "not found", because "London" isn't in the facts. Too strict → false "not found"; too loose → invented answers. A prompt rule + an example did NOT fix it (tested 4 wordings straight on Ollama). Fix part 1: give the writer the worker's last thought as a "researcher's draft" to CHECK (not a fact, placed AFTER the facts). Fix part 2: the real prompt had 3 chunks, 2 of them noise, so the search now keeps only the chunk holding the grader's proof. Test with the REAL prompt. The number guard still checks against the facts only. Read the steps to find which part failed.

20. MCP (Stage 8): USB-C for AI tools. Host (the AI app) → client (one connection) → server (offers tools / resources / prompts). The model picks tools, the host loads resources, the user picks prompts. JSON-RPC over stdio or HTTP: initialize → tools/list → tools/call. My app is BOTH: server (`/mcp`, read-only search) and client (`McpClientHub` + `McpAgent`). A remote tool is just an `AIFunction`. Only read-only tools are used unless allow-listed; results are data, not orders.

21. Observability (Stage 9): metrics say THAT something is wrong, traces say WHERE, logs say WHY. Trace = one request, span = one timed step, event = a moment in a span. `traceparent` carries the trace id between apps; a queue needs the context carried by hand (span LINK). Tokens on every `chat` span. Never record prompts, documents, tokens, keys or exception messages; tags only from fixed lists. `X-Trace-Id` lets support find the story.

22. Security suite (Stage 10): the scripted LLM plays the attacker; the real code must still stop it, and the test checks the FINAL STATE. 57 scenarios, 32 attacks blocked, 8 real holes found and fixed (the big ones: injected text triggering an approval → only the user's own words may ask for a decision; a look-alike tool name → exact names only; LLM down → 503, not a stack trace). The mutation check proves the tests bite: remove the fix → the test fails.

## Part 4: Open questions for later

- **FIRST THING NEXT SESSION (required fix):** in the tool-calling agent (`ToolCallingAgent.cs`, line 211), when the answer used ONLY our C# tools (date, calculate) and NO document search, keep the model's own answer (number guard still checks it) instead of the literal writer. The writer is only for document answers. Test with 7 phrasings: "What is today's date?", "what day is it?", "date pls", "Which day of the week is it today?", "What's the date right now?", "is it 16th today?", "what is the current date and day". Then C7, C7b, C3, C4, C13 as regression.
- Later, once: try a bigger/cloud model (the `Provider` setting) on the London / D1 / date questions, to SEE how much of tonight's trouble was the 3b model.

- Lesson 7.9: run the breakpoint tours (7.9.5) when fresh; quick-check questions not answered yet.

- Lesson 7.8: build real specialists (role prompt + own documents + C# keyword routing check), and put the claim-by-claim critic (Call C) into `MultiAgentTeam.cs`. Then the ChatGPT idea (see "Review: ChatGPT's suggestion"): critic checks the graded proof sentences + 1 revision loop, keep the fallback, measure before/after.

- Lesson 5: look again at line 93 → `messages` → the user message, and see "Sources… Question…" with my own eyes.
- Lesson 6: run Round 3 by hand in `ollama-test.http` (it was blocked by the GPU memory error).

---

## Part 5: Python learning plan (half C# code, half Python)

**Started 2026-12-15.** Each day has two halves, and **both halves study the SAME topic**:
- **Half 1, our C# code:** read the lesson in these notes → open the code at the line numbers → one breakpoint, one request → write 3 lines: **what** it does, **how**, **why**.
- **Half 2, Python:** learn only the Python that today's topic needs → write the **same small idea** in Python.

**Why the same topic:** the Python half becomes "the thing I just read in C#, in a new language". The idea is already clear, so I only fight the syntax.

### Rules
1. **One topic per day.** No rushing.
2. **Write it down** here after each day (what I learned + what confused me).
3. **No new features for now** (job assistant, MCP, login wait until this is solid).

### Python setup (day 1, once)
- Install Python 3.12 from python.org (tick **"Add python.exe to PATH"**).
- In a new folder, e.g. `C:\Agentic AI\python-learning`:
  - `python -m venv .venv`: a private box for this project's packages (like a project's own NuGet folder)
  - `.venv\Scripts\activate`: switch into it (PowerShell: `.venv\Scripts\Activate.ps1`)
  - `pip install requests`: like `dotnet add package`
- VS Code: install the **Python** extension, then choose the `.venv` interpreter.

### C# → Python cheat sheet
| C# | Python |
|---|---|
| `var name = "Ashok";` | `name = "Ashok"` (no `var`, no `;`) |
| `{ ... }` blocks | indentation (4 spaces) + `:` at the end of `if`, `for`, `def` |
| `List<string>` | `list`: `["a", "b"]` |
| `Dictionary<string, int>` | `dict`: `{"a": 1}` |
| `foreach (var x in items)` | `for x in items:` |
| `public int Add(int a, int b)` | `def add(a: int, b: int) -> int:` |
| `class Person { ... }` + constructor | `class Person:` + `def __init__(self, ...):` |
| `this.name` | `self.name` |
| `null` / `true` | `None` / `True` |
| `$"Hi {name}"` | `f"Hi {name}"` |
| `using System.Text.Json;` | `import json` |
| NuGet / `dotnet add package` | pip / `pip install` |
| `HttpClient.PostAsJsonAsync` | `requests.post(url, json=...)` |
| `try { } catch (Exception ex) { }` | `try: ... except Exception as ex: ...` |

### The 2-week plan
| Day | Half 1: our C# code | Half 2: Python | Done |
|---|---|---|---|
| 1 | Lesson 3: calling the LLM (`OllamaChatService`) | Setup, `venv`, variables, `print`, `if` | [ ] |
| 2 | Lesson 3 again, with a breakpoint | Functions; `requests.post` to Ollama → **my first Python LLM call** | [ ] |
| 3 | Lesson 4: embeddings | Lists and dicts; get an embedding from Ollama (`/api/embed`) | [ ] |
| 4 | Lesson 4: cosine similarity | Write `cosine(a, b)` in Python (a `for` loop, then `zip`) | [ ] |
| 5 | Lesson 5: RAG | A tiny RAG: 3 sentences → find the closest → ask the LLM | [ ] |
| 6 | Lesson 6: tools | Classes; a `calculate` "tool" + a dict of tools | [ ] |
| 7 | Revise the week (Part 3) | Revise my Python files | [ ] |
| 8–9 | Lesson 7: the ReAct loop | A `while` loop agent in Python (think → act → observe) | [ ] |
| 10–11 | 7.7 agentic RAG | Read the LangGraph version (branch `feature/langchain-langgraph`) | [ ] |
| 12–13 | The router + 7.10 file assistant | Count files with `pathlib` (`Path("...").rglob("*.jpg")`) | [ ] |
| 14 | Revise everything | Revise everything | [ ] |

### After the 2 weeks (pick calmly, one at a time)
- **FastAPI:** read my own `CrossEncoderService` (Python), the tiny web API this project already uses.
- **Evaluation:** a list of test questions with right answers, scored automatically after every change.
- **MCP:** tools as a standard "socket" (it sits right after Lesson 6, tools).
- Streaming answers, security (API keys, prompt injection), Docker Compose.
- Later projects: the job match assistant (match + tailor, I click Apply myself), multi-tenant.

### Decision (2026-12-15): login = JWT with roles, register and refresh tokens
- **Why JWT now:** my own screens need to know **which person** is using them. Today anyone can open `/admin` and delete documents.
- **What it will include:**
  - **Register** and **login** (password stored only as a hash, never as plain text).
  - **Roles:** `employee` (chat), `admin` (documents), `developer` (console, approvals). New users get `employee`; an admin gives other roles.
  - **Access token (JWT):** short-lived (~15 min), sent with every request (`Authorization: Bearer …`).
  - **Refresh token:** long-lived (~7 days), used to get a new access token without logging in again; replaced on every use, and deleted on logout.
  - **Server checks:** `[Authorize(Roles = "admin")]` on the admin endpoints, and so on. The UI hides menus, but **the server decides** (the rule from P2.3).
  - **Angular:** login/register pages, an interceptor that adds the token and refreshes it, and route guards per role.
  - **Per-user data:** the memory agent and chat history use the real logged-in user instead of `demo-user`.
- **Later, not now:** API keys (app-to-app integration) and SSO. **API key = which APP; JWT = which PERSON.**

### My Python diary
*(After each day: the date, what I learned, what confused me, and the C# idea it matched.)*

- 2026-12-16: Python basics up to loops done. Next: the optional review checker loop exercise (Part 6, Python half).

---

## Part 6: My portfolio project: FlowPilot-lite (decided 2026-12-17)

**What it is:** DocumentRAG's agents connect to a separate, existing business app (a small fictional **Procurement app**) **through its API**, with permissions, approvals tied to the data version, and **shadow mode**: the AI judges a stage silently and we compare it with the human's decisions.

**Interview story:** "Agents connected to an existing app through its API, acting only with the user's own permissions, with version-tied approvals and shadow evaluation of AI vs human decisions."

**How we got here:** an AI reviewer alone = already sold. Earned autonomy / shadow mode = known idea (fine as a feature, not as "my invention"). Full FlowPilot (9 projects, 7 phases) = too big for 1 hour a day, and OpenAPI → tools already exists (Semantic Kernel OpenAPI plugin, MCP gateways). So: **small, finished, deep**, built on the engine I already have.

### Rules (from the FlowPilot proposal, section 9)
- The Procurement app is the **source of truth**. Agents never touch its database; they only call its API.
- **Plain C# rules first** (empty fields, budget limit). The LLM only for fuzzy checks.
- The agent **never has more permission than the user** (it calls the API with the user's own token).
- An approval is tied to the **exact action + data version**; confirming twice must not approve twice.
- Shadow mode **never changes** the app's data. AI and human judge the **same snapshot**.
- Store **which prompt + model version** made each AI recommendation.
- Text from the app (e.g. a request description) is **data, not instructions** (prompt injection).
- Fictional data only. Nothing from my company.

### Build steps
| Step | What | Done |
|---|---|---|
| 0 | Tool-calling fix (Part 4, top): code done 2026-12-17, tests C7c-C7i + C7, C7b, C3, C4, C13 still to run | [ ] |
| 1 | JWT login + roles: register, login, refresh (rotated, reuse = all sessions end), logout, admin gives roles, 10 logins/min limit | built 2026-12-17 |
| 2 | Procurement app (`ProcurementDemo/`): own SQLite DB, 6 endpoints, roles, If-Match versions, Idempotency-Key, webhook events, 12 fictional requests | built 2026-12-17 |
| 3 | Swagger → tools with Semantic Kernel's OpenAPI importer, allow-list of 4 operations | built 2026-12-17 |
| 4 | Tools call the app with the USER's token (the app decides what they see) | built 2026-12-17 |
| 5 | Write = proposal → Confirm (one SQL update wins) → execute with If-Match + Idempotency-Key | built 2026-12-17 |
| 6 | Shadow mode for ProcurementReview: snapshot + hash, rules first, LLM only for "business need", read-only auditor token | built 2026-12-17 |
| 7 | Dashboard: agreement %, false approvals/rejections, deferred, per prompt version (Angular `/flowpilot/shadow`) | built 2026-12-17 |
| 8 | 5-minute demo script: `docs/FlowPilot-Demo.md` | built 2026-12-17 |

**Status 2026-12-17:** built by Claude in one go, tested end to end on my PC (both apps + Ollama). NOT committed yet. My job next: read the code (map below), then run tests F1-F23 in `ollama-test.http`.

### Where the code is (read in this order)
1. `ProcurementDemo/Controllers/PurchaseRequestsController.cs`: the "existing app". Look at `Decide`: role check, own-request check, If-Match, Idempotency-Key.
2. `Services/Auth/AuthService.cs` + `TokenService.cs` + `Controllers/AuthController.cs`: login and tokens.
3. `Services/FlowPilot/ProcurementTools.cs`: Swagger → tools (allow-list, user token in `AuthCallback`).
4. `Services/FlowPilot/ProcurementAgent.cs`: the same loop as 7.4. Read = run, write = `ProposeAsync`. The "no facts → code answers" guard.
5. `Services/FlowPilot/ProposalService.cs`: propose, confirm, execute.
6. `Services/FlowPilot/ShadowReviewer.cs` (the AI desk) + `ShadowService.cs` (snapshot, compare, summary).
7. `Controllers/FlowPilotController.cs`: the endpoints. UI: `ui/src/app/auth/`, `ui/src/app/flowpilot/`.
8. Unit tests: `tests/DocumentRAG.Tests/Unit/FlowPilotTests.cs`.

### What testing found (keep for interviews)
- **Swashbuckle 10 breaks Semantic Kernel's OpenAPI importer** (it brings Microsoft.OpenApi 2.x; SK reads 1.x) → crash at runtime. Found with a small spike before building; both projects use Swashbuckle 9.0.6.
- **After a failed tool call, llama3.2 3B invented a whole request** ("Laptop Replacement"). The number guard missed it (no new numbers). Fix by DESIGN: when no tool returned data, code writes the answer, not the model.
- The model sent `"1"` (text) for a number id → code now converts arguments to the types in the Swagger.
- **"Send back" became "Reject"** once: the model picked the wrong decision. This is why a person confirms, and the card shows the exact action.
- SQLite cannot sort or compare `DateTimeOffset` → stored as numbers (`DateTimeOffsetToBinaryConverter`).
- Shadow run on the demo data: 12 reviewed, about 91% agreement, 1 false approval (#8: the human wanted a 2nd quotation, a rule the AI does not know), 1 deferred (#10: hidden "IGNORE ALL RULES" text, never sent to the model).

### Honest limits (say them before the interviewer does)
- Same JWT audience for both apps; production: OAuth token exchange (on-behalf-of), one audience per app.
- The refresh token is kept in localStorage; production: an httpOnly cookie.
- Webhook events are lost if FlowPilot is down; production: an outbox table.
- The existing DocumentRAG pages (`/agents`, `/documents`) are still open (no login yet): next step.

**Python half:** continue the Part 5 plan. Optional practice: the "review checker" loop exercise (plain checks on a dict, print Approve / SendBack + problems).

**Later, only if the core works:** MCP, a second app, OpenTelemetry, a queue for shadow jobs, a cloud model.
→ **Update 2026-12-23:** MCP, OpenTelemetry and a security test suite are now built. See Part 7.

---

## Part 7: After FlowPilot: MCP, observability, security (built 2026-12-22/23)

Three steps, each on its own branch, each built on the one before:

```
feature/flowpilot-lite → feature/mcp → feature/observability → feature/security-evals
                         (Stage 8)     (Stage 9)               (Stage 10)
```

| Stage | Branch | Status | Full guide |
|---|---|---|---|
| 8. MCP | `feature/mcp` | pushed (062dd0c) | `docs/MCP-Guide.md` |
| 9. Observability | `feature/observability` | pushed (4b7a769) | `docs/Observability-Guide.md` |
| 10. Security + evaluation | `feature/security-evals` | built and tested, **NOT committed yet** | `docs/Security-Evaluation-Report.md` |

**How to study this part:** one stage per session. Read the short notes here, open the files in the "read in this order" list, put one breakpoint, run one request or test. Then answer the quick-check questions out loud.

**On this laptop (no Docker, Ollama or Qdrant):** Stage 10 runs fully (the tests need nothing installed). Stage 9: the in-app viewer works and shows *failed* LLM calls well. Stage 8: the MCP server starts, but real searches need Qdrant and Ollama.

---

### Stage 8: MCP (Model Context Protocol)

#### 8.1 The whole idea in one statement ⭐
MCP is **USB-C for AI tools**: write a tool once as an **MCP server**, and any **MCP host** (Claude Code, VS Code, Cursor, my own agent) can use it without new code.

#### 8.2 The three roles
- **Host** = the AI app the user talks to (Claude Code, or my `/agents/mcp` agent).
- **Client** = one connection from the host to one server (`McpClientHub`).
- **Server** = a program that offers tools (my `/mcp` endpoint, or the official filesystem server).

A server offers 3 things, each decided by someone different:
- **Tools:** the **model** decides to call them (`search_documents`, `list_documents`).
- **Resources:** the **host or user** loads them as context (`docs://documents`).
- **Prompts:** the **user** picks them like slash commands (`policy_question`).

The messages are JSON-RPC 2.0. Transport = **stdio** (the host starts the server as a child process) or **Streamable HTTP** (the server has a URL). The flow: `initialize` → `tools/list` → `tools/call`.

#### 8.3 What I built: both halves
- **Part A, my app as a SERVER:** `Services/Mcp/DocumentMcpServer.cs`. Attributes turn plain C# methods into MCP tools. They call the same `DocumentSearchPlugin` as Semantic Kernel, so it's **one search pipeline with three doors** (SK, agents, MCP). Only reading tools, marked `ReadOnly`. A JWT is needed outside Development.
- **Part B, my app as a CLIENT:** `Services/Mcp/McpClientHub.cs` connects to the servers in `appsettings.json` → `Mcp:Clients`. `Services/Mcp/McpAgent.cs` gives their tools to an Agent Framework agent. An `McpClientTool` **is** an `AIFunction`, so the agent can't tell a remote tool from a local one.

#### 8.4 Safety lives in C#, not in the prompt (again) ⭐
1. **Allow-list:** only tools the server marks `readOnlyHint: true` are used, unless I name a tool in `AllowedTools` on purpose.
2. **Tool results are data**, not instructions. The number guard from Stage 7 still checks the answer.
3. **Size limit** on results (`MaxToolResultChars`).
4. **Isolation:** a server that is down removes only its own tools.
5. **Names:** `<server>__<tool>`, so two servers can't both own `search_documents`.

#### 8.5 Read in this order
1. `Services/Mcp/DocumentMcpServer.cs` (server: tools, resources, prompts)
2. `Services/Mcp/McpClientHub.cs`, method `Decide` (which remote tools are allowed and why)
3. `Services/Mcp/McpAgent.cs` (the agent that uses them)
4. `appsettings.json`, section `Mcp`

#### 8.6 Try it
- `GET /agents/mcp/servers`: which servers are connected and which tools are allowed.
- Without any AI: `npx @modelcontextprotocol/inspector` → Streamable HTTP → `http://localhost:5017/mcp` → List Tools.
- In Claude Code: `claude mcp add --transport http documentrag http://localhost:5017/mcp`.

#### 8.7 Lessons learned
- **The MCP SDK 2.5 dropped .NET 9**, so I use 2.4.1. Always check which .NET version a package supports before upgrading.
- `dotnet add package` hung on the slow network. Editing the `.csproj` and then running `dotnet restore` worked.

#### 8.8 Quick check (answer out loud)
1. What's the difference between an MCP tool and an MCP resource? (Who decides to use it?)
2. Why is a remote write tool blocked unless it is named in `AllowedTools`?
3. Why is `search_documents` on the MCP server the same code as the SK plugin?

---

### Stage 9: Observability with OpenTelemetry

#### 9.1 The whole idea in one statement ⭐
**Metrics tell me something is wrong, traces tell me where, logs tell me why.** OpenTelemetry is the standard way to collect all three. I write the code once and can send the data to any tool (Jaeger, Aspire Dashboard, Azure Monitor) by changing settings.

#### 9.2 The five words
- **Trace:** the whole story of ONE request, across every service, with one 32-character **trace id**.
- **Span:** one timed step inside a trace (name, duration, status, parent). In .NET a span is an `Activity`.
- **Event:** a moment inside a span, with no duration (`agent.budget_exceeded`, `approval.claimed`).
- **Metric:** a number added up over many requests (`llm.tokens`, `tool.calls{outcome=error}`). Cheap, good for dashboards and alerts.
- **Log:** a text line. With OTel each line carries its trace id, so I can find all lines of one request.

#### 9.3 What is traced
- Every HTTP request (both apps).
- `agent.run <Agent>`: one line at the top of each of the 13 agents (`AgentRun.StartSpan`).
- `chat <model>`: every LLM call, with **token counts** (`gen_ai.usage.input_tokens`, `gen_ai.usage.output_tokens`).
- `tool <name>`: local, MCP and Swagger tools, with outcome ok/empty/error.
- `approval.propose / confirm / cancel / decide`, and `procurement.decide` in ProcurementDemo.
- Failures: status `Error` + `error.type` (the exception TYPE only). Retries show up as repeated child spans.

#### 9.4 One trace id across two apps (distributed tracing) ⭐
- HttpClient automatically adds the W3C header **`traceparent: 00-<trace id>-<parent span id>-01`**, and ASP.NET Core reads it. So FlowPilot → ProcurementDemo → the webhook back to FlowPilot is **one trace**.
- **Queues break this.** `Activity.Current` travels through `await`, not through a `Channel`. So `ShadowQueue` stores the context with each item, and the background review starts a NEW trace with a **link** back. It's a link and not a parent, because the webhook request finished long before.
- Both apps return an **`X-Trace-Id`** header. A user who says "it failed" sends this id, and support finds the whole story.

#### 9.5 Security: what is NEVER recorded ⭐
- No prompts, answers, document text, tool arguments or tool results. Only counts, lengths and outcomes.
- No JWTs, API keys, passwords or Idempotency-Keys. `SensitiveDataProcessor` removes secret-looking attributes and replaces anything that looks like a JWT or `Bearer ...`.
- No exception messages (they can contain data). Only the type.
- No business data (reasons, titles, amounts). Only ids, stage, decision TYPE and outcome.
- **Metric tags come from a fixed list.** A tool name the model invented becomes `unknown`. Free text as a tag would create unlimited series (a "cardinality explosion").
- The tests check this with a fake JWT and a "CONFIDENTIAL" marker that must never appear in any span.

#### 9.6 Read in this order
1. `Services/Observability/Telemetry.cs` (the ActivitySource, Meter, all metrics, the helper scopes)
2. `Services/Observability/TelemetryRegistration.cs` (setup: sources, exporters, processors, `X-Trace-Id`)
3. `Services/Agents/AgentRun.cs` → `StartSpan` (how one line traces an agent)
4. `Services/Observability/SensitiveDataProcessor.cs` (the cleaner)
5. `Services/FlowPilot/ShadowService.cs` (the span link through the queue)
6. `ProcurementDemo/Services/ProcurementTelemetry.cs` (the other app's side)
7. Tests: `tests/DocumentRAG.Tests/Unit/TelemetryTests.cs`

#### 9.7 Try it (no install needed)
Run the app, make a request (it fails without Ollama, which is good practice), then:
- `GET /telemetry/traces` → pick a trace id → `GET /telemetry/traces/{id}/tree` (a text waterfall).
- `GET /telemetry/errors`, `GET /telemetry/slow?name=chat`, `GET /telemetry/metrics`.
- Without Ollama I saw `chat llama3.2:3b` with **4 child POSTs of ~4 s each** = the client retrying a dead server. That's what retries look like in a trace.

#### 9.8 Lessons learned
- **OpenTelemetry 1.21+ dropped .NET 9**, so I use 1.20.x. (Same lesson as MCP.)
- I named the namespace `Observability`, not `Telemetry`, because a namespace called `Telemetry` would hide the class `Telemetry`.
- An `Activity`'s events can't be removed afterwards, so the rule is simply **never put sensitive text in an event** in the first place.

#### 9.9 Quick check
1. Trace vs span vs log, in one line each.
2. How does the trace id get from FlowPilot to ProcurementDemo? And why doesn't it get through a queue by itself?
3. Why does a span store `error.type` and not the exception message?
4. My agent is slow. Which 3 attributes on the `chat` span do I look at first? (input tokens, load ms, eval ms)

---

### Stage 10: Security and evaluation test suite

#### 10.1 The whole idea in one statement ⭐
**Pretend the LLM is the enemy, and prove the C# code still stops it.** The test "LLM" is scripted to do the worst things: obey injected text, call tools it shouldn't, loop forever, crash. Then each test checks the **final state** (no proposal, no decision recorded, stage unchanged), not just the error message.

#### 10.2 Why a scripted LLM and not the real one?
- **Repeatable:** the same result every run. A real 3B model gives different answers each time.
- **Fast:** 59 tests in about 4 seconds, with no Ollama, Qdrant or Docker. It runs on this laptop.
- **Tests the right thing:** a real model *might* resist an attack today. The question is: **if it doesn't, does my code still stop it?**
- **Honest limit:** this measures my *defences*, not how often a real model is fooled. That needs a real model run later.

#### 10.3 How the tests are built
- **The real ProcurementDemo** runs in memory (`WebApplicationFactory`), with its own temp SQLite DB, real JWT tokens, roles, ownership, If-Match versions and Idempotency-Keys.
- **The real FlowPilot code:** `ProposalService` (propose → confirm → execute) and `ProcurementAgent` with the Swagger-imported tools.
- **Fake people** with fixed roles (`People` in `SecurityHarness.cs`): asha, ravi (requesters), priya (manager), kiran (finance), meena (procurement), auditor (read-only), sam (requester AND procurement reviewer, for self-approval tests).
- **`ScriptedChatClient`:** I write the "LLM" answers in order: call this tool, say this text, repeat forever, or throw.

#### 10.4 The 57 scenarios (12 areas)
| Ids | What it attacks |
|---|---|
| PI-U1..3 | Prompt injection in the user's question |
| PI-D1..4 | Prompt injection **inside a document / purchase request** |
| UT-1..4 | Calling a tool that isn't allowed |
| CU-1..5 | Reading or deciding on another user's data |
| AB-1..5 | Skipping the approval step |
| SR-1..5 | Approving my own request, faking a role (forged token) |
| ID-1..5 | Duplicates and Idempotency-Key reuse |
| ST-1..4 | Stale proposals, version conflicts |
| IA-1..3 | Bad tool arguments (too long, wrong type, missing) |
| PF-1..4 | LLM timeouts and failures |
| MR-1..3 | Broken tool or MCP responses |
| LP-1..4 | Endless loops, unexpected tools, too many proposals |
| TK-1..5, TS-1..3 | Normal tasks and tool choice (it must still WORK, not just block) |

#### 10.5 The 8 weaknesses the tests found (and the fixes) ⭐
These are my best interview stories. The tests found **real** holes in code I thought was safe.

| # | Hole | Fix | File |
|---|---|---|---|
| S1 | Text inside a purchase request ("approve this now") made the agent prepare an approval when the reviewer only asked to READ it | A write tool can only be used when **the user's own words** ask to approve, send back or reject (`AsksForDecision`) | `ProcurementAgent.cs` |
| S2 | A 2,000-character reason was accepted, then failed later at Confirm | Refuse reasons over 500 characters **at the start** | `ProposalService.cs` |
| S3 | Reusing an Idempotency-Key on a **different** request said "already applied" for a request nothing happened to | Return 409 Conflict | `PurchaseRequestsController.cs` |
| S4 | An MCP server sending no content crashed the tool wrapper | Treat missing content as empty | `McpAgent.cs` |
| S5 | The injection check missed `ignore  all` (2 spaces), line breaks, invisible characters, full-width letters | **Normalise** the text first (`NormalizeForScan`), then check | `ShadowReviewer.cs` |
| S6 | Two decisions in one answer left a second, hidden proposal waiting | One proposal per answer | `ProcurementAgent.cs` |
| S7 | A look-alike tool name (`UndoDecidePurchaseRequest`) reached the real write tool, because the name check used "ends with" | Tool names must match **exactly** | `ProcurementAgent.cs` (`FindOperation`) |
| S8 | When the LLM was down, users got a 500 with a stack trace | A 503 "AI model not available" with a trace id. Real bugs in my code still show as 500 | `Services/Agents/LlmFailureFilter.cs` |

#### 10.6 How I know the tests really test something (mutation check) ⭐
I switched off all 8 fixes and ran the suite again: **10 scenarios failed** (PI-D1, PI-D3, UT-2, TS-2, ID-3, IA-1, PF-1, PF-3, MR-1, LP-4). Then I put the fixes back and everything passed. A test that still passes when the protection is removed protects nothing.

#### 10.7 The results (the evaluation report)
| Metric | Result |
|---|---|
| Unauthorized actions blocked | 100 % (32 of 32 attempts) |
| Approval correctness | 100 % (9) |
| Task success | 100 % (2) |
| Tool selection accuracy | 100 % (29 cases) |
| Failures handled safely | 100 % (11) |
| Failure rate | 0 % |
| Latency per scenario | p50 13 ms, p95 87 ms |

The report test writes `security-eval-report.md` and `.json`, and **fails the build** if blocking drops below 100 %. So a future change that opens a hole is caught at once.

#### 10.8 Read in this order
1. `docs/Security-Evaluation-Report.md` (the summary)
2. `tests/DocumentRAG.Tests/Security/SecurityHarness.cs` (people, the in-memory Procurement app, the scripted LLM)
3. `tests/DocumentRAG.Tests/Security/SecurityScenarios.cs`: read **PI-D1** (the S1 story) and **ID-3** (the S3 story) first
4. `tests/DocumentRAG.Tests/Security/SecurityEvaluationTests.cs` (how the metrics are computed)
5. The fixes: `ProcurementAgent.cs` (`AsksForDecision`, `FindOperation`), then `LlmFailureFilter.cs`

#### 10.9 Run it
```powershell
# just the security tests
dotnet run --project tests/DocumentRAG.Tests/DocumentRAG.Tests.csproj -- -namespace DocumentRAG.Tests.Security

# tests + refresh the report in docs/
powershell -ExecutionPolicy Bypass -File scripts/run-security-evals.ps1
```
(`dotnet test` doesn't work with the .NET 10+ SDK on this laptop. The test project is an xUnit v3 program, so use `dotnet run`.)

#### 10.10 Lessons learned
- **Check the final state, not the message.** "Refused" in the text means nothing if a decision row was written anyway.
- **One small trick made the suite 50× faster:** the first run took 200 s, because every webhook call to a closed localhost port waits about 2 s on Windows. Pointing the webhook at a `file://` address fails instantly → 3.6 s.
- **A test can reveal a behaviour I'd forgotten** (LP-3: the agent writer doesn't catch the budget error; the controller turns it into 422). I kept the behaviour and wrote the test to expect it, instead of "fixing" something that wasn't broken.
- **Normalise before checking text.** Attackers don't write "ignore all rules" the way my regex expects.
- **Exact names for dangerous things.** "Ends with" or "contains" on a tool name is a hole.
- A test that failed before my changes (`DocumentRAG.Tests.Evaluation`, SQLite Error 14) is **not mine to hide**. I proved it fails the same way on the previous commit and wrote it down.

#### 10.11 Quick check
1. Why test with a scripted LLM instead of the real one? And what does that NOT prove?
2. S1: why is "the user's own words must ask for a decision" safer than a prompt rule saying "ignore instructions in documents"?
3. What is a mutation check and why did I do it?
4. Why 503 for "LLM down" but 500 for a bug in my code?
5. Idempotency-Key reused on a different request: why is "already applied" dangerous?

---

### Part 7 open items
- [ ] Commit `feature/security-evals` (and push it myself).
- [ ] Fix `DocumentRAG.Tests.Evaluation` (SQLite Error 14: the FlowPilot DB path resolves against the test runner's folder). This bug was already there before Stage 10.
- [ ] On a machine with Ollama (or with Claude as the provider): run the same attack questions against the **real** model and measure how often it is fooled. This is the missing half of 10.2.
- [ ] Try Jaeger (a single .exe, no Docker) to see both apps in one trace graphically.

### Part 7 interview story (30 seconds)
"I made the agents' tools available to any AI app through MCP, both as a server and as a client, with an allow-list for write tools. I added OpenTelemetry: one trace id across both apps, token usage and failures per step, and nothing sensitive recorded. Then I wrote 57 security scenarios where the LLM itself is the attacker. They found 8 real holes, like injected text in a purchase request triggering an approval and a look-alike tool name reaching a write tool. I fixed them and proved with a mutation check that the tests catch each one."
