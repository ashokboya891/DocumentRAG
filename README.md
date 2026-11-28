Don't worry. **I found your earlier GenAI syllabus in our previous learning conversations. Your entire roadmap is not lost.** I also have the Copilot audit you pasted, so we can combine both and reconstruct your master syllabus.

Your original roadmap had **9 major stages**, not just the 7 stages in the recent Copilot report.

==============
(c) Microsoft Corporation. All rights reserved.

C:\Users\91891>ollama ps
NAME           ID              SIZE      PROCESSOR          CONTEXT    RUNNER      UNTIL
llama3.2:1b    baf6a787fdff    1.5 GB    100% GPU           4096       llamacpp    4 minutes from now
gemma3:4b      68ceab7e468a    3.5 GB    54%/46% CPU/GPU    4096       llamacpp    4 minutes from now

C:\Users\91891>ollama list
NAME                 ID              SIZE      MODIFIED
gemma3:4b            68ceab7e468a    3.4 GB    33 hours ago
qwen2.5:0.5b         a8b0c5157701    397 MB    34 hours ago
llama3.2:1b          baf6a787fdff    1.3 GB    34 hours ago
llama3.2:3b          a80c4f17acd5    2.0 GB    34 hours ago
all-minilm:latest    1b226e2802db    45 MB     34 hours ago

------------------
Microsoft Windows [Version 10.0.26300.10075]
(c) Microsoft Corporation. All rights reserved.
cpu-->GPU
 Get-Process ollama* | Stop-Process -Force; Start-Process "$env:LOCALAPPDATA\Programs\Ollama\ollama app.exe"

ollama run llama3.2:3b
ollama ps
venv\Scripts\activate.bat


C:\Agentic AI\agents\CrossEncoderService>python -m uvicorn app.main:app --host 127.0.0.1 --port 8000
C:\Users\91891\AppData\Local\Programs\Python\Python312\python.exe: No module named uvicorn

C:\Agentic AI\agents\CrossEncoderService>py -3.12 -m venv venv

C:\Agentic AI\agents\CrossEncoderService>python -c "import sys; print(sys.executable)"
C:\Users\91891\AppData\Local\Programs\Python\Python312\python.exe

C:\Agentic AI\agents\CrossEncoderService>venv\Scripts\activate.bat

(venv) C:\Agentic AI\agents\CrossEncoderService>python -m uvicorn app.main:app --host 127.0.0.1 --port 8000
INFO:     Started server process [13012]
INFO:     Waiting for application startup.
Loading Cross-Encoder model: cross-encoder/ms-marco-MiniLM-L-6-v2
Warning: You are sending unauthenticated requests to the HF Hub. Please set a HF_TOKEN to enable higher rate limits and faster downloads.
Loading weights: 100%|██████████████████████████████████████████████████████████████| 105/105 [00:00<00:00, 378.60it/s]
Cross-Encoder model loaded successfully!
INFO:     Application startup complete.
INFO:     Uvicorn running on http://127.0.0.1:8000 (Press CTRL+C to quit)



Microsoft Windows [Version 10.0.26300.10075]
(c) Microsoft Corporation. All rights reserved.

C:\Agentic AI\agents\CrossEncoderService>python -m uvicorn app.main:app --host 127.0.0.1 --port 8000
C:\Users\91891\AppData\Local\Programs\Python\Python312\python.exe: No module named uvicorn

C:\Agentic AI\agents\CrossEncoderService>py -3.12 -m venv venv

C:\Agentic AI\agents\CrossEncoderService>python -c "import sys; print(sys.executable)"
C:\Users\91891\AppData\Local\Programs\Python\Python312\python.exe

C:\Agentic AI\agents\CrossEncoderService>venv\Scripts\activate.bat

(venv) C:\Agentic AI\agents\CrossEncoderService>
------------------------------
C:\Users\91891\CrossEncoderService>python -c "import sys; print(sys.executable)"

C:\Users\91891\AppData\Local\Programs\Python\Python312\python.exe

C:\Users\91891\CrossEncoderService>venv\Scripts\activate.bat

python -m uvicorn app.main:app --host 127.0.0.1 --port 8000

# **Recovered Master GenAI Learning Syllabus**

**Stage 1 — LLM Fundamentals**

Completed / Practiced

- AI and Generative AI
- LLM architecture and working concepts
- Tokens and context windows
- Temperature and inference
- Prompt engineering
- Hallucinations
- Local LLMs using Ollama
- Llama 3.2 1B

**Stage 2 — Embeddings and Vector Databases**

Practiced

- Embedding models
- Vector dimensions
- Cosine similarity
- all-MiniLM embeddings
- Qdrant
- Vector storage and retrieval
- Metadata filtering

**Stage 3 — RAG Architecture**

Implemented

- Document ingestion
- PDF extraction using PdfPig
- OCR using Tesseract and PDFtoImage
- Scanned PDF and image processing
- Text chunking
- Overlapping chunks
- Embedding generation
- Qdrant integration
- Retrieval and context construction
- LLM answer generation
- Source attribution

**Stage 4 — Advanced RAG**

In progress

- Semantic search
- Keyword search
- Hybrid search
- Reciprocal Rank Fusion
- Query rewriting
- Reranking
- Metadata filtering
- Parent-child chunking
- Parent-context retrieval
- Multi-query retrieval
- Retrieval optimization

**Stage 5 — RAG Evaluation**

In progress

- Top-K evaluation
- Precision\@K
- Recall\@K
- Context precision and recall
- Faithfulness evaluation
- Answer relevance evaluation
- LLM-as-a-Judge
- Failure analysis
- Aggregate evaluation reports
- Retrieval strategy comparisons
- Evaluation regression tests

**Stage 6 — Semantic Kernel and AI Frameworks**

Previously practiced

- Semantic Kernel fundamentals
- Kernel and plugins
- Native functions
- Prompt functions
- Function calling
- CricketPlugin implementation
- .NET dependency injection integration
- LangChain concepts
- LangGraph concepts

Semantic Kernel and CricketPlugin were previously practiced in your Cricket AI Assistant. They are not necessarily implemented in the current DocumentRAG repository.

**Stage 7 — AI Agents**

Upcoming

- Agent fundamentals
- ReAct architecture
- Planning and reasoning
- Tool calling
- Agent memory
- Autonomous workflows
- Agentic RAG
- Multi-agent systems
- Microsoft Agent Framework

**Stage 8 — Model Context Protocol (MCP)**

Upcoming

- MCP architecture
- MCP servers
- MCP clients
- Tools and resources
- Prompts
- MCP integration with .NET
- Connecting AI agents to external systems

**Stage 9 — Production GenAI and Cloud AI**

Upcoming

- Azure OpenAI
- Azure AI Foundry
- Azure AI Search
- Production deployment
- Authentication and authorization
- AI security and guardrails
- Monitoring and observability
- Token and cost optimization
- Caching and rate limiting
- Performance and scalability

## **Your learning method**

I also recovered how we planned to learn each topic. We should continue using this format:

1. Simple explanation — what it is and why it matters.
2. Architecture diagram — how the components work together.
3. Real-world example.
4. Practical C# / .NET implementation.
5. Testing the implementation.
6. Interview questions and answers.
7. Copyable learning notes.

## **Where we actually stopped**

