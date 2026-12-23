# Stage 9: Observability with OpenTelemetry

Branch `feature/observability` (from `feature/mcp`). Code in [Services/Observability/](../Services/Observability/), the ProcurementDemo side in [ProcurementTelemetry.cs](../ProcurementDemo/Services/ProcurementTelemetry.cs), tests in [TelemetryTests.cs](../tests/DocumentRAG.Tests/Unit/TelemetryTests.cs), requests in section 12 of [DocumentRAG.http](../DocumentRAG.http).

## 1. Why observability?

An agent request can take 20 seconds and fail in ten different places: the LLM, a tool, the Procurement app, the approval step. Logs on their own tell you *that* something failed. Observability tells you **where, how long, how often, and for which request**.

**OpenTelemetry (OTel)** is the vendor-neutral standard for this. You instrument the code once, and you can send the data to any backend (Jaeger, Grafana, Aspire Dashboard, Azure Monitor, Datadog...) by changing configuration.

## 2. The five words

| Term | What it is | Example here |
|---|---|---|
| **Trace** | The whole story of ONE request, across every service it touched. Identified by a 32-hex **trace id**. | "Ask FlowPilot to approve request 7" |
| **Span** | One timed step inside a trace: name, start, duration, status, attributes, parent. In .NET a span is an `Activity`. | `chat llama3.2:3b` 1840 ms |
| **Event** | A moment *inside* a span, with a timestamp but no duration. | `agent.budget_exceeded`, `approval.claimed` |
| **Metric** | A number aggregated over many requests: counters and histograms. Cheap, kept forever, good for dashboards and alerts. | `llm.tokens`, `tool.calls{outcome=error}` |
| **Log** | A text line. With OTel, every log line carries the trace id and span id it was written in. | "Ollama llama3.2:3b: load 0 ms, prompt 812 tok..." |

A rule of thumb: **metrics tell you something is wrong** (error rate went up), **traces tell you where** (the `tool GetPurchaseRequest` span is failing with 403), and **logs tell you why** (the line inside that span).

```mermaid
flowchart LR
    subgraph Trace["Trace c879... (one request)"]
        A["span: POST /agents/tools"] --> B["span: agent.run ToolCallingAgent"]
        B --> C["span: chat llama3.2:3b<br/>tokens in/out"]
        B --> D["span: tool search_documents"]
        B -.event.-> E(("agent.guard_blocked"))
    end
    C --> M[("metrics:<br/>llm.requests, llm.tokens")]
    D --> M
    C --> L["logs with trace id"]
    linkStyle default stroke:#ffffff,stroke-width:2px
```

## 3. Architecture

```mermaid
flowchart LR
    subgraph DocumentRAG["DocumentRAG + FlowPilot (service.name=DocumentRAG)"]
        code["Our code<br/>ActivitySource 'DocumentRAG'<br/>Meter 'DocumentRAG'"]
        libs["Libraries<br/>ASP.NET Core, HttpClient,<br/>M.E.AI gen_ai, MCP SDK, SK"]
        sdk["OpenTelemetry SDK"]
        p1["SensitiveDataProcessor<br/>SensitiveLogProcessor"]
        mem["In-memory store<br/>GET /telemetry/*"]
        con["Console exporter"]
        code --> sdk
        libs --> sdk
        sdk --> p1
        p1 --> mem
        p1 --> con
    end
    subgraph Proc["ProcurementDemo (service.name=ProcurementDemo)"]
        psdk["OpenTelemetry SDK<br/>ASP.NET Core, HttpClient,<br/>'procurement.decide' span"]
    end
    DocumentRAG -- "HTTP + traceparent header" --> Proc
    Proc -- "webhook + traceparent" --> DocumentRAG
    p1 -. "OTLP (optional)" .-> backend[("Jaeger / Aspire Dashboard /<br/>Grafana / Azure Monitor")]
    psdk -. "OTLP (optional)" .-> backend
    linkStyle default stroke:#ffffff,stroke-width:2px
```

## 4. What is traced

