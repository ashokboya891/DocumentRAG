# langgraph-service: LangChain and LangGraph over DocumentRAG's index

A Python FastAPI service (port **8001**) that answers questions from the **same Qdrant collection** the .NET app fills, using the **same Ollama models**. It exists to learn lesson 6.8 (LangChain) and lesson 6.9 (LangGraph) and compare them with the C# pipeline and Semantic Kernel.

```
DocumentRAG (.NET, :5017) ──ingests PDFs──> Qdrant "documents" <──reads── langgraph-service (:8001)
                                                                          ├─ /lc/ask  LangChain LCEL chain
Ollama: llama3.2:3b + all-minilm  <───────────────────────────────────────┤─ /lg/ask  LangGraph agentic RAG
Cross-Encoder (:8000)  <──────────── reranking (optional) ────────────────┘
```

## Run

```powershell
cd "C:\Agentic AI\agents\DocumentRAG\langgraph-service"
python -m venv venv                      # first time only
.\venv\Scripts\Activate.ps1
pip install -r requirements.txt          # first time only
python -m uvicorn app.main:app --host 127.0.0.1 --port 8001
```

Needs Qdrant, Ollama and (optionally) the Cross-Encoder running. Documents are uploaded through the .NET app (`/documents/upload`); this service only reads them.

## Endpoints

| Endpoint | What it shows |
|---|---|
| `GET /health` | Qdrant and Ollama reachable |
| `POST /lc/retrieve` `{"question": "..."}` | The retriever alone (vector search + Cross-Encoder) |
| `POST /lc/ask` | **LangChain**: fixed chain `retriever → prompt → llm → parser` |
| `POST /lg/ask` | **LangGraph**: route → retrieve → grade → (rewrite + retry) → generate → grounding check |
| `GET /lg/graph` | The compiled graph as Mermaid (paste into https://mermaid.live) |

## Files

| File | Concept |
|---|---|
| `app/retriever.py` | Custom `BaseRetriever` (LangChain's extension point for your own search) |
| `app/prompts.py` | `ChatPromptTemplate`s |
| `app/chain.py` | LCEL chain: `RunnableParallel`, `RunnablePassthrough`, `.assign`, `\|` |
| `app/graph.py` | `StateGraph`, state with reducers, nodes, conditional edges, cycle, structured output |
| `app/main.py` | FastAPI host, builds everything once at startup |

## Settings (environment variables)

`QDRANT_URL`, `QDRANT_COLLECTION`, `OLLAMA_URL`, `CHAT_MODEL`, `EMBEDDING_MODEL`, `CROSS_ENCODER_URL` (empty = no rerank), `CANDIDATE_K` (10), `TOP_K` (3), `MAX_REWRITES` (2).