Previously practiced

**GenAI fundamentals, embeddings, Qdrant, RAG fundamentals, Semantic Kernel and function calling.**

Current learning stage

**Stage 4 and Stage 5 — Advanced RAG and RAG Evaluation.**

Latest work:

- Parent-child chunking implemented.
- Parent-context retrieval implemented.
- Child-only versus parent-context comparison completed for test case 6.
- Both approaches passed faithfulness and answer relevance evaluation.
- Aggregate parent evaluation metrics still need completing.

**This is the roadmap I recommend we preserve as your master syllabus going forward.** We will not restart from the beginning or repeat concepts you have already learned.

Your next lesson remains the completion of parent-child RAG evaluation.&#x20;

# DocumentRAG

This repository contains a .NET 9 ASP.NET Core Web API that demonstrates a local document RAG pipeline built around PDF extraction, OCR, text chunking, Ollama embeddings, Qdrant vector search, and chat-based answer generation.

The documentation below is based on the current source code in this repository and calls out the actual implementation details, configuration, and caveats that are present in the app today.

## 1. Project Overview

DocumentRAG accepts uploaded PDF and image documents, extracts text, splits text into chunks, generates embeddings with Ollama, stores vectors in Qdrant, and answers questions based on the most relevant chunks.

The implementation currently covers:

- PDF upload validation
- PDF text extraction with PdfPig
- OCR fallback for scanned PDFs via PDFtoImage + Tesseract
- OCR for JPG, JPEG, and PNG files
- fixed-size chunking with overlap
- SHA-256 document hashing
- duplicate detection by document hash
- same-file-name version replacement
- semantic search in Qdrant
- grounded answer generation with Ollama chat

## 2. Project Objectives

The repository is structured around these objectives:

1. Build a working local RAG flow in .NET.
2. Use Ollama for both embeddings and chat completion.
3. Persist and search document chunks in Qdrant.
4. Ground answers in uploaded context rather than free-form generation.
5. Detect duplicate uploads and replace older same-name versions.
6. Expose a simple API for document ingestion and retrieval.

## 3. Technology Stack and Responsibilities

| Component | Technology | Responsibility |
|---|---|---|
| API host | ASP.NET Core Web API | Hosts endpoints and HTTP processing |
| Runtime | .NET 9 | Target framework |
| PDF extraction | PdfPig | Reads selectable text from PDF pages |
| OCR | Tesseract OCR | Extracts text from scanned PDFs and images |
| PDF-to-image conversion | PDFtoImage | Converts PDF pages to PNG for OCR |
| Chunking | Custom C# service | Splits extracted text into smaller segments |
| Embeddings | Ollama all-minilm | Converts text to vectors |
| Chat model | Ollama llama3.2:1b | Generates answers from context |
| Vector database | Qdrant | Stores chunk metadata and performs search |
| API docs | Swagger / Swashbuckle | OpenAPI UI in development |
| Hashing | SHA-256 | Detects duplicate documents |

## 4. Prerequisites

The application expects the following local services to be running:

- .NET 9 SDK
- Ollama on http://localhost:11434/
- Qdrant on http://localhost:6333/
- Tesseract installed at C:\Program Files\Tesseract-OCR\tesseract.exe
- Docker Desktop for optional Qdrant container setup

## 5. Development Environment Setup

1. Install .NET 9 SDK.
2. Install Ollama.
3. Pull the required models.
4. Run Qdrant locally.
5. Install Tesseract on Windows.
6. Restore NuGet packages and run the app.

## 6. Installation Commands

```bash
dotnet restore
dotnet build
dotnet run
```

## 7. Ollama Model Installation and Configuration

The application uses these exact model names:

- Embedding model: all-minilm
- Chat model: llama3.2:1b

These names are hard-coded in the service classes and are not loaded from configuration.

Typical installation commands:

```bash
ollama pull all-minilm
ollama pull llama3.2:1b
ollama list
```

## 8. Qdrant Docker Setup

The code expects a Qdrant instance at http://localhost:6333/.

A common local setup is:

```bash
docker run -d --name qdrant -p 6333:6333 qdrant/qdrant
```

The application calls routes such as:

- collections/documents/points?wait=true
- collections/documents/points/search
- collections/documents/points/scroll
- collections/documents/points/delete?wait=true

## 9. Tesseract OCR Installation on Windows

The OCR service assumes Tesseract is available at:

```text
C:\Program Files\Tesseract-OCR\tesseract.exe
```

The service invokes OCR using a command equivalent to:

```text
tesseract "<imagePath>" stdout -l eng
```

## 10. NuGet Packages and Their Purpose

The current project file contains:

```xml
<ItemGroup>
  <PackageReference Include="PdfPig" Version="0.1.16" />
  <PackageReference Include="PDFtoImage" Version="5.4.0" />
  <PackageReference Include="Swashbuckle.AspNetCore" Version="10.3.1" />
</ItemGroup>
```

Purpose:

- PdfPig: PDF text extraction
- PDFtoImage: page rendering for OCR
- Swashbuckle.AspNetCore: Swagger and OpenAPI support

## 11. Complete Project Folder Structure

```text
DocumentRAG/
├── Controllers/
│   ├── DocumentsController.cs
│   └── WeatherForecastController.cs
├── Models/
│   ├── DocumentChunk.cs
│   ├── RetrievedChunk.cs
│   └── SearchRequest.cs
├── Properties/
│   └── launchSettings.json
├── Services/
│   ├── DocumentHashService .cs
│   ├── OllamaChatService.cs
│   ├── OllamaEmbeddingService.cs
│   ├── PdfTextExtractor.cs
│   ├── QdrantService.cs
│   ├── TesseractOcrService.cs
│   ├── TextChunker.cs
│   └── Interfaces/
│       ├── IChatCompletionService.cs
│       ├── IDocumentHashService.cs
│       ├── IEmbeddingService.cs
│       ├── IOcrService.cs
│       ├── IPdfTextExtractor.cs
│       ├── IQdrantService.cs
│       └── ITextChunker.cs
├── appsettings.json
├── appsettings.Development.json
├── DocumentRAG.csproj
├── DocumentRAG.http
├── DocumentRAG.sln
├── Program.cs
├── README.md
├── WeatherForecast.cs
├── bin/
├── obj/
└── .vs/
```

## 12. Application Architecture

```mermaid
flowchart LR
    Client["Client or Swagger UI"] --> Controller["DocumentsController"]

    Controller --> Hash["DocumentHashService\nCalculateHashAsync"]
    Controller --> Pdf["PdfTextExtractor\nExtractTextAsync"]
    Controller --> OCR["TesseractOcrService\nExtractTextFromPdfAsync / ExtractTextFromImageAsync"]
    Controller --> Chunker["TextChunker\nChunkText"]
    Controller --> Emb["OllamaEmbeddingService\nGenerateEmbeddingsAsync"]
    Controller --> Qdrant["QdrantService\nStoreChunksAsync / SearchSimilarChunksAsync"]
    Controller --> Chat["OllamaChatService\nGenerateAnswerAsync"]

    Pdf --> PdfPig["PdfPig"]
    OCR --> PDFtoImage["PDFtoImage\nConversion.ToImages"]
    OCR --> Tesseract["Tesseract CLI\nC:/Program Files/Tesseract-OCR/tesseract.exe"]
    Emb --> OllamaEmbed["Ollama /api/embed\nModel: all-minilm"]
    Chat --> OllamaChat["Ollama /api/chat\nModel: llama3.2:1b"]
    Qdrant --> QdrantDB["Qdrant\nCollection: documents"]
```

