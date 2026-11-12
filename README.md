# Document RAG – .NET, Ollama & Qdrant

## 1. Project Overview

This project is a **Retrieval-Augmented Generation (RAG)** application built using ASP.NET Core, Ollama, and Qdrant.

It allows users to upload PDF documents, extract and process their content, store vector embeddings in Qdrant, and ask questions about the uploaded documents.

The application retrieves relevant document content and passes it to a local LLM to generate context-aware answers.

### Objectives

- Learn and implement the complete RAG workflow.
- Integrate local LLMs using Ollama.
- Generate text embeddings and perform semantic search.
- Store and retrieve document vectors using Qdrant.
- Reduce hallucinations by grounding answers in uploaded documents.
- Build practical Generative AI experience using .NET.

---

## 2. Technology Stack

| Component | Technology |
|---|---|
| Backend | ASP.NET Core Web API (.NET 9) |
| Programming Language | C# |
| PDF Extraction | PdfPig |
| LLM Runtime | Ollama |
| Answer Generation Model | Llama 3.2 1B |
| Embedding Model | all-minilm |
| Vector Database | Qdrant |
| Embedding Dimensions | 384 |
| API Testing | Swagger |
| Containerization | Docker |

---

## 3. Architecture – Complete RAG Workflow

```mermaid
flowchart TD
    A[User uploads PDF] --> B[ASP.NET Core API]
    B --> C[PDF Text Extraction]
    C --> D[Text Chunking]
    D --> E[Generate Embeddings]
    E --> F[Ollama - all-minilm]
    F --> G[Store Vectors and Payload]
    G --> H[(Qdrant Vector Database)]

    I[User asks a question] --> J[ASP.NET Core API]
    J --> K[Generate Question Embedding]
    K --> F
    K --> L[Semantic Similarity Search]
    H --> L
    L --> M[Retrieve Top Relevant Chunks]
    M --> N[Construct Prompt with Context]
    N --> O[Ollama - Llama 3.2 1B]
    O --> P[Generate Grounded Answer]
    P --> Q[Return Answer and Sources]
```

---

## 4. Implementation Completed

### 4.1 PDF Upload and Text Extraction

- Implemented PDF upload API.
- Integrated PdfPig for extracting text from PDF documents.
- Extracted text from all available PDF pages.
- Added validation for empty files and PDF extensions.
- Added validation for PDFs containing no extractable text.

### 4.2 Text Chunking

Implemented a custom text chunking service.

**Current configuration:**

| Setting | Value |
|---|---:|
| Chunk Size | 200 words |
| Overlap | 40 words |
| Chunk Stride | 160 words |

**Why chunking?**

Large documents are divided into smaller pieces so that relevant information can be retrieved without passing the entire document to the LLM.

**Why overlap?**

Overlap preserves contextual continuity between adjacent chunks and reduces the chance of losing information at chunk boundaries.

### 4.3 Document Hashing and Duplicate Detection

Implemented SHA-256 document hashing.

Workflow:

1. Calculate the SHA-256 hash of the uploaded PDF.
2. Check whether the hash already exists in Qdrant.
3. If it exists, return a duplicate document response.
4. Otherwise, continue with extraction, chunking, embedding generation, and storage.

This prevents identical PDF files from being stored multiple times.

### 4.4 Embedding Generation

Integrated Ollama's embedding API.

- Model: `all-minilm`
- Embedding dimensions: `384`
- API: `/api/embed`

Each document chunk is converted into a numerical vector representation.

The same embedding model is used to convert user questions into vectors during retrieval.

### 4.5 Vector Storage Using Qdrant

Created a Qdrant collection:

- Collection: `documents`
- Vector size: `384`
- Distance metric: Cosine Similarity

Each point stores:

- Document ID
- Document hash
- File name
- Chunk index
- Chunk text
- Vector embedding

Implemented:
- Document duplicate checking.
- Chunk storage.
- Semantic similarity search.
- Retrieval of payload metadata.

### 4.6 Semantic Search

Implemented question embedding generation and similarity search.

Workflow:

1. Accept a user question.
2. Generate its embedding using `all-minilm`.
3. Search Qdrant for similar vectors.
4. Retrieve the top 3 relevant chunks.
5. Return the retrieved content and similarity scores.

