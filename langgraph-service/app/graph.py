"""Lesson 6.9 — LangGraph: agentic RAG as a STATE GRAPH.

                     ┌─────────── general ──────────> general_answer ──> END
    START ─> route ──┤
                     └─ documents ─> retrieve ─> grade ──relevant──> generate ─> check_grounded ──yes──> END
                                        ▲          │                                  │
                                        │      none relevant                       no │
                                        │          ▼                                  ▼
                                        └──── rewrite (≤ MAX_REWRITES)          not_found ──> END
                                                   │ out of retries
                                                   └────────────> not_found

- STATE: a TypedDict every node reads; a node returns only the keys it changes.
- NODES: plain functions (state -> partial update).
- CONDITIONAL EDGES: functions that read the state and return the next node's name.
- CYCLE: rewrite -> retrieve is a loop, which a straight LangChain chain can't express.

The "grade" node is what the Semantic Kernel agent (/sk/ask) lacked: it hallucinated a
dress code from unrelated passages. Here irrelevant passages are dropped before generation.
"""

import logging
import operator
import time
from typing import Annotated, Literal, TypedDict

from langchain_core.documents import Document
from langchain_core.language_models import BaseChatModel
from langchain_core.output_parsers import StrOutputParser
from langchain_core.retrievers import BaseRetriever
from langgraph.graph import END, START, StateGraph
from pydantic import BaseModel, Field

from .config import NOT_FOUND
from .prompts import ANSWER_PROMPT, GENERAL_PROMPT, GRADE_PROMPT, GROUNDED_PROMPT, REWRITE_PROMPT, ROUTE_PROMPT
from .retriever import format_documents

log = logging.getLogger(__name__)


# ---------------------------------------------------------------- structured outputs
class Route(BaseModel):
    route: Literal["documents", "general"] = Field(description="Where the question should go")


class Grade(BaseModel):
    # Field order matters: the model writes `evidence` first, then decides `relevant`.
    evidence: str = Field(description="The sentence from the passage that answers the question, or 'none'")
    relevant: bool = Field(description="true if that sentence helps answer the question")


class Grounded(BaseModel):
    grounded: bool = Field(description="Is every fact in the answer supported by the sources?")


# ---------------------------------------------------------------- state
class RagState(TypedDict, total=False):
    question: str
    route: str
    search_query: str
    search_queries: Annotated[list[str], operator.add]   # reducer: updates are APPENDED
    documents: list[Document]                             # last retrieval
    relevant: list[Document]                              # after grading
    rewrites: int
    answer: str
    grounded: bool | None
    steps: Annotated[list[str], operator.add]             # node path, for the response
    timings: Annotated[list[dict], operator.add]