## 13. Dependency Injection and Service Responsibilities

The composition root is in Program.cs. The app registers each service as scoped and configures HttpClient endpoints for Ollama and Qdrant.

```csharp
builder.Services.AddScoped<IOcrService, TesseractOcrService>();
builder.Services.AddScoped<IDocumentHashService, DocumentHashService>();
builder.Services.AddScoped<IPdfTextExtractor, PdfTextExtractor>();
builder.Services.AddScoped<ITextChunker, TextChunker>();

builder.Services.AddHttpClient<IEmbeddingService, OllamaEmbeddingService>(client =>
{
    client.BaseAddress = new Uri("http://localhost:11434/");
    client.Timeout = TimeSpan.FromMinutes(2);
});

builder.Services.AddHttpClient<IQdrantService, QdrantService>(client =>
{
    client.BaseAddress = new Uri("http://localhost:6333/");
    client.Timeout = TimeSpan.FromMinutes(2);
});

builder.Services.AddHttpClient<IChatCompletionService, OllamaChatService>(client =>
{
    client.BaseAddress = new Uri("http://localhost:11434/");
    client.Timeout = TimeSpan.FromMinutes(5);
});
```

Service responsibilities:

- DocumentsController: HTTP orchestration
- DocumentHashService: SHA-256 content hash
- PdfTextExtractor: PDF page text extraction
- TesseractOcrService: scanned PDF and image OCR
- TextChunker: chunk splitting with overlap
- OllamaEmbeddingService: text-to-vector conversion
- QdrantService: store and search vectors with metadata
- OllamaChatService: prompt assembly and chat generation

## 14. Document Upload API

### Endpoint

```http
POST /Documents/upload
Content-Type: multipart/form-data
```

### Accepted file types

- .pdf
- .jpg
- .jpeg
- .png

### Controller signature

```csharp
public async Task<IActionResult> Upload(IFormFile file)
```

### Upload flow

1. Validate that a file is supplied and non-empty.
2. Validate the file extension.
3. Compute a SHA-256 document hash.
4. Check whether the hash already exists in Qdrant.
5. Look up an existing document by file name for version replacement.
6. Extract readable text from the uploaded file.
7. If PDF text is empty, perform OCR fallback.
8. Split the text into chunks.
9. Generate embeddings for every chunk.
10. Store chunks and metadata in Qdrant.
11. Remove prior same-name version after storage succeeds.
12. Return timing details and metadata.

### Successful response example

```json
{
  "DocumentId": "6d1d2b71-9952-482e-9d95-4d8e5d7bcf0a",
  "DocumentHash": "ABCD1234...",
  "FileName": "sample.pdf",
  "TotalChunks": 12,
  "TotalEmbeddings": 12,
  "PreviousVersionReplaced": true,
  "StoredInQdrant": true,
  "Timings": {
    "HashCalculation": 2.34,
    "DuplicateCheck": 12.67,
    "PreviousVersionLookup": 14.12,
    "PdfTextExtraction": 144.5,
    "TextChunking": 1.23,
    "EmbeddingGeneration": 230.55,
    "QdrantStorage": 73.18,
    "PreviousVersionDeletion": 18.44,
    "Total": 511.63
  }
}
```

### Duplicate upload response example

```json
{
  "Message": "Document already exists.",
  "DocumentHash": "ABCD1234...",
  "StoredInQdrant": false,
  "Timings": {
    "HashCalculation": 1.1,
    "DuplicateCheck": 12.1,
    "Total": 13.3
  }
}
```

### Error responses

The upload endpoint returns BadRequest for:

- missing or empty file
- unsupported extension
- no readable text found after extraction and OCR

## 15. PDF Text Extraction Using PdfPig

The actual extractor is PdfTextExtractor.

```csharp
public async Task<string> ExtractTextAsync(Stream pdfStream)
{
    using var document = PdfDocument.Open(pdfStream);

    var extractedText = new StringBuilder();

    foreach (var page in document.GetPages())
    {
        extractedText.AppendLine(page.Text);
    }

    return await Task.FromResult(string.Empty);
}
```

Important caveat: the code accumulates page text but then returns an empty string. This is a real production issue in the current app. The upload controller detects empty text and falls back to OCR on the same PDF.

## 16. Scanned PDF Processing Using PDFtoImage and Tesseract

When PDF text extraction yields empty text, the controller calls:

```csharp
extractedText = await _ocrService.ExtractTextFromPdfAsync(ocrStream);
```

The OCR logic does the following:

1. Copies the incoming PDF stream to memory.
2. Calls PDFtoImage Conversion.ToImages(memoryStream).
3. For each page bitmap:
   - saves a temporary PNG file
   - runs Tesseract OCR on the PNG
   - prefixes the result with Page N
4. Joins all page outputs into a single text string.

```mermaid
flowchart TD
    A["POST /Documents/upload"] --> B["DocumentsController.Upload"]
    B --> C["File extension == .pdf?"]
    C -->|Yes| D["_pdfTextExtractor.ExtractTextAsync(pdfStream)"]
    D --> E["PdfPig reads page.Text"]
    E --> F{"Extracted text empty?"}
    F -->|Yes| G["_ocrService.ExtractTextFromPdfAsync(stream)"]
    G --> H["PDFtoImage Conversion.ToImages"]
    H --> I["Temporary PNG per page"]
    I --> J["Tesseract OCR on each image"]
    J --> K["Combine page text into one document string"]
    F -->|No| L["Use extracted text directly"]
```

## 17. Image OCR Processing

For JPG, JPEG, and PNG uploads, the controller writes the file to a temporary path and then calls the OCR service on the saved image.

```csharp
var tempPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}{extension}");

await using (var imageStream = System.IO.File.Create(tempPath))
{
    await file.CopyToAsync(imageStream);
}

var extractedText = await _ocrService.ExtractTextFromImageAsync(tempPath);
```

The OCR service executes Tesseract with:

```text
C:\Program Files\Tesseract-OCR\tesseract.exe "<imagePath>" stdout -l eng
```

It captures stdout and stderr, waits for exit, and throws if the OCR process fails.

## 18. Mixed PDF Page-Level Processing

The OCR implementation adds page headers while processing PDF pages:

```text
Page 1
OCR output for page 1

Page 2
OCR output for page 2
```

This supports scanned or partially scanned PDFs by keeping page-level separation in the final flattened string.

## 19. Text Chunking

The chunking service is TextChunker.

```csharp
private const int ChunkSize = 200;
private const int OverlapSize = 40;
```

The loop advances by 160 words each time because the stride is calculated as 200 - 40.

```csharp
var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

int startIndex = 0;
int chunkIndex = 0;

while (startIndex < words.Length)
{
    var currentWords = words
        .Skip(startIndex)
        .Take(ChunkSize)
        .ToArray();

    chunks.Add(new DocumentChunk
    {
        ChunkIndex = chunkIndex,
        Text = string.Join(" ", currentWords),
        WordCount = currentWords.Length
    });

    chunkIndex++;

    if (startIndex + currentWords.Length >= words.Length)
        break;

    startIndex += ChunkSize - OverlapSize;
}
```

