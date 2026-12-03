# Stage 7: AI Agents

Branch `feature/ai-agents`. Code in [Services/Agents/](../Services/Agents/), endpoints in [AgentsController.cs](../Controllers/AgentsController.cs), requests in section 10 of [DocumentRAG.http](../DocumentRAG.http).

## What is an agent?

A normal program: **you** write every step.
A chatbot: the LLM answers once.
An **agent**: the LLM **chooses the next step**, your code does it, shows the LLM the result, and they repeat until done.

> The LLM is a smart student locked in a room. It can only talk. Your code is the helper outside who does the work.
> The agent is the two of them working together.

Every agent here is made of the same four parts:

| Part | In the story | In the code |
|---|---|---|
| Brain | The student | [AgentLlm](../Services/Agents/AgentRun.cs) |
| Hands | The helper's tools | [AgentTools](../Services/Agents/AgentTools.cs), run through [AgentToolbox](../Services/Agents/AgentToolbox.cs) |
| Diary | What was done so far | [AgentRun](../Services/Agents/AgentRun.cs): the `steps` in every response |
| Rules | What the student may not do | [AgentGuard](../Services/Agents/AgentGuard.cs), [PassageGrader](../Services/Agents/PassageGrader.cs) |

```mermaid
flowchart LR
    U[You] --> A[Agent]
    A -->|"what next?"| L[LLM]
    L -->|"use this tool"| A
    A --> T[Toolbox: checks, then runs]
    T --> S[search_documents]
    T --> C[calculate]
    T --> D[get_date]
    T --> R["submit_request (needs a person)"]
    A -->|answer| U
    linkStyle default stroke:#ffffff,stroke-width:2px
    linkStyle 0 stroke:#ff4d4d,stroke-width:3px
    linkStyle 1,2,3,4,5,6,7 stroke:#ff79c6,stroke-width:2px
    linkStyle 8 stroke:#50fa7b,stroke-width:3px
```

Red = your request, pink = inside the app, green = the answer.

## The nine topics

Read them in this order. Each one adds **one** idea to the previous one.

### 7.1 Agent fundamentals: choose one tool

`POST /agents/simple`, [SimpleAgent.cs](../Services/Agents/SimpleAgent.cs)

Perceive the question, decide on one tool, act, answer. No loop. Ask `What is 17 * 23?` and it picks `calculate`; ask about mileage and it picks `search_documents`.

### 7.2 ReAct: think, act, look, repeat

`POST /agents/react`, [ReActAgent.cs](../Services/Agents/ReActAgent.cs)

New idea: **a loop**. A question such as "I drove 150 km, how much do I get?" needs two steps:

```
Thought:     I need the mileage policy
Action:      search_documents("mileage reimbursement policy")
Observation: ... INR 12 per kilometre ...
Thought:     multiply by 150
Action:      calculate("150 * 12")
Observation: 150 * 12 = 1800
Answer:      INR 1800
```

### 7.3 Planning: write the to-do list first

`POST /agents/plan`, [PlanningAgent.cs](../Services/Agents/PlanningAgent.cs)

New idea: **think ahead**. ReAct decides one step at a time. This agent writes the whole list, does every item, and re-plans the ones that failed.

### 7.4 Tool calling: the model's built-in way, plus approval

`POST /agents/tools`, [ToolCallingAgent.cs](../Services/Agents/ToolCallingAgent.cs)

New idea: **actions need a person**. "Submit a leave request for next Friday" only creates a *proposal*. See it with `GET /agents/approvals` and decide with `POST /agents/approvals/{id}`. Submitting is simulated: no real HR system is connected.

### 7.5 Memory: remember the user

`POST /agents/chat`, [AgentMemory.cs](../Services/Agents/AgentMemory.cs)

| | Short-term | Long-term |
|---|---|---|
| Holds | This conversation | Facts about you ("works in the Finance team") |
| Stored in | RAM | `App_Data/agent-memory.json` (not in git) |
| After a restart | Gone | Still there |
| When full | Older messages are summarized | Oldest fact is dropped (100 per user) |

`GET /agents/memory/{userId}` shows what is stored, `DELETE` forgets it. "My password is ..." is refused before it reaches the model.

### 7.6 Autonomous workflow: give it a goal and leave

`POST /agents/autonomous`, [AutonomousWorkflow.cs](../Services/Agents/AutonomousWorkflow.cs)

New idea: **nobody is waiting**. You send a goal and get an id back at once. The agent makes a checklist, works through it in the background and reviews what is missing. Watch with `GET /agents/autonomous/{id}`, stop with `DELETE`.

### 7.7 Agentic RAG: check, and try again

`POST /agents/rag`, [AgenticRagAgent.cs](../Services/Agents/AgenticRagAgent.cs)

```mermaid
flowchart TD
    Q([question]) --> R{company question?}
    R -->|no| G[general answer]
    R -->|yes| S[search]
    S --> K{do the passages answer it?}
    K -->|"no, under 2 rewrites"| W[reword the query]
    W --> S
    K -->|"no, out of tries"| N[not found]
    K -->|yes| A[write the answer]
    A --> C{is the answer in the passages?}
    C -->|yes| E([done])
    C -->|no| N
    linkStyle default stroke:#ffffff,stroke-width:2px
    linkStyle 4,5 stroke:#ffb86c,stroke-width:3px
```

Orange is the retry loop. It is the LangGraph flowchart written in plain C#.

