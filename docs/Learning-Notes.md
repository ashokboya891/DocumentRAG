# My AI Learning Notes

One hour a day. One idea at a time. Read this before each session.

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
| 6 | Tools | The LLM *asks*, our C# code *does* | **Next** |
| 7 | Agents | The LLM *chooses* which tool to use, maybe in a loop | To do |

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

## Part 3: Quick revision (read before sleep)

1. An LLM guesses the next word. It has no memory, is bad at maths, doesn't know my data, and can't act.
2. A prompt is a system message (rules) plus a user message (question).
3. Calling the LLM is an HTTP POST to `/api/chat`. Temperature is set low for correct answers.
4. An embedding is text turned into 384 numbers, where similar meaning gives similar numbers. Qdrant finds the closest chunks.
5. RAG means Retrieve chunks, Augment (paste them into the prompt), Generate (the LLM answers).
6. *(Next)* Tools: the LLM asks, C# does.
7. *(Next)* Agents: the LLM chooses tools, in a loop.

## Part 4: Open questions for later

- Lesson 5: look again at line 93 → `messages` → the user message, and see "Sources… Question…" with my own eyes.