This means the app uses chunk size 200 and overlap 40 with a stride of 160.

## 20. Embedding Generation Using Ollama

The embedding service posts to the Ollama embedding API.

```http
POST http://localhost:11434/api/embed
```

Request body:

```json
{
  "model": "all-minilm",
  "input": [
    "chunk text 1",
    "chunk text 2",
    "chunk text 3"
  ]
}
```

The response is parsed into an object containing an embeddings array. The service returns `float[][]` to the controller.

## 21. Qdrant Collection and Vector Storage

The Qdrant service stores points in the documents collection.

Each vector point includes:

- id: Guid
- vector: embedding array
- payload.documentId
- payload.documentHash
- payload.fileName
- payload.chunkIndex
- payload.text

The upsert request is sent to:

```http
PUT http://localhost:6333/collections/documents/points?wait=true
```

Example request body:

```json
{
  "points": [
    {
      "id": "2faaf336-8d21-4c1e-9212-c76c79d158e0",
      "vector": [0.1, 0.2, 0.3],
      "payload": {
        "documentId": "7ae5dc10-f0d0-4a6d-b3d1-6dbd2d7d5e90",
        "documentHash": "ABC123",
        "fileName": "sample.pdf",
        "chunkIndex": 0,
        "text": "sample text"
      }
    }
  ]
}
```

## 22. SHA-256 Duplicate Detection

The hashing service is DocumentHashService.

```csharp
using var sha256 = SHA256.Create();
var hashBytes = await sha256.ComputeHashAsync(fileStream);
return Convert.ToHexString(hashBytes);
```

The upload flow then calls QdrantService.DocumentExistsAsync(documentHash), which uses a scroll request filtered by documentHash.

```json
{
  "filter": {
    "must": [
      {
        "key": "documentHash",
        "match": {
          "value": "..."
        }
      }
    ]
  },
  "limit": 1,
  "with_payload": false,
  "with_vector": false
}
```

If the document already exists, the app returns a duplicate response and does not re-store the content.

## 23. Document Version Management

Before storing a new document, the controller finds a prior version of the same file name.

```csharp
var existingDocumentId = await _qdrantService.GetDocumentIdByFileNameAsync(file.FileName);
```

If a previous version exists, it deletes the old document chunks only after the new version is successfully stored.

```csharp
await _qdrantService.DeleteDocumentChunksAsync(existingDocumentId.Value);
```

This gives the app a simple replacement policy:

- same content and same hash => duplicate response
- same file name and changed content => replace previous version
- different file name and different content => new document record

```mermaid
flowchart TD
    A["Upload file"] --> B["Calculate SHA-256"]
    B --> C["Check Qdrant by documentHash"]
    C --> D{"Hash exists?"}
    D -->|Yes| E["Return duplicate response"]
    D -->|No| F["Find prior same file name"]
    F --> G["Store new chunks and metadata"]
    G --> H{"Previous version exists?"}
    H -->|Yes| I["Delete previous document chunks"]
    H -->|No| J["Complete upload"]
```

## 24. RAG Search API

### Endpoint

```http
POST /Documents/search
Content-Type: application/json
```

### Request model

```csharp
public class SearchRequest
{
    public string Question { get; set; } = string.Empty;
}
```

### Request example

```json
{
  "question": "How should an employee report sick leave?"
}
```

### Response example when relevant chunks are found

```json
{
  "Question": "How should an employee report sick leave?",
  "Answer": "The employee should notify the manager promptly and provide updates as needed.",
  "Sources": [
    {
      "fileName": "Sample_Employee_Leave_Attendance_Policy.pdf",
      "chunkIndex": 1,
      "score": 0.6421
    }
  ],
  "Timings": {
    "QuestionEmbedding": 18.2,
    "QdrantSearch": 23.1,
    "SimilarityFiltering": 0.4,
    "LlmGeneration": 950.5,
    "Total": 995.7
  }
}
```

### Response example when no relevant chunks are found

```json
{
  "Question": "What is the company maternity leave policy?",
  "Answer": "I could not find relevant information in the uploaded documents.",
  "Sources": [],
  "Timings": {
    "QuestionEmbedding": 18.2,
    "QdrantSearch": 23.1,
    "SimilarityFiltering": 0.4,
    "Total": 42.8
  }
}
```

## 25. Similarity Search and Filtering

The search flow does the following:

1. Generate embedding for the question.
2. Search Qdrant using `SearchSimilarChunksAsync`.
3. Keep up to 3 chunks.
4. Filter by minimum score of 0.50.
5. If no chunk survives the filter, skip the LLM call.

```csharp
const float minimumScore = 0.50f;

relevantChunks = relevantChunks
    .Where(chunk => chunk.Score >= minimumScore)
    .ToList();
```

This is the actual filtering rule in the controller.

## 26. Context Preparation

The chat service assembles the selected chunks into a prompt.

```csharp
var contextText = string.Join(
    "\n\n",
    context.Select((chunk, index) =>
        $"Source {index + 1}:\n{chunk.Text}"));
```

The prompt instructs the model to answer using only the supplied context and avoid hallucination.

## 27. LLM Answer Generation

The chat service posts to:

```http
POST http://localhost:11434/api/chat
```

Request body:

```json
{
  "model": "llama3.2:1b",
  "messages": [
    {
      "role": "user",
      "content": "You are a helpful document assistant. Answer the user's question using ONLY the provided context."
    }
  ],
  "stream": false
}
```

The response is parsed from `message.content` and returned to the caller.

## 28. Source Attribution

Each result includes source metadata from the retrieved chunk:

- fileName
- chunkIndex
- score

This metadata is returned as part of the search response so the caller can see which document chunk influenced the answer.

## 29. Request and Response Examples

### OCR image test

```http
POST /Documents/ocr-test
Content-Type: multipart/form-data
```

Example successful response:

```json
{
  "fileName": "scan.png",
  "extractedText": "This is OCR text from the uploaded image."
}
```

### OCR PDF test

```http
POST /Documents/ocr-pdf-test
Content-Type: multipart/form-data
```

Example successful response:

```json
{
  "fileName": "scan.pdf",
  "extractedText": "Page 1\nOCR text from page 1\nPage 2\nOCR text from page 2"
}
```

## 30. Performance Monitoring and Timings

The controller measures elapsed time with a Stopwatch and records a dictionary of timing stages in the response.

Timed values include:

- HashCalculation
- DuplicateCheck
- PreviousVersionLookup
- PdfTextExtraction
- PdfOcrExtraction
- ImageOcrExtraction
- TextChunking
- EmbeddingGeneration
- QdrantStorage
- PreviousVersionDeletion
- QuestionEmbedding
- QdrantSearch
- SimilarityFiltering
- LlmGeneration
- Total

These timings are also logged through ILogger.

## 31. Error Handling and Edge Cases

Current behavior in source code includes:

- Missing or empty file => 400 BadRequest with Please upload a document.
- Unsupported extension => 400 BadRequest with Only PDF, JPG and PNG files are supported.
- Empty extracted text => 400 BadRequest with No readable text found in the uploaded document.
- Empty question => 400 BadRequest with Please provide a question.
- No relevant chunks => fallback response instead of LLM generation
- Tesseract missing => FileNotFoundException
- Tesseract process failure => InvalidOperationException

