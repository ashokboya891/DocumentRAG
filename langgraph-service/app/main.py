"""FastAPI host for the LangChain chain (/lc/ask) and the LangGraph agent (/lg/ask).

Run (from langgraph-service/):
    .\\venv\\Scripts\\Activate.ps1
    python -m uvicorn app.main:app --host 127.0.0.1 --port 8001
"""

import logging
import time
from contextlib import asynccontextmanager

import httpx
from fastapi import FastAPI
from fastapi.responses import PlainTextResponse
from langchain_ollama import ChatOllama, OllamaEmbeddings
from pydantic import BaseModel, Field
from qdrant_client import QdrantClient

from .chain import build_rag_chain
from .config import settings
from .graph import build_rag_graph
from .retriever import QdrantPolicyRetriever, sources

logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(name)s: %(message)s")

components: dict = {}


@asynccontextmanager
async def lifespan(app: FastAPI):
    # Built once at startup: the LangChain building blocks...
    llm = ChatOllama(model=settings.chat_model, base_url=settings.ollama_url,
                     temperature=0, keep_alive=settings.keep_alive, num_predict=400)
    embeddings = OllamaEmbeddings(model=settings.embedding_model, base_url=settings.ollama_url)
    retriever = QdrantPolicyRetriever(
        client=QdrantClient(url=settings.qdrant_url),
        embeddings=embeddings,
        collection=settings.collection,
        candidate_k=settings.candidate_k,
        top_k=settings.top_k,
        cross_encoder_url=settings.cross_encoder_url,
    )

    # ...composed two ways.
    components["retriever"] = retriever
    components["chain"] = build_rag_chain(retriever, llm)
    components["graph"] = build_rag_graph(retriever, llm, settings.max_rewrites)
    yield
    components.clear()


app = FastAPI(title="DocumentRAG LangChain / LangGraph service", lifespan=lifespan)


class AskRequest(BaseModel):
    question: str = Field(min_length=1)


@app.get("/health")
def health():
    checks = {}
    for name, url in {"qdrant": f"{settings.qdrant_url}/readyz",
                      "ollama": f"{settings.ollama_url}/api/tags"}.items():
        try:
            checks[name] = httpx.get(url, timeout=5).status_code == 200
        except httpx.HTTPError:
            checks[name] = False
    return {"status": "Healthy" if all(checks.values()) else "Unhealthy", "checks": checks,
            "chat_model": settings.chat_model, "embedding_model": settings.embedding_model}


@app.post("/lc/retrieve")
def retrieve(request: AskRequest):
    """Just the retriever (a Runnable on its own)."""
    documents = components["retriever"].invoke(request.question)
    return {"question": request.question, "sources": sources(documents),
            "passages": [d.page_content for d in documents]}


@app.post("/lc/ask")
def lc_ask(request: AskRequest):
    """6.8: LangChain LCEL chain. Always one retrieval, always one answer."""
    start = time.perf_counter()
    result = components["chain"].invoke(request.question)
    return {
        "question": request.question,
        "answer": result["answer"].strip(),
        "approach": "LangChain LCEL chain (retriever | prompt | llm | parser)",
        "sources": sources(result["documents"]),
        "elapsed_ms": round((time.perf_counter() - start) * 1000, 1),
    }


@app.post("/lg/ask")
def lg_ask(request: AskRequest):
    """6.9: LangGraph agentic RAG. Route, grade, rewrite/retry, grounding check."""
    start = time.perf_counter()
    state = components["graph"].invoke({"question": request.question, "steps": [],
                                        "search_queries": [], "timings": []})
    return {
        "question": request.question,
        "answer": state.get("answer", ""),
        "approach": "LangGraph state graph",
        "route": state.get("route"),
        "path": " -> ".join(state.get("steps", [])),
        "search_queries": state.get("search_queries", []),
        "rewrites": state.get("rewrites", 0),
        "grounded": state.get("grounded"),
        "sources": sources(state.get("relevant", [])),
        "timings": state.get("timings", []),
        "elapsed_ms": round((time.perf_counter() - start) * 1000, 1),
    }


@app.get("/lg/graph", response_class=PlainTextResponse)
def lg_graph():
    """The compiled graph as Mermaid. Paste it into https://mermaid.live to see it."""
    return components["graph"].get_graph().draw_mermaid()