def build_rag_graph(retriever: BaseRetriever, llm: BaseChatModel, max_rewrites: int = 2):
    # json_schema = Ollama structured outputs: the server constrains the model to the schema.
    router = ROUTE_PROMPT | llm.with_structured_output(Route, method="json_schema")
    grader = GRADE_PROMPT | llm.with_structured_output(Grade, method="json_schema")
    grounder = GROUNDED_PROMPT | llm.with_structured_output(Grounded, method="json_schema")
    rewriter = REWRITE_PROMPT | llm | StrOutputParser()
    generator = ANSWER_PROMPT | llm | StrOutputParser()
    general = GENERAL_PROMPT | llm | StrOutputParser()

    def timed(name: str, start: float, **extra) -> dict:
        return {"steps": [name], "timings": [{"node": name, "ms": round((time.perf_counter() - start) * 1000, 1), **extra}]}

    # ------------------------------------------------------------ nodes
    def route(state: RagState) -> dict:
        start = time.perf_counter()
        try:
            decision = router.invoke({"question": state["question"]}).route
        except Exception as ex:  # a 3B model can still break JSON: default to the safe path
            log.warning("Router failed (%s); defaulting to documents.", ex)
            decision = "documents"
        return {"route": decision, "search_query": state["question"], "rewrites": 0,
                **timed("route", start, decision=decision)}

    def retrieve(state: RagState) -> dict:
        start = time.perf_counter()
        query = state["search_query"]
        documents = retriever.invoke(query)
        return {"documents": documents, "search_queries": [query],
                **timed("retrieve", start, query=query, found=len(documents))}

    def grade(state: RagState) -> dict:
        start = time.perf_counter()
        documents = state["documents"]
        # The rewritten query goes along too: the model may not know that "2FA" in the
        # question means the "multi-factor authentication" the passage talks about.
        inputs = [{"question": state["question"], "query": state["search_query"], "document": d.page_content}
                  for d in documents]

        # .batch runs the grader for every passage concurrently.
        grades = grader.batch(inputs, return_exceptions=True)
        relevant = [d for d, g in zip(documents, grades) if isinstance(g, Grade) and g.relevant]

        verdicts = [
            {"file": d.metadata.get("file_name"), "relevant": g.relevant, "evidence": g.evidence[:120]}
            if isinstance(g, Grade) else {"file": d.metadata.get("file_name"), "error": str(g)[:120]}
            for d, g in zip(documents, grades)
        ]

        return {"relevant": relevant,
                **timed("grade", start, graded=len(documents), relevant=len(relevant), verdicts=verdicts)}

    def rewrite(state: RagState) -> dict:
        start = time.perf_counter()
        query = rewriter.invoke({"question": state["question"], "previous": state["search_query"]})
        query = query.strip().splitlines()[0].strip(' "') if query.strip() else state["question"]
        return {"search_query": query, "rewrites": state.get("rewrites", 0) + 1,
                **timed("rewrite", start, query=query)}

    def generate(state: RagState) -> dict:
        start = time.perf_counter()
        answer = generator.invoke({"question": state["question"],
                                   "context": format_documents(state["relevant"])}).strip()
        return {"answer": answer, **timed("generate", start)}

    def check_grounded(state: RagState) -> dict:
        start = time.perf_counter()
        if state["answer"] == NOT_FOUND:
            return {"grounded": True, **timed("check_grounded", start, skipped=True)}
        try:
            grounded = grounder.invoke({"context": format_documents(state["relevant"]),
                                        "answer": state["answer"]}).grounded
        except Exception as ex:
            log.warning("Grounding check failed (%s); keeping the answer.", ex)
            grounded = None
        return {"grounded": grounded, **timed("check_grounded", start, grounded=grounded)}

    def not_found(state: RagState) -> dict:
        return {"answer": NOT_FOUND, "steps": ["not_found"]}

    def general_answer(state: RagState) -> dict:
        start = time.perf_counter()
        return {"answer": general.invoke({"question": state["question"]}).strip(),
                **timed("general_answer", start)}

    # ------------------------------------------------------------ conditional edges
    def after_route(state: RagState) -> str:
        return "retrieve" if state["route"] == "documents" else "general_answer"

    def after_grade(state: RagState) -> str:
        if state["relevant"]:
            return "generate"
        if state.get("rewrites", 0) < max_rewrites:
            return "rewrite"          # <- the CYCLE back to retrieve
        return "not_found"

    def after_check(state: RagState) -> str:
        return "not_found" if state.get("grounded") is False else END

    # ------------------------------------------------------------ wiring
    graph = StateGraph(RagState)

    graph.add_node("route", route)
    graph.add_node("retrieve", retrieve)
    graph.add_node("grade", grade)
    graph.add_node("rewrite", rewrite)
    graph.add_node("generate", generate)
    graph.add_node("check_grounded", check_grounded)
    graph.add_node("not_found", not_found)
    graph.add_node("general_answer", general_answer)

    graph.add_edge(START, "route")
    graph.add_conditional_edges("route", after_route, ["retrieve", "general_answer"])
    graph.add_edge("retrieve", "grade")
    graph.add_conditional_edges("grade", after_grade, ["generate", "rewrite", "not_found"])
    graph.add_edge("rewrite", "retrieve")
    graph.add_edge("generate", "check_grounded")
    graph.add_conditional_edges("check_grounded", after_check, ["not_found", END])
    graph.add_edge("not_found", END)
    graph.add_edge("general_answer", END)

    return graph.compile()