The app does not currently include custom middleware for structured API errors.

## 32. Testing Scenarios

The repository does not include a dedicated automated test project, but the API is designed for these validation flows:

1. Upload a valid PDF and verify chunking and storage.
2. Upload the same PDF again and verify duplicate detection.
3. Upload a new version of the same file name and verify replacement.
4. Upload a scanned PDF and verify OCR fallback.
5. Upload a JPG or PNG and verify OCR extraction.
6. Ask a question with relevant context and verify answer + sources.
7. Ask a question with no relevant content and verify fallback answer.

## 33. Troubleshooting

### Qdrant is not reachable

Check that Qdrant is running on http://localhost:6333/.

### Ollama returns errors

Confirm the required models are installed:

```bash
ollama list
```

### Tesseract not found

Verify the executable is located at:

```text
C:\Program Files\Tesseract-OCR\tesseract.exe
```

### PDF extraction returns empty text

This is a real issue in the current implementation. The controller treats empty text as a trigger for OCR fallback.

### No retrieval results

Check that the Qdrant collection contains points and that the embedding dimension matches the model output size.

## 34. Interview Preparation: Important Concepts

This project demonstrates the following core concepts:

- Retrieval-Augmented Generation
- embedding-based semantic search
- text chunking and overlap
- duplicate detection using SHA-256
- OCR for scanned documents
- local LLM orchestration with Ollama
- vector database usage with Qdrant
- prompt grounding for answer generation

## 35. Future Enhancements

Based on the current code, practical next steps would be:

- fix PdfTextExtractor so it returns actual extracted page text
- initialize the Qdrant collection automatically if it does not exist
- centralize model names and endpoint URLs in configuration
- add structured logging and retry policies
- add typed DTOs for API responses
- add real integration tests for upload, OCR, and search flows
- persist document metadata beyond Qdrant payloads
- add health checks and monitoring

## 36. Known Implementation Caveats

This is a local proof-of-concept application, not a production-ready document AI platform.

The most important caveat is visible in PdfTextExtractor:

```csharp
return await Task.FromResult(string.Empty);
```

This means the PDF extraction path silently drops the readable text it collected from each page. That is why the upload controller falls back to OCR when the extracted text is empty. This should be fixed before relying on the PDF extraction path for production workloads.

## 37. Generative AI Learning Progress Audit

A comprehensive repository audit is available for the implemented GenAI/RAG features, evaluation pipeline, in-progress capabilities, and pending production/framework topics. The audit distinguishes integrated source-code implementation from functionality with recorded test evidence.

## 38. Mermaid Sequence Diagram: Full Upload Flow

```mermaid
sequenceDiagram
    participant User
    participant Controller as DocumentsController
    participant Hash as DocumentHashService
    participant Q as QdrantService
    participant Pdf as PdfTextExtractor
    participant OCR as TesseractOcrService
    participant Chunker as TextChunker
    participant Emb as OllamaEmbeddingService
    participant Ollama as Ollama

    User->>Controller: POST /Documents/upload
    Controller->>Hash: CalculateHashAsync(file stream)
    Hash-->>Controller: SHA-256 hash
    Controller->>Q: DocumentExistsAsync(hash)
    Q-->>Controller: bool exists

    alt Document already exists
        Controller-->>User: Duplicate response
    else New document
        Controller->>Q: GetDocumentIdByFileNameAsync(fileName)
        Q-->>Controller: existingDocumentId?

        alt File extension is .pdf
            Controller->>Pdf: ExtractTextAsync(pdfStream)
            Pdf-->>Controller: extractedText
            alt extractedText empty
                Controller->>OCR: ExtractTextFromPdfAsync(stream)
                OCR->>Ollama: Tesseract OCR on each page image
                Ollama-->>OCR: OCR output
                OCR-->>Controller: combined page text
            end
        else Image file
            Controller->>OCR: ExtractTextFromImageAsync(tempPath)
            OCR->>Ollama: Tesseract OCR
            Ollama-->>OCR: OCR output
            OCR-->>Controller: extractedText
        end

        Controller->>Chunker: ChunkText(extractedText)
        Chunker-->>Controller: chunks
        Controller->>Emb: GenerateEmbeddingsAsync(chunk texts)
        Emb->>Ollama: POST /api/embed
        Ollama-->>Emb: embeddings
        Emb-->>Controller: float[][]
        Controller->>Q: StoreChunksAsync(documentId, hash, fileName, texts, embeddings)
        Q-->>Controller: success

        opt Previous version exists
            Controller->>Q: DeleteDocumentChunksAsync(existingDocumentId)
            Q-->>Controller: success
        end

        Controller-->>User: upload result with timings
    end
```

## 39. Mermaid Sequence Diagram: Full Search Flow

```mermaid
sequenceDiagram
    participant User
    participant Controller as DocumentsController
    participant Emb as OllamaEmbeddingService
    participant Q as QdrantService
    participant Chat as OllamaChatService
    participant Ollama as Ollama

    User->>Controller: POST /Documents/search
    Controller->>Emb: GenerateEmbeddingsAsync([question])
    Emb->>Ollama: POST /api/embed
    Ollama-->>Emb: query embedding
    Emb-->>Controller: queryEmbedding
    Controller->>Q: SearchSimilarChunksAsync(queryEmbedding, topK: 3)
    Q-->>Controller: top chunks and payload
    Controller->>Controller: Filter score >= 0.50

    alt No relevant chunks
        Controller-->>User: fallback answer + empty sources
    else Relevant chunks found
        Controller->>Chat: GenerateAnswerAsync(question, relevantChunks)
        Chat->>Ollama: POST /api/chat
        Ollama-->>Chat: model answer
        Chat-->>Controller: generated answer
        Controller-->>User: answer + sources + timings
    end
```

## 40. Mermaid Diagram: End-to-End RAG Workflow

```mermaid
flowchart TD
    A["User uploads PDF or image"] --> B["DocumentsController.Upload"]
    B --> C["HashService.CalculateHashAsync"]
    C --> D["QdrantService.DocumentExistsAsync"]
    D --> E{"Existing content?"}
    E -->|Yes| F["Return duplicate response"]
    E -->|No| G["PdfTextExtractor or OCRService"]
    G --> H["TextChunker.ChunkText"]
    H --> I["OllamaEmbeddingService.GenerateEmbeddingsAsync"]
    I --> J["Ollama /api/embed"]
    J --> K["QdrantService.StoreChunksAsync"]
    K --> L[("Qdrant documents collection")]

    M["User asks a question"] --> N["DocumentsController.Search"]
    N --> O["OllamaEmbeddingService.GenerateEmbeddingsAsync"]
    O --> P["Ollama /api/embed"]
    P --> Q["QdrantService.SearchSimilarChunksAsync"]
    Q --> R["Filter score >= 0.50"]
    R --> S{"Relevant chunks found?"}
    S -->|No| T["Fallback answer"]
    S -->|Yes| U["OllamaChatService.GenerateAnswerAsync"]
    U --> V["Ollama /api/chat"]
    V --> W["Answer with source metadata"]
```