| Span | Where | Attributes (never content) |
|---|---|---|
| `POST /flowpilot/ask`, every HTTP request | ASP.NET Core instrumentation | route, status code, `error.type` |
| `agent.run <Agent>` | [AgentRun.StartSpan](../Services/Agents/AgentRun.cs), first line of each of the 13 agents | `agent.outcome` (answered, not_found, budget_exceeded, error), `agent.llm_calls`, `agent.steps`; events `agent.budget_exceeded`, `agent.guard_blocked` |
| `chat <model>` (Ollama, Claude) | [OllamaChatService](../Services/OllamaChatService.cs), [ClaudeChatService](../Services/ClaudeChatService.cs) | `gen_ai.provider.name`, `gen_ai.request.model`, `gen_ai.usage.input_tokens/output_tokens`, Ollama load/prompt/eval ms |
| `chat <model>` (agents' chat client) | Microsoft.Extensions.AI `UseOpenTelemetry()` in [AgentServiceRegistration](../Services/Agents/AgentServiceRegistration.cs), `EnableSensitiveData = false` | the same gen_ai attributes, plus temperature and max tokens |
| `tool <name>` | [AgentToolbox](../Services/Agents/AgentToolbox.cs) (local), [McpTracedFunction](../Services/Mcp/McpAgent.cs) (MCP), [ProcurementAgent](../Services/FlowPilot/ProcurementAgent.cs) (Swagger tools) | `tool.source`, `tool.outcome` (ok, empty, error), `tool.result_length`, `mcp.server` |
| `tools/list`, `tools/call` | MCP SDK's own spans | method, tool name |
| `approval.propose / confirm / cancel / decide` | [ProposalService](../Services/FlowPilot/ProposalService.cs), [ApprovalStore](../Services/Agents/ApprovalStore.cs) | `approval.id`, `approval.decision` (type only), `approval.status`, `approval.retry`; events `approval.claimed`, `approval.lost_race` |
| `shadow.review` | [ShadowWorker](../Services/FlowPilot/ShadowService.cs) | a **link** to the webhook trace that queued it |
| `procurement.decide` | ProcurementDemo [PurchaseRequestsController](../ProcurementDemo/Controllers/PurchaseRequestsController.cs) | stage, decision type, `procurement.outcome` (applied, replayed, conflict, forbidden...) |
| HTTP calls out (Ollama, Qdrant, Procurement, MCP) | HttpClient instrumentation | method, server, path, `error.type`; query strings removed |

**Failures, retries, exceptions:**
- A failed span has status `Error` and an `error.type` attribute, the exception TYPE only.
- Retries show up as repeated child spans. The OpenAI client retried 4 times in the sample below.
- An approval confirmed again after a failed attempt gets `approval.retry=true` and counts in `operation.retries`.
- An idempotent replay in ProcurementDemo gets `procurement.outcome=replayed`.

## 5. Metrics

| Metric | Type | Tags | Answers |
|---|---|---|---|
| `agent.runs` | counter | agent, outcome | Which agent fails or gives up most? |
| `agent.run.duration` | histogram (ms) | agent, outcome | How slow is each agent (p50/p95)? |
| `agent.llm_calls` | histogram | agent | How many LLM calls does an agent need? |
| `llm.requests`, `llm.request.duration` | counter, histogram | provider, model, outcome | Is the model slow or failing? |
| `llm.tokens` | counter | provider, model, type (input/output) | Token usage: the main cost driver |
| `tool.calls`, `tool.duration` | counter, histogram | tool, source, outcome | Which tool is slow or failing? |
| `approval.events` | counter | operation, status | How many proposals go Stale, Refused or Failed? |
| `operation.retries` | counter | operation | How often do confirmations need a retry? |
| `procurement.decisions` | counter (ProcurementDemo) | stage, decision, outcome | Workflow outcomes on the app side |
| `http.server.request.duration`, `http.client.request.duration` | histograms | route, status | Standard HTTP latency, in both apps |

Tag values are always from a **fixed list**: a tool name the model invented becomes `unknown`, and a decision other than Approve, SendBack or Reject becomes `other`. Free text as a tag value would create unlimited metric series, which is the classic "cardinality explosion".

## 6. Distributed tracing, step by step

How one trace id ends up in both apps when a manager confirms an approval:

```mermaid
sequenceDiagram
    participant U as Manager (browser)
    participant F as FlowPilot (DocumentRAG)
    participant P as ProcurementDemo
    U->>F: POST /flowpilot/proposals/ab12/confirm
    Note over F: ASP.NET Core starts span A<br/>trace id = 4bf9... (new)
    F->>F: span B "approval.confirm" (child of A)
    F->>P: POST /api/purchase-requests/7/decisions<br/>traceparent: 00-4bf9...-{span C id}-01
    Note over P: reads traceparent → span D has<br/>the SAME trace id, parent = C
    P->>P: span E "procurement.decide" (outcome=applied)
    P->>F: POST /flowpilot/events (webhook)<br/>traceparent: 00-4bf9...-{span F id}-01
    Note over F: webhook span G: same trace again.<br/>The work is queued, carrying the context.
    F->>F: later: NEW trace "shadow.review"<br/>with a LINK to 4bf9...
    F-->>U: 200 + X-Trace-Id: 4bf9...
```

- **`traceparent`** is the W3C standard header: `00-<trace id>-<parent span id>-<flags>`. .NET's HttpClient adds it automatically whenever a span is active, and ASP.NET Core reads it automatically. This is what makes the trace "distributed".
- **Queues break the automatic flow.** `Activity.Current` travels through `await`, not through a `Channel`. So [ShadowQueue](../Services/FlowPilot/ShadowService.cs) stores the `ActivityContext` with each item, and the worker starts a new trace with a **span link** back to it. It's a link, not a parent, because the webhook request finished long before the background review.
- **`X-Trace-Id`** response header (both apps): a user who reports "it failed" sends this id, and support finds the whole story with it.

## 7. Viewing traces

### 7.1 No install: the in-app viewer (Development)

Run the app (`dotnet run --launch-profile http`), make some requests, then:

| Request | Shows |
|---|---|
| `GET /telemetry/traces` | Recent traces: root span, duration, span count, errors, slowest child |
| `GET /telemetry/traces/{traceId}/tree` | A text waterfall of one trace |
| `GET /telemetry/traces/{traceId}` | Every span with attributes and events, plus the trace's log lines |
| `GET /telemetry/slow?name=chat` | The slowest LLM calls (`name=tool` for tools, `name=agent.run` for runs) |
| `GET /telemetry/errors` | Failed spans, newest first, with trace ids |
| `GET /telemetry/metrics` | Current metric values (refreshed every 5 s) |

The viewer is turned off outside Development, because traces reveal who asked which agent and when.

### 7.2 Console

Set `"Telemetry": { "Console": { "Traces": true } }` (in both apps' appsettings) and every finished span is printed to the console. This is verbose, so use it while learning. In ProcurementDemo it's the quickest way to see the **same trace id** that FlowPilot shows.

### 7.3 A real backend (on a machine where installing is allowed)

Both apps send OTLP when `Telemetry:OtlpEndpoint` is set:

- **Jaeger** (single binary, no Docker): download `jaeger` for Windows from jaegertracing.io and run it. Set `"OtlpEndpoint": "http://localhost:4317"` in both apps, then open http://localhost:16686. Both services show up in one trace.
- **.NET Aspire Dashboard** (Docker): `docker run --rm -p 18888:18888 -p 4317:18889 mcr.microsoft.com/dotnet/aspire-dashboard`, then open http://localhost:18888. It shows traces, metrics and structured logs, and understands the gen_ai attributes.
- **Production:** an OpenTelemetry Collector, then Grafana Tempo/Prometheus/Loki, Azure Monitor, Datadog and so on. Only configuration changes; the code stays the same.

## 8. Sample traces (captured from this app)

These were captured on a machine **without Ollama**, so they also show what failures look like.

**A. A failed LLM call with retries** (`POST /agents/tools`, then `GET /telemetry/traces/c879.../tree`):

```text
└─ POST agents/tools  16232 ms (at +0 ms)  ERROR  [http.response.status_code=500]
   └─ agent.run ToolCallingAgent  16212 ms (at +5 ms)  ERROR  [agent.outcome=error]
      └─ chat llama3.2:3b  16212 ms (at +5 ms)  ERROR
         ├─ POST  4031 ms (at +5 ms)  ERROR
         ├─ POST  4063 ms (at +4037 ms)  ERROR
         ├─ POST  4052 ms (at +8101 ms)  ERROR
         └─ POST  4062 ms (at +12153 ms)  ERROR
```

Attributes on the `chat` span: `gen_ai.provider.name=openai`, `gen_ai.request.model=llama3.2:3b`, `server.port=11434`, `error.type=System.AggregateException`. The four `POST` children carry `error.type=connection_error`. No prompt text appears anywhere.

**B. An MCP call** (`POST /mcp` `tools/list`):

```text
└─ POST /mcp/  130 ms (at +0 ms)  [http.response.status_code=200]
   └─ tools/list  24 ms (at +103 ms)
```

**C. An approval decision on an unknown id:**

```text
└─ POST agents/approvals/{id}  13 ms (at +0 ms)  [http.response.status_code=404]
   └─ approval.decide  0 ms (at +12 ms)  [approval.status=NotFound]
```

**D. What a successful FlowPilot approval looks like** (structure; needs Ollama + ProcurementDemo running):

```text
└─ POST flowpilot/ask                                  service=DocumentRAG
   └─ agent.run ProcurementAgent  [agent.outcome=answered]
      ├─ chat llama3.2:3b  [gen_ai.usage.input_tokens=812, gen_ai.usage.output_tokens=46]
      ├─ tool GetPurchaseRequest  [tool.outcome=ok]
      │  └─ GET                                         (traceparent →)
      │     └─ GET api/purchase-requests/{id}          service=ProcurementDemo
      ├─ chat llama3.2:3b  [...]
      └─ tool DecidePurchaseRequest  [tool.outcome=ok]
         └─ approval.propose  [approval.status=Pending, approval.decision=Approve]
            └─ GET → GET api/purchase-requests/{id}    service=ProcurementDemo
```

## 9. How to find a slow LLM call

1. `GET /telemetry/slow?name=chat&top=5` lists the slowest LLM spans, each with its `traceId`.
2. Open `GET /telemetry/traces/{traceId}/tree` and see which agent and which step made the call.
3. Read the `chat` span's attributes:
   - Large `gen_ai.usage.input_tokens`: the prompt is too big (too much context). Reduce `MaxContextWords` or the number of passages.
   - Large `ollama.load_ms`: the model was loading (a cold start). `KeepAlive` and the warm-up service exist for this.
   - Large `ollama.eval_ms` with many output tokens: the answer is long. Lower `MaxTokens`.
   - Many child `POST` spans: the client is retrying a failing server.
4. Over time, look at `llm.request.duration` per model: a p95 that keeps growing means the machine is overloaded.

## 10. How to find a failed tool call

1. `GET /telemetry/errors` lists failed spans; look for `tool <name>` entries.
2. Open the trace tree. The parent `agent.run` shows whether the agent recovered (`agent.outcome=answered`) or not.
3. A child HTTP span with `http.response.status_code=403` means the user may not do this, which is by design. A `connection_error` means the app or service is down.
4. `GET /telemetry/metrics` and look at `tool.calls{tool.outcome=error}` per tool. A tool whose error count rises suddenly is broken or was changed.

## 11. Security: what is never recorded

| Never in telemetry | How it's enforced |
|---|---|
| Prompts, answers, document text | Our spans record only counts and lengths. M.E.AI `EnableSensitiveData=false`. SK's "sensitive" switch is not set. The processor removes `gen_ai.input.messages` and similar attributes. |
| Tool arguments and results | Only `tool.result_length` and the outcome. |
| JWTs, API keys, passwords, the events key, Idempotency-Key | No headers are recorded. [SensitiveDataProcessor](../Services/Observability/SensitiveDataProcessor.cs) removes attributes with secret-sounding names and replaces any JWT-shaped or `Bearer ...` value. |
| URL query strings | Removed by the processor (and redacted by the instrumentations by default). |
| Exception messages | `RecordException = false`. Our `RecordError` stores only the type. Library status descriptions are replaced with "see error.type". |
| Business data (reasons, titles, amounts) | Only ids, stage, decision **type** and outcome. |
| Log values | [SensitiveLogProcessor](../Services/Observability/SensitiveLogProcessor.cs): exported logs keep the template and numbers, never text values. |

The tests check all of this with a fake JWT and a "CONFIDENTIAL" marker that must never appear in any recorded span.

## 12. New classes, settings and packages

| File | What it does |
|---|---|
| [Telemetry.cs](../Services/Observability/Telemetry.cs) | The ActivitySource and Meter, every metric, attribute names, and the `AgentSpan`, `LlmCallScope` and `ToolCallScope` helpers |
| [TelemetryRegistration.cs](../Services/Observability/TelemetryRegistration.cs) | OpenTelemetry setup: resource, sampler, sources, instrumentations, processors, exporters; the `X-Trace-Id` middleware |
| [SensitiveDataProcessor.cs](../Services/Observability/SensitiveDataProcessor.cs) | Cleans every span before export |
| [SensitiveLogProcessor.cs](../Services/Observability/SensitiveLogProcessor.cs) | Cleans every exported log record |
| [InMemoryTelemetryStore.cs](../Services/Observability/InMemoryTelemetryStore.cs) | The viewer's memory, plus the span, log and metric exporters that fill it |
| [TelemetryController.cs](../Controllers/TelemetryController.cs) | `GET /telemetry/*` (Development only) |
| [TelemetryOptions.cs](../Models/Options/TelemetryOptions.cs) | The `Telemetry` settings section |
| [ProcurementTelemetry.cs](../ProcurementDemo/Services/ProcurementTelemetry.cs) | ProcurementDemo's setup, the `procurement.decide` span and its metric |

Changed: `AgentRun` (span, outcome, events), the 13 agents (one `StartSpan` line each), `AgentToolbox`, `AgentChatClient`, `AgentServiceRegistration`, the Ollama and Claude services, `ProposalService`, `ApprovalStore`, `ShadowQueue`/`ShadowWorker`, `McpAgent`, `ProcurementAgent`, and both `Program.cs` files.

```json
"Telemetry": {
  "Enabled": true,
  "ServiceName": "DocumentRAG",
  "SamplingRatio": 1.0,            // 0.1 = keep 1 trace in 10; children follow the parent's decision
  "Console": { "Traces": false, "Metrics": false },
  "OtlpEndpoint": "",              // e.g. http://localhost:4317 for Jaeger / Aspire Dashboard
  "InMemory": { "Enabled": true, "MaxTraces": 200 }
}
```

Packages (both apps), version 1.20.x because 1.21 and later dropped net9.0:

| Package | Why |
|---|---|
| `OpenTelemetry.Extensions.Hosting` | `AddOpenTelemetry()` and the SDK |
| `OpenTelemetry.Instrumentation.AspNetCore` | A span and metrics for every incoming request; reads `traceparent` |
| `OpenTelemetry.Instrumentation.Http` | A span and metrics for every outgoing HttpClient call |
| `OpenTelemetry.Exporter.Console` | Spans printed to the console |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol` | OTLP export to any backend |

## 13. Interview questions

1. **What is the difference between a trace, a span and a log?**
   A trace is one request end to end. A span is one timed step in it, with a parent. A log is a line of text; with OTel it carries the trace and span id, so logs can be grouped per request.
2. **How does a trace id get from one service to another?**
   Through the W3C `traceparent` header (`00-traceid-spanid-flags`). The HTTP client injects it, and the server reads it and continues the trace. For queues and messages you carry the context yourself, in a message header or alongside the item.
3. **Span link vs parent: when do you use a link?**
   When work is caused by a request but runs separately and later, for example background jobs, batches, or one message triggering many things. A parent would make the original trace appear to last for minutes.
4. **What is sampling, and why parent-based?**
   Keeping only some traces to save cost. Parent-based means a service follows the caller's decision, so a trace is never half-recorded across services.
5. **Why not record prompts in traces? They would help debugging.**
   Prompts contain user questions and document text, which is personal and confidential data. Telemetry backends usually have wider access and longer retention than the app's database. Record sizes and token counts; reproduce content issues in a safe environment.
6. **What is high cardinality, and why does it matter for metrics?**
   Each distinct combination of tag values is a separate time series. A user id or free text as a tag means millions of series, which brings cost explosions and slow queries. Put such values on spans, not on metric tags.
7. **How do you find a slow LLM call?**
   Find the slowest `chat` spans, open the trace, and check input tokens (prompt size), load time (cold start), output tokens and retries. Watch the p95 of `llm.request.duration` per model.
8. **What's in a span's status, and when is it an error?**
   Unset, Ok or Error. Here a tool returning "Error:" is an error. A proposal refused by the business rules (Stale, Refused) is not an error: it's the system working as designed. An unknown outcome (Failed) is.
9. **Why are `Activity.Current` and `async` important?**
   `Activity.Current` is an `AsyncLocal`: it flows into awaited calls but not back out to callers, and not through queues. That's why spans are started inside the agent's own async method, and why the shadow queue carries the context explicitly.
10. **What does the OpenTelemetry Collector add in production?**
    It sits between apps and backends: batching, retries, sampling decisions (tail sampling: keep all error traces), scrubbing sensitive data centrally, and switching backends without redeploying apps.
11. **Metrics vs traces for alerting?**
    Alert on metrics: they're cheap, complete and aggregated (error rate, p95 latency). Use traces to investigate after the alert fires.
12. **How did you test the telemetry?**
    With an in-process `ActivityListener` and `MeterListener` (no backend). Each test filters spans by its own trace id. Assertions cover parent/child links, outcomes, token counts, `traceparent` propagation, and that a fake JWT and secret text never appear.