### 4.7 LLM Integration and Answer Generation

Integrated Ollama Chat API.

- Model: `llama3.2:1b`
- API: `/api/chat`

The retrieved chunks are combined into a prompt and sent to the LLM.

Prompt instructions include:

- Answer using only the provided context.
- Do not invent information.
- If information is unavailable, explicitly say so.
- Generate clear and concise answers.

### 4.8 Source Attribution

The search API returns source information along with the generated answer.

Currently returned source details:

- File name
- Chunk index
- Similarity score

This helps identify which uploaded document chunks were used to generate the response.

---

## 5. API Endpoints Implemented

Base route: `/Documents`

| Method | Endpoint | Purpose |
|---|---|---|
| POST | `/Documents/upload` | Upload and process a PDF document |
| POST | `/Documents/search` | Ask a question and receive a RAG-generated answer |

### Upload API

**Endpoint:** `POST /Documents/upload`

**Input:** PDF file using multipart/form-data.

**Processing:**
- Validate PDF.
- Calculate document hash.
- Check for duplicates.
- Extract PDF text.
- Split text into chunks.
- Generate embeddings.
- Store vectors and metadata in Qdrant.

### Search API

**Endpoint:** `POST /Documents/search`

**Request:**

```json
{
  "question": "How should an employee report sick leave?"
}
```

**Successful response example:**

```json
{
  "question": "How should an employee report sick leave?",
  "answer": "For reporting sick leave, an employee should notify their manager as soon as practical, preferably before the normal start time. They should also share an estimated duration of absence and provide updates if the expected return date changes.",
  "sources": [
    {
      "fileName": "Sample_Employee_Leave_Attendance_Policy.pdf",
      "chunkIndex": 1,
      "score": 0.62503207
    }
  ]
}
```

*Example answer shortened for documentation.*

---

## 6. Testing and Validation

Used `Sample_Employee_Leave_Attendance_Policy.pdf` to validate the complete RAG workflow.

### Test Case 1 – Relevant Question

**Question:**

How should an employee report sick leave?

**Observed result:**

The application retrieved the relevant sick leave policy chunk and generated an answer containing the notification requirements and expected absence updates.

**Status:** Passed.

### Test Case 2 – Information Not Available

**Question:**

What is the company's maternity leave entitlement?

**Observed result:**

```json
{
  "question": "What is the company's maternity leave entitlement?",
  "answer": "I could not find this information in the uploaded documents.",
  "sources": [
    {
      "fileName": "Sample_Employee_Leave_Attendance_Policy.pdf",
      "chunkIndex": 1,
      "score": 0.4208731
    },
    {
      "fileName": "Sample_Employee_Leave_Attendance_Policy.pdf",
      "chunkIndex": 2,
      "score": 0.35834652
    },
    {
      "fileName": "Sample_Employee_Leave_Attendance_Policy.pdf",
      "chunkIndex": 0,
      "score": 0.30223376
    }
  ]
}
```

**Status:** Passed.

The requested information was not present in the uploaded document, and the LLM returned the configured fallback answer instead of inventing a maternity leave entitlement.

### Test Case 3 – Duplicate Document Upload

**Scenario:** Upload the same PDF multiple times.

**Expected result:** Detect the existing SHA-256 hash and avoid storing duplicate chunks.

**Status:** Passed.

---

## 7. Current Project Status

| Feature | Status |
|---|---|
| PDF Upload API | Completed |
| PDF Text Extraction | Completed |
| Text Chunking | Completed |
| Chunk Overlap | Completed |
| SHA-256 Document Hashing | Completed |
| Duplicate Document Detection | Completed |
| Ollama Embedding Integration | Completed |
| Qdrant Collection Setup | Completed |
| Vector Storage | Completed |
| Semantic Similarity Search | Completed |
| Ollama Chat Integration | Completed |
| Context-Based Answer Generation | Completed |
| Source Metadata in Response | Completed |
| Relevant Question Testing | Passed |
| Unsupported Question Testing | Passed |

---

## 8. To-Do – Upcoming Enhancements

### Phase 1 – Retrieval Improvements