## 41. Summary

DocumentRAG is a compact local RAG application built in ASP.NET Core with Ollama and Qdrant. It demonstrates the full loop of document ingestion, OCR fallback, chunking, embedding generation, semantic retrieval, and grounded answer generation.

The code is useful as a learning project and a functional prototype, but it has a few concrete implementation caveats. The most important one is the PDF text extraction method returning an empty string, which means the upload path relies on OCR fallback for scanned PDFs.

## 42. Retrieval Pipeline v2: Hybrid Retrieval, Reranking, Evaluation, Providers

`/documents/search` and `/evaluation/*` now share one `RetrievalPipeline`, so evaluation measures exactly what users get.

```mermaid
flowchart LR
    Q[Question] --> RW[LLM query rewrite]
    Q --> V1[Vector top-N] & K1[BM25 top-N]
    RW --> V2[Vector top-N] & K2[BM25 top-N]
    V1 & K1 & V2 & K2 --> RRF[Weighted RRF]
    RRF --> RR{Reranker}
    RR -->|Baseline| CTX
    RR -->|LLM Gemma/Claude| CTX
    RR -->|Cross-Encoder FastAPI| CTX
    CTX[Parent context within word budget] --> GEN[Cited answer]
```

| Stage | Implementation | Config (`Rag` section) |
|---|---|---|
| Candidate retrieval | Vector search per query (original + rewritten), Qdrant `score_threshold` | `CandidateK`, `MinVectorScore` |
| Keyword retrieval | Qdrant full-text match for candidates, **BM25** ranking with collection-level IDF from the count API | `Bm25:*` |
| Fusion | Weighted Reciprocal Rank Fusion `Σ w / (k + rank)` | `Rrf:K`, `Rrf:VectorWeight`, `Rrf:KeywordWeight`, `RerankCandidateK` |
| Answerability gate | Best vector similarity must reach a threshold (keyword-only hits are not trusted) | `AnswerableVectorScore` |
| Reranking | `Baseline` \| `LLM` (batched 0-10 rubric) \| `CrossEncoder`; any failure falls back to fused order | `RerankingMode`, `MinRerankScore` |
| Context | Small-to-big: parents ordered by best child rank, deduplicated, word budget, child fallback | `UseParentContext`, `MaxContextWords` |
| Generation | Numbered sources, mandatory `[n]` citations, partial-answer rule | `Llm:Provider` |

Search request overrides: `rerankingMode`, `topK`, `includeDiagnostics` (returns fused candidates with per-retriever ranks/scores and reranker scores).

### LLM providers

`Llm:Provider` (generation, rewriting, LLM reranking) and `Llm:JudgeProvider` (evaluation judges) are each `Ollama` or `Claude`. Using Claude as the judge while generating with Gemma gives more trustworthy faithfulness/relevance numbers.

```powershell
dotnet user-secrets init
dotnet user-secrets set "Llm:Claude:ApiKey" "<your key>"   # or set ANTHROPIC_API_KEY
```

Claude defaults: model `claude-opus-5-5`, effort `low`, server-side refusal fallbacks enabled.

### Evaluation

| Endpoint | Purpose |
|---|---|
| `POST /evaluation/run` | One reranking mode (`rerankingMode`) |
| `POST /evaluation/compare` | Baseline vs LLM vs Cross-Encoder on **identical candidate sets** per question |
| `GET /evaluation/dataset/validate` | Checks every dataset label against the indexed chunks (stale quotes, documents not uploaded) |

Useful request fields: `topK`, `testCaseIds`, `rerankingModes`, `retrievalOnly` (skip generation and judges), `compareContextStrategies` (parent vs child context), and overrides `candidateK`, `rerankCandidateK`, `enableQueryRewriting`, `rewriteBelowVectorScore` (0 = always expand), `multiQueryCount`, `useKeywordSearch`, `useParentContext`.

#### Dataset

`Evaluation/rag-test-dataset.json` has 52 cases over 4 documents:

| Document | Source | Cases |
|---|---|---|
| `Sample_Employee_Leave_Attendance_Policy.pdf` | Your original upload | Leave, sickness, holidays, remote work |
| `Mixed_Text_and_Scanned_PDF_Test.pdf` | Your original upload (partly OCR) | Attendance, hours, onboarding |
| `Information_Security_Acceptable_Use_Policy.pdf` | `Evaluation/documents` | Passwords, devices, VPN, phishing, data |
| `Travel_and_Expense_Reimbursement_Policy.pdf` | `Evaluation/documents` | Approval, hotels, meals, claims, advances |

- **Phrasing:** questions are deliberately varied, from formal to informal ("can I plug my pen drive in?") and abbreviated ("is 2FA required?").
- **Cross-document:** some questions need evidence from two documents.
- **Overlapping topics:** passwords, travel and remote work appear in more than one document, so rerankers must separate close passages.
- **Unanswerable:** 4 cases (`"answerable": false`) where the only correct answer is "not found".

Cases are labelled with **evidence quotes** rather than chunk numbers:

```json
"expectedEvidence": [ { "sourceFile": "Travel_and_Expense_Reimbursement_Policy.pdf", "text": "INR 12 per kilometre" } ]
```

A retrieved chunk is relevant when it contains the quote, ignoring case, punctuation and spacing. Recall@K is the share of quotes found in the top K. Labels therefore survive changes to `Rag:Chunking`. The older `expectedRelevantChunks` labels still work.

Run `GET /evaluation/dataset/validate` after uploading or re-chunking. It caught one OCR misread on the first run: "public AI tools" was indexed as "public Al tools".

Unanswerable cases are excluded from retrieval averages and reported as `correctAbstentionRate`. `abstentionRate` is the share of *answerable* questions wrongly answered "not found".

#### Multi-query retrieval

`Rag:MultiQueryCount = N` generates N rephrasings of the question in one LLM call. Each rephrasing is searched with vector + BM25, and all lists are fused with weighted RRF next to the original question's lists. Variants that drift off-topic are rejected by the same guard as single rewrites. It uses the same adaptive trigger (`RewriteBelowVectorScore`).

Measured on the 52-case dataset (retrieval only, top 3, llama3.2:3b generating variants):

| Strategy | Cross-Encoder R@3 / MRR | Baseline R@3 / MRR | Candidate recall | Retrieval p50 |
|---|---|---|---|---|
| No expansion | 0.97 / 0.92 | 0.94 / 0.87 | 0.98 | 126 ms |
| **Adaptive rewrite (default)** | **0.97 / 0.92** | **0.96 / 0.86** | **1.00** | 833 ms |
| Always rewrite | 0.97 / 0.92 | 0.93 / 0.83 | 1.00 | 1,167 ms |
| Adaptive multi-query ×3 | 0.95 / 0.92 | 0.92 / 0.87 | 1.00 | 1,807 ms |
| Always multi-query ×3 | 0.95 / 0.92 | 0.91 / 0.86 | 1.00 | 2,461 ms |

**Conclusion: multi-query is off by default.**
- A single adaptive rewrite already reaches candidate recall 1.0.
- Extra variants add near-miss candidates that crowd relevant chunks out of the top 3. For example, "Is 2FA required?" pulled in travel chunks.
- Multi-query costs 1-2 s more per question.
- It is worth re-testing with a stronger rewriter (Claude) or a larger corpus, where candidate recall is below 1.

