"""Lesson 6.8 — LangChain: RAG as a CHAIN, composed with LCEL (the | operator).

    question ─┬─> retriever ──> format ──┐
              └─> (passthrough) ─────────┴─> prompt ─> llm ─> parser ─> answer

Every piece is a Runnable (invoke / batch / stream), so they snap together.
A chain is a fixed straight line: it always retrieves once and always answers,
with no decision points. That's the difference from the LangGraph version.
"""

from langchain_core.language_models import BaseChatModel
from langchain_core.output_parsers import StrOutputParser
from langchain_core.retrievers import BaseRetriever
from langchain_core.runnables import Runnable, RunnableLambda, RunnableParallel, RunnablePassthrough

from .prompts import ANSWER_PROMPT
from .retriever import format_documents


def build_rag_chain(retriever: BaseRetriever, llm: BaseChatModel) -> Runnable:
    answer_chain = ANSWER_PROMPT | llm | StrOutputParser()

    return (
        # Run in parallel: retrieve documents AND pass the question through unchanged.
        RunnableParallel(documents=retriever, question=RunnablePassthrough())
        # .assign adds keys to the dict flowing through the chain.
        .assign(context=RunnableLambda(lambda x: format_documents(x["documents"])))
        .assign(answer=answer_chain)
    )