- [ ] Implement similarity score threshold.
- [ ] Filter out weakly relevant chunks before sending context to the LLM.
- [ ] Experiment with a minimum similarity score (initial test value: 0.50).
- [ ] Validate the threshold using relevant and irrelevant questions.
- [ ] Improve retrieval quality and context selection.
- [ ] Avoid unnecessary LLM calls when no relevant chunks are found.

### Phase 2 – Document Management

- [ ] Implement document update/versioning.
- [ ] Replace old document chunks when a document is updated.
- [ ] Implement document deletion from Qdrant.
- [ ] Add an API to list uploaded documents.
- [ ] Handle simultaneous duplicate uploads safely.

### Phase 3 – PDF Processing Improvements

- [ ] Improve PDF text extraction and whitespace handling.
- [ ] Fix merged words and extraction formatting issues.
- [ ] Implement OCR support for scanned PDFs.
- [ ] Explore paragraph-based or token-based chunking.
- [ ] Experiment with different chunk sizes and overlap values.

### Phase 4 – RAG Evaluation

- [ ] Prepare a set of relevant and irrelevant questions.
- [ ] Evaluate retrieval relevance.
- [ ] Evaluate answer correctness against source documents.
- [ ] Measure retrieval latency and LLM response time.
- [ ] Experiment with different embedding models.
- [ ] Compare retrieval quality with different Top-K values.

### Phase 5 – Advanced RAG

- [ ] Implement metadata-based filtering.
- [ ] Support multiple uploaded documents.
- [ ] Add document-specific search.
- [ ] Implement conversation history.
- [ ] Explore query rewriting.
- [ ] Explore reranking of retrieved chunks.
- [ ] Improve source citations with document and page references.

### Phase 6 – Generative AI and Agentic AI

- [ ] Learn and integrate Microsoft Semantic Kernel.
- [ ] Explore Semantic Kernel plugins and function calling.
- [ ] Learn Model Context Protocol (MCP).
- [ ] Implement an MCP server for document search.
- [ ] Explore AI agents and tool orchestration.
- [ ] Learn Microsoft Agent Framework.
- [ ] Explore multi-agent workflows.

### Phase 7 – Production Readiness

- [ ] Add structured logging and exception handling.
- [ ] Add API authentication and authorization.
- [ ] Add file size and content validation.
- [ ] Add configuration management for model names and endpoints.
- [ ] Add Docker Compose for application deployment.
- [ ] Add unit and integration tests.
- [ ] Add monitoring and performance metrics.

---

## 9. Important Concepts Learned

| Concept | Purpose |
|---|---|
| LLM | Generates human-readable responses |
| Embeddings | Converts text into numerical vectors |
| Vector Database | Stores and searches vector representations |
| Chunking | Divides large documents into smaller pieces |
| Chunk Overlap | Preserves context between chunks |
| Cosine Similarity | Measures vector similarity |
| Semantic Search | Finds information based on meaning |
| Retrieval | Fetches relevant document chunks |
| Augmentation | Adds retrieved context to the LLM prompt |
| Generation | Produces the final answer using the LLM |
| Hallucination | Unsupported or fabricated model output |
| RAG | Combines retrieval with LLM-based generation |

---

## 10. Final RAG Workflow – Quick Revision

```text
DOCUMENT INGESTION
------------------
PDF Upload
    |
    v
PDF Text Extraction
    |
    v
Text Chunking
    |
    v
Embedding Generation (all-minilm)
    |
    v
Store Vectors + Metadata in Qdrant


QUESTION AND ANSWER
-------------------
User Question
    |
    v
Generate Question Embedding
    |
    v
Semantic Search in Qdrant
    |
    v
Retrieve Top Relevant Chunks
    |
    v
Build Prompt with Retrieved Context
    |
    v
LLM (Llama 3.2 1B)
    |
    v
Generate Grounded Answer
    |
    v
Return Answer + Sources
```

---

## 11. Project Learning Goal

The goal is to evolve this basic document-based RAG application into a more advanced AI-powered document assistant using .NET.

The learning journey will progress through:

**Basic RAG → Advanced RAG → Semantic Kernel → MCP → AI Agents → Microsoft Agent Framework**