The dataset also shows that the Cross-Encoder beats Baseline on ranking (MRR 0.92 vs 0.86-0.87), which the old 5-case set could not show.

#### Regression tests

`tests/DocumentRAG.Tests` is an xUnit v3 project:

```powershell
dotnet test --filter "Category!=Evaluation"   # unit tests: metrics, RRF, rewrite drift guard, dataset file (no services)
dotnet test --filter "Category=Evaluation"    # live: dataset labels, retrieval + routing regression
$env:RAG_EVAL_FULL = "1"; dotnet test         # also answer quality with the LLM judges (slow)
```

- **Hosting:** the evaluation tests run the real app in-process (`WebApplicationFactory<Program>`) against local Qdrant, Ollama and the Cross-Encoder.
- **Setup:** they upload the PDFs in `Evaluation/documents`; duplicates are skipped by the API.
- **Missing services:** they are skipped, with the reason shown, when the services are down.
- **Thresholds:** in `tests/DocumentRAG.Tests/evaluation-thresholds.json`, set slightly below the measured baseline. Re-baseline them deliberately when you change models or chunking.

Metrics per mode: Precision@K, Recall@K, Hit Rate@K, MRR, nDCG@K, **candidate recall** (recall before reranking, the ceiling for any reranker), claim-level faithfulness score, answer relevance, answer correctness vs `expectedAnswer`, abstention rate, and latency average / p50 / p95 for end-to-end, rerank and generation.

The failure analyzer separates **candidate retrieval** misses (raise `CandidateK`) from **reranking** misses (the relevant chunk was a candidate but the reranker dropped it), and only flags precision below the achievable maximum.

> Changing `Rag:Chunking` changes child chunk indexes; re-label `Evaluation/rag-test-dataset.json` afterwards.

### Health

`GET /health` checks Qdrant, Ollama and the Cross-Encoder (the Cross-Encoder reports `Degraded`, not `Unhealthy`, because the pipeline falls back without it).

### Latency

| Setting | Default | Effect |
|---|---|---|
| `Llm:Ollama:KeepAlive` | `30m` | Keeps models loaded. Ollama's 5-minute default unloads gemma3 between questions, and reloading it costs 30-60 s. |
| `Llm:Ollama:WarmUpOnStartup` | `true` | Loads the chat and embedding models in the background at startup. |
| `Rag:RewriteBelowVectorScore` | `0.45` | Adaptive rewriting: the LLM rewrite (4-8 s) runs only when the original question retrieves poorly. `0` = always rewrite. |
| `Rag:ResponseCacheMinutes` | `10` | Identical questions are answered from memory (`X-Cache: HIT`). Cleared on every upload. `0` disables. |

Each Ollama call logs its load, prompt-reading and answer-writing time. On a 4 GB GPU, gemma3:4b runs about half on the CPU and writes about 4 tokens/s. The default chat model is therefore `llama3.2:3b` (80% on the GPU, about 19 tokens/s): generation p50 dropped from about 34 s to 2.2 s.

`llama3.2:3b` is a weaker query rewriter and judge. Two guards compensate:
- Rewrites that share no key term with a question of 2 or more key terms are rejected as topic drift ("learn Python?" -> "submit a leave request?").
- Workplace words (company, employee, policy...) classify a question without an LLM call.

For trustworthy evaluation metrics, set `Llm:JudgeProvider = Claude`.

## 43. Semantic Kernel (Section 6)

Semantic Kernel (SK) is Microsoft's .NET SDK for orchestrating LLMs. DocumentRAG uses it **on top of the existing pipeline**: same Qdrant collection, hybrid search, RRF, Cross-Encoder and parent context. SK adds plugins, prompt functions and function calling.

### 6.1 Fundamentals: what the kernel is

The **kernel** is a container of three things:

| Part | In DocumentRAG |
|---|---|
| **AI services** | `IChatCompletionService`: llama3.2:3b in Ollama, through SK's OpenAI connector (Ollama serves the OpenAI API at `/v1`) |
| **Plugins** (functions the kernel can run) | `Documents` (native C#) and `DocumentPrompts` (prompt templates) |
| **Filters** (middleware around function calls) | `ToolCallTraceFilter`: traces calls and limits tool rounds |

```mermaid
flowchart LR
    Q[Question] --> C[SemanticKernelController /sk]
    C --> S[SemanticKernelRagService]
    S --> K((Kernel))
    K --> AI[IChatCompletionService<br/>Ollama /v1, llama3.2:3b]
    K --> P1[Documents plugin<br/>search_documents, list_documents]
    K --> P2[DocumentPrompts plugin<br/>AnswerWithCitations, ClassifyQuestion]
    K --> F[ToolCallTraceFilter]
    P1 --> R[RetrievalPipeline<br/>vector + BM25 -> RRF -> Cross-Encoder -> parent context]
    R --> QD[(Qdrant)]
```

Configuration (`appsettings.json`, section `SemanticKernel`):

| Setting | Default | |
|---|---|---|
| `Endpoint` | `http://localhost:11434/v1` | Any OpenAI-compatible server |
| `ModelId` | empty = `Llm:Ollama:ChatModel` | Must support tool calling (llama3.2, qwen2.5, llama3.1...) |
| `MaxToolRounds` | 4 | Model-to-tool round trips before the loop is stopped |
| `PromptsDirectory` | `Prompts` | Where prompt-function plugins live |

### 6.2 Plugins and native functions

[DocumentSearchPlugin.cs](Services/SemanticKernel/DocumentSearchPlugin.cs) is a class whose methods carry `[KernelFunction]` and `[Description]`:

- `search_documents(query)` runs `RetrievalPipeline.RunAsync` and returns numbered passages (`[1] (file) text`). Numbers stay stable across several searches in one request (`AgentTrace`), so the model's citations map back to sources.
- `list_documents()` lists the uploaded files.

**The descriptions are prompt text.** The model reads them to decide whether to call a function and what to pass, so write them for the model, not for developers. `CancellationToken` parameters are injected by SK and are not shown to the model.

Inside the tool, the pipeline's own LLM rewrite is switched off: the model already chose the query. Weak matches (below `AnswerableVectorScore`) are returned with a "low-confidence" note instead of being hidden, so the model decides whether they answer the question.

### 6.3 Prompt functions

A prompt function is a template plus settings, stored as files:

```
Prompts/DocumentPrompts/
  AnswerWithCitations/  skprompt.txt  config.json    -> {{$question}}, {{$context}}
  ClassifyQuestion/     skprompt.txt  config.json    -> {{$question}}, JSON output
```

- **`skprompt.txt`:** uses `{{$variable}}` placeholders and `<message role="system|user">` blocks for chat roles.
- **`config.json`:** holds the description, default execution settings (`max_tokens`, `temperature`) and input variables.
- **Overriding settings:** `ClassifyQuestion` is called with `ResponseFormat = "json_object"` in `KernelArguments`, which overrides the defaults for that call. The result is **structured output** parsed into `QuestionClassification`.

### 6.4 Function calling

| Endpoint | Who decides what to search | Who runs the function |
|---|---|---|
| `POST /sk/answer` | Your code (always one search) | Your code: `kernel.InvokeAsync("Documents", "search_documents")`, then the `AnswerWithCitations` prompt function |
| `POST /sk/ask` `{"invocation":"auto"}` | **The model** | **SK**: `FunctionChoiceBehavior.Auto()` runs every requested call and loops until the model answers |
| `POST /sk/ask` `{"invocation":"manual"}` | **The model** | **Your loop**: `Auto(autoInvoke: false)`. The code reads `FunctionCallContent`, runs each call, and adds `FunctionResultContent` to the history |

- **Manual invocation** is the hook for approving calls, validating arguments, limits and logging; it is the bridge to agents.
- **Auto invocation** is less code; filters (`IAutoFunctionInvocationFilter`) give you the same hooks.
- **Tool scope:** only the `Documents` functions are offered as tools. The prompt functions are building blocks for your code.

Other endpoints: `GET /sk/plugins` (everything the kernel knows: functions, descriptions, parameters) and `POST /sk/classify`.

Observed with llama3.2:3b (2026-11-28; Ollama running on CPU only, so 50-150 s per question):

| Question | Model's tool call | Answer |
|---|---|---|
| "What is the mileage rate if I drive my own car?" (auto and manual) | `search_documents("mileage reimbursement rate for personal car")` | INR 12 per kilometre ✅ |
| "Is 2FA required?" | `search_documents("2FA requirement")` | Mandatory for email, VPN, cloud apps ✅ |
| "What is the capital of France?" | `search_documents("capital of France")` (unnecessary) | Paris, marked as general knowledge ✅ |
| "What is the company dress code?" | `search_documents("company dress code")` | ❌ Says "not stated", then infers a dress code from an unrelated security rule |

What the small model shows:
- **Good query writing:** the model writes better search queries than the user's own wording.
- **Weak citations:** it often drops the `[n]` citations.
- **Over-inference:** it reads too much into low-confidence passages.

That last point is the core trade-off of agentic RAG. The fixed `/documents/search` pipeline gates weak matches in code ("not found"). The agent hands that judgement to the model, which is only as reliable as the model. Stage 7 adds a verification step, or uses a stronger model such as Claude, to close that gap.

### 6.5 .NET integration

Registration in [Program.cs](Program.cs):

```csharp
builder.Services.AddOpenAIChatCompletion(modelId, openAIClient: new OpenAIClient(key, new() { Endpoint = ..., NetworkTimeout = ... }));
builder.Services.AddScoped<AgentTrace>();                       // per-request state
builder.Services.AddScoped<KernelPlugin>(sp => KernelPluginFactory.CreateFromObject(
    sp.GetRequiredService<DocumentSearchPlugin>(), "Documents")); // scoped: uses RetrievalPipeline
builder.Services.AddSingleton<KernelPlugin>(sp => new Kernel().CreatePluginFromPromptDirectory(dir, "DocumentPrompts"));
builder.Services.AddScoped<IAutoFunctionInvocationFilter, ToolCallTraceFilter>();
builder.Services.AddKernel();                                    // Kernel = services + all KernelPlugins + filters
```

Lessons learned while wiring it:
- **Plugin lifetime:** a plugin that uses scoped services must be registered as scoped. `AddKernel()` builds a transient kernel inside the request scope.
- **Deadlock:** don't create a `Kernel` from the service provider inside a `KernelPlugin` factory. The kernel resolves all `KernelPlugin`s, including the one being built, and the app deadlocks.
- **Timeout:** the OpenAI connector's default HTTP timeout is 100 s. Pass an `OpenAIClient` with `NetworkTimeout` for slow local models.

Tests:
- **Unit tests** in [SemanticKernelTests.cs](tests/DocumentRAG.Tests/Unit/SemanticKernelTests.cs), no LLM needed:
  - plugin metadata (what the model sees)
  - prompt files load with their variables
  - the template renders
  - the manual function-calling loop, using a scripted fake `IChatCompletionService`
- **Live tests** (`Category=Evaluation`):
  - function calling must call `search_documents` and answer "12" for the mileage question
  - classification must return parseable JSON with the right category

### 6.6 Semantic Kernel vs LangGraph

LangGraph (Python/JS, from LangChain) models an application as a **graph**:
- **State:** a typed dictionary passed through the graph.
- **Nodes:** functions that read and update the state.
- **Edges:** fixed transitions.
- **Conditional edges:** a routing function picks the next node from the state.
- **Cycles:** allowed, which is how agents loop.
- **Checkpoints:** persist the state, giving memory, pause/resume and human-in-the-loop.

DocumentRAG's `/documents/search` flow as a LangGraph graph:

```mermaid
flowchart LR
    S([start]) --> RET[retrieve]
    RET -->|top score < 0.45| CLS[classify]
    RET -->|answerable| RR[rerank]
    CLS -->|general| GEN[general answer]
    CLS -->|company| RR
    RR --> CTX[build context] --> ANS[answer]
    ANS -->|not grounded| RET
    ANS --> E([end])
    GEN --> E
```

| | Semantic Kernel | LangGraph |
|---|---|---|
| Language | C#, Python, Java | Python, JS/TS |
| Core abstraction | Kernel + plugins (functions) | State graph (nodes, edges) |
| Control flow | Your code, or the model through function calling; Agent / Process frameworks for multi-step | Explicit graph with conditional edges and cycles |
| State | `ChatHistory`, `KernelArguments`, your own classes | One typed state object, checkpointed |
| Routing | `if`/`switch` in code, or the model choosing tools | Conditional edges (routing functions) |
| Human-in-the-loop | Filters / manual invocation | Interrupts on checkpoints |
| Best fit | .NET apps, enterprise integration, DI-first | Complex, explicit multi-step agent workflows |

The same ideas appear in both. Your controller's `if` logic is a hand-written graph. Function calling is a two-node loop: the model node, then the tool node, back to the model. SK's manual invocation loop is exactly that cycle written in C#.

### Interview questions

1. **What is a Semantic Kernel plugin?** A named group of functions, either native C# methods (`[KernelFunction]`) or prompt templates. The kernel exposes them to your code and, with function calling, to the model.
2. **Native vs prompt function?** Native functions run code (search, databases, APIs). Prompt functions run an LLM with a template and settings. Both are invoked the same way through `kernel.InvokeAsync`.
3. **How does function calling work?** The tool schemas (names, descriptions, JSON-schema parameters) go to the model. The model replies with a function-call request instead of text. The app runs the function, appends the result to the chat history, and calls the model again, until it answers in text.
4. **Auto vs manual invocation?** Auto: SK runs the calls and loops for you. Manual: the model's requests come back to your code, which decides whether and how to run them. Use manual for approval, validation or custom control flow.
5. **Why do descriptions matter?** They are the only thing the model knows about a tool. Vague descriptions lead to wrong or missing calls.
6. **What are filters?** Middleware around function invocation, prompt rendering or auto-invocation. Used for logging, authorization, caching, limits and PII redaction.
7. **How do you test SK code without an LLM?** Test plugin metadata and prompt rendering directly, and replace `IChatCompletionService` with a scripted fake to test orchestration loops deterministically.
8. **SK vs LangGraph?** SK is function- and plugin-centric and .NET-first; LangGraph is an explicit state graph with conditional edges, cycles and checkpoints. Both express the same agent loop.