### 7.8 Multi-agent: a team

`POST /agents/team`, [MultiAgentTeam.cs](../Services/Agents/MultiAgentTeam.cs)

New idea: **several small agents, one job each**. They all use the same LLM; only the instructions differ.

```mermaid
flowchart LR
    Q([question]) --> S[Supervisor]
    S --> H[HR]
    S --> I[IT security]
    S --> T[Travel]
    H --> W[Writer]
    I --> W
    T --> W
    W --> C[Critic]
    C -->|approved| A([answer])
    C -->|rejected| F([specialists' reports])
    linkStyle default stroke:#ffffff,stroke-width:2px
```

When only one specialist has something to say, the writer and critic are skipped.

### 7.9 Microsoft Agent Framework: the ready-made version

`POST /agents/framework` and `/agents/framework/workflow`, [AgentFrameworkService.cs](../Services/Agents/AgentFrameworkService.cs)

Microsoft's successor to Semantic Kernel agents and AutoGen. What we built by hand comes in the box:

| Built by hand | Agent Framework |
|---|---|
| Loop in 7.2 and 7.4 | `ChatClientAgent` runs it inside `RunAsync` |
| Tools | `AIFunction` (the same ones) |
| Short-term memory in 7.5 | `AgentSession`, can be saved as JSON |
| Team in 7.8 | `AgentWorkflowBuilder.BuildSequential([writer, editor])` |

```csharp
AIAgent agent = new ChatClientAgent(chat, Instructions, "PolicyAgent", tools: [...]);
var session = await agent.CreateSessionAsync();
var reply = await agent.RunAsync("How much is that for 150 km?", session);
```

Our tools are wrapped in `GuardedFunction`, so calls made by the framework go through the same checks.

## The safety rules

A 3B model makes mistakes constantly. These rules are **code**, so it cannot talk its way around them.

| Rule | Why |
|---|---|
| No facts found: the model is not asked to answer | It would invent one |
| A number that no tool returned blocks the answer | It once "knew" a mileage rate of $0.50 |
| `calculate` refuses numbers from nowhere | It tried `150 * 0.006` |
| Doubtful passages: the model must quote its proof, and code checks the quote exists | "Dress code" matches unrelated text |
| `submit_request` is hidden unless the user clearly asked for an action | Asking is not ordering |
| No tool can approve | Only a person can |
| Limits on steps, LLM calls, time and queue length | Loops can run forever |

Settings are in the `Agents` section of [appsettings.json](../appsettings.json).

## What was tested

Real run with `llama3.2:3b`, GTX 1650 4 GB, all services on:

| Agent | Question | Result | LLM calls | Time |
|---|---|---|---|---|
| simple | mileage rate | ✅ INR 12 | 3 | 45 s |
| simple | dress code | ✅ not found | 4 | 66 s |
| react | 150 km by car | ✅ INR 1800 | 6 | 74 s |
| plan | password length + trip notice | ✅ 14 characters, 14 days | 4 | 57 s |
| plan | 150 km by car | ✅ 1800 | 4 | 68 s |
| tools | 150 km by car | ✅ INR 1800 | 6 | 92 s |
| tools | submit a leave request | ✅ waits for approval | 1 | 3 s |
| chat | "What team am I in?" after a restart | ✅ Finance | 2 | 26 s |
| autonomous | prepare an international trip | ⚠️ 3 of 4 tasks answered, 1 not found | 8 | 117 s |
| rag | mileage rate | ✅ INR 12 | 3 | 35 s |
| rag | Is 2FA required? | ✅ MFA is mandatory | 4 | 34 s |
| rag | dress code | ✅ not found | 7 | 83 s |
| rag | capital of France | ✅ Paris | 2 | 4 s |
| team | password length + trip notice | ✅ both (critic rejected the draft, reports used) | 6 | 67 s |
| framework | mileage, then "for 150 km?" | ✅ INR 12, INR 1800 | 2 + 2 | 35 s |
| framework/workflow | mileage rate | ✅ INR 12 | 3 | 36 s |

One run each on a small model: expect some variation. Unit tests with a scripted LLM ([AgentTests.cs](../tests/DocumentRAG.Tests/Unit/AgentTests.cs)) check the rules without Ollama.

## Known limits

- **Slow.** Most of the time is Ollama swapping models, not thinking. With `OLLAMA_MAX_LOADED_MODELS=1` every search unloads the chat model, and loading it again took 10 to 23 s.
- **Citations are often missing.** The model copies section numbers such as `[8]`; citations of sources that don't exist are removed. Use the `sources` list.
- **The grader is lenient.** It sometimes accepts an unrelated sentence. The answer step then still says "not found".
- **The number check does not read words.** "fourteen" or an invented name is not caught.
- **No login.** `userId` is whatever the caller sends, and anyone can approve. Add authentication before real use.
- Approvals, runs, sessions and short-term memory are in RAM and vanish on restart.

## How it relates to the earlier topics

| | Who decides the next step? |
|---|---|
| C# pipeline (`/documents/search`) | Your code, always the same |
| Semantic Kernel (`/sk/ask`) | The LLM |
| LangChain | A fixed recipe |
| LangGraph, 7.7 | A flowchart with checks |
| 7.1 to 7.6 | The LLM, inside limits set by your code |
| 7.8 | A supervisor LLM hands out the work |
| 7.9 | The LLM, with the loop run by a framework |
