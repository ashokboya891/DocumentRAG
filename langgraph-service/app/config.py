"""Settings, read from environment variables. Defaults match DocumentRAG's appsettings.json,
so this service reads the SAME Qdrant collection and uses the SAME Ollama models."""

import os
from dataclasses import dataclass


@dataclass(frozen=True)
class Settings:
    qdrant_url: str = os.getenv("QDRANT_URL", "http://localhost:6333")
    collection: str = os.getenv("QDRANT_COLLECTION", "documents")

    ollama_url: str = os.getenv("OLLAMA_URL", "http://localhost:11434")
    chat_model: str = os.getenv("CHAT_MODEL", "llama3.2:3b")
    # Must be the model DocumentRAG embedded the chunks with, or vectors won't match.
    embedding_model: str = os.getenv("EMBEDDING_MODEL", "all-minilm:latest")
    keep_alive: str = os.getenv("OLLAMA_KEEP_ALIVE", "30m")

    # Optional: the existing Cross-Encoder FastAPI. Empty string disables reranking.
    cross_encoder_url: str = os.getenv("CROSS_ENCODER_URL", "http://127.0.0.1:8000")

    candidate_k: int = int(os.getenv("CANDIDATE_K", "10"))
    top_k: int = int(os.getenv("TOP_K", "3"))

    # LangGraph: how many times the graph may rewrite the query and search again.
    max_rewrites: int = int(os.getenv("MAX_REWRITES", "2"))


settings = Settings()

NOT_FOUND = "I could not find this information in the uploaded documents."
