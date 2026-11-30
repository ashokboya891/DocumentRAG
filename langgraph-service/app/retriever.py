"""LangChain RETRIEVER over the Qdrant collection that DocumentRAG (.NET) fills.

Why a custom BaseRetriever instead of langchain_qdrant.QdrantVectorStore?
QdrantVectorStore expects the payload as {"page_content": ..., "metadata": {...}}.
DocumentRAG stores a flat payload: {"text", "fileName", "chunkIndex", "parentText", ...}.
Subclassing BaseRetriever is the standard LangChain extension point for "my own
search": anything that implements _get_relevant_documents becomes a Runnable that
works in chains (retriever | prompt | llm) and in LangGraph nodes.
"""

import logging

import httpx
from langchain_core.callbacks import CallbackManagerForRetrieverRun
from langchain_core.documents import Document
from langchain_core.embeddings import Embeddings
from langchain_core.retrievers import BaseRetriever
from pydantic import ConfigDict
from qdrant_client import QdrantClient

log = logging.getLogger(__name__)


class QdrantPolicyRetriever(BaseRetriever):
    """Vector search in Qdrant, then (optionally) Cross-Encoder reranking."""

    model_config = ConfigDict(arbitrary_types_allowed=True)

    client: QdrantClient
    embeddings: Embeddings
    collection: str
    candidate_k: int = 10
    top_k: int = 3
    cross_encoder_url: str = ""

    def _get_relevant_documents(self, query: str, *, run_manager: CallbackManagerForRetrieverRun) -> list[Document]:
        vector = self.embeddings.embed_query(query)

        points = self.client.query_points(
            collection_name=self.collection,
            query=vector,
            limit=self.candidate_k,
            with_payload=True,
        ).points

        documents: list[Document] = []
        seen: set[str] = set()

        for point in points:
            payload = point.payload or {}
            text = (payload.get("text") or "").strip()

            if not text or text in seen:
                continue
            seen.add(text)

            documents.append(Document(
                page_content=text,
                metadata={
                    "file_name": payload.get("fileName", ""),
                    "chunk_index": payload.get("chunkIndex"),
                    "parent_chunk_index": payload.get("parentChunkIndex"),
                    # Parent context: the wider passage the small chunk came from.
                    "parent_text": payload.get("parentText") or text,
                    "vector_score": round(point.score, 4),
                },
            ))

        return self._rerank(query, documents)[: self.top_k]

    def _rerank(self, query: str, documents: list[Document]) -> list[Document]:
        """Reorder with the existing Cross-Encoder service; fall back to vector order."""
        if not self.cross_encoder_url or len(documents) < 2:
            return documents

        try:
            response = httpx.post(
                f"{self.cross_encoder_url.rstrip('/')}/rerank",
                json={"question": query, "documents": [d.page_content for d in documents]},
                timeout=15,
            )
            response.raise_for_status()
        except httpx.HTTPError as ex:
            log.warning("Cross-Encoder unavailable (%s); using vector order.", ex)
            return documents

        reranked = []
        for result in response.json()["results"]:
            document = documents[result["index"]]
            document.metadata["rerank_score"] = round(result["score"], 4)
            reranked.append(document)

        return reranked


def format_documents(documents: list[Document]) -> str:
    """Numbered sources for the prompt: "[1] (file.pdf)\\n<parent passage>". Same format as the .NET app."""
    blocks = []
    seen_parents: set[str] = set()

    for document in documents:
        parent = document.metadata.get("parent_text") or document.page_content
        if parent in seen_parents:
            continue
        seen_parents.add(parent)
        blocks.append(f"[{len(blocks) + 1}] ({document.metadata.get('file_name', '')})\n{parent.strip()}")

    return "\n\n".join(blocks)


def sources(documents: list[Document]) -> list[dict]:
    return [
        {
            "citation": i + 1,
            "file_name": d.metadata.get("file_name"),
            "chunk_index": d.metadata.get("chunk_index"),
            "vector_score": d.metadata.get("vector_score"),
            "rerank_score": d.metadata.get("rerank_score"),
        }
        for i, d in enumerate(documents)
    ]
