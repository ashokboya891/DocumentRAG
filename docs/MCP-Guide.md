# Stage 8: MCP (Model Context Protocol)

Branch `feature/mcp` (from `feature/flowpilot-lite`). Code in [Services/Mcp/](../Services/Mcp/), settings in the `Mcp` section of [appsettings.json](../appsettings.json).

## What is MCP?

An open standard for connecting AI apps to tools and data. Think **USB-C for AI**:
write a tool once as an **MCP server**, and every **MCP host** (Claude Code, Claude Desktop, VS Code, Cursor, your own agent) can use it.

| Role | What it is | Here |
|---|---|---|
| Host | The AI app the user talks to | Claude Code, or our `/agents/mcp` agent |
| Client | One connection from a host to one server | [McpClientHub](../Services/Mcp/McpClientHub.cs) |
| Server | A program that offers tools, resources, prompts | `/mcp` in this app, or `npx @modelcontextprotocol/server-filesystem` |

A server can offer three things:

| Feature | Who decides to use it | Here |
|---|---|---|
| **Tools** | The model | `search_documents`, `list_documents` |
| **Resources** | The host / user (loaded as context) | `docs://documents`, `docs://documents/{fileName}` |
| **Prompts** | The user (a slash command in Claude Code) | `policy_question`, `summarize_document` |

Messages are JSON-RPC 2.0 over one of two transports: **stdio** (the host starts the server as a child process) or **Streamable HTTP** (the server has a URL).

```mermaid
sequenceDiagram
    participant H as Host (Claude Code)
    participant S as DocumentRAG /mcp
    H->>S: initialize (versions, capabilities)
    H->>S: tools/list
    S-->>H: search_documents, list_documents (+ JSON schemas)
    Note over H: user asks a policy question,<br/>the model picks search_documents
    H->>S: tools/call search_documents {"query": "hotel limit"}
    S-->>H: [1] (Travel_Policy.pdf) ...
    Note over H: the model answers, citing [1]
```

## Part A: this app as an MCP server

[DocumentMcpServer.cs](../Services/Mcp/DocumentMcpServer.cs): attributes turn plain C# methods into MCP tools, resources and prompts.
The tools call the same [DocumentSearchPlugin](../Services/SemanticKernel/DocumentSearchPlugin.cs) as Semantic Kernel, so it is one retrieval pipeline with three ways in: SK, agents and MCP.

- Transport: Streamable HTTP, **stateless** (each POST is a normal request with its own DI scope).
- Only **reading** tools are exposed, marked `ReadOnly`, so hosts can trust them more.
- Auth: `Mcp:Server:RequireAuthorization` = true needs a FlowPilot JWT (`Authorization: Bearer ...`). It is turned off in Development.

### Connect Claude Code

Start the app (`dotnet run --launch-profile http`, which needs Qdrant + Ollama for real searches), then:

```powershell
claude mcp add --transport http documentrag http://localhost:5017/mcp
```

Inside Claude Code, `/mcp` shows the server and its tools. Ask "What is the hotel limit in the travel policy?" and Claude calls `search_documents`. The prompts show up as `/mcp__documentrag__policy_question`.

With auth on, add the token: `claude mcp add --transport http documentrag http://localhost:5017/mcp --header "Authorization: Bearer <access token>"`.

### Try it without an AI: MCP Inspector

```powershell
npx @modelcontextprotocol/inspector
```

Choose "Streamable HTTP" with URL `http://localhost:5017/mcp`, then **List Tools** and **Run Tool**.

## Part B: this app as an MCP client

[McpClientHub](../Services/Mcp/McpClientHub.cs) connects to the servers in `Mcp:Clients`, and [McpAgent](../Services/Mcp/McpAgent.cs) gives their tools to an Agent Framework agent next to our own tools.
An `McpClientTool` **is** an `AIFunction`, so the agent cannot tell a remote tool from a local one.

```json
"Clients": {
  "filesystem": {
    "Transport": "stdio",
    "Command": "npx",
    "Arguments": [ "-y", "@modelcontextprotocol/server-filesystem@<version>", "{ContentRoot}/Evaluation/documents/source" ],
    "AllowedTools": []
  },
  "documentrag-self": { "Enabled": false, "Transport": "http", "Url": "http://localhost:5017/mcp" }
}
```

- `filesystem` starts the official filesystem server (Node.js is required). It can only see the folder given in its arguments.
- `documentrag-self` connects the app to **its own** `/mcp` endpoint. Turn it on to watch both halves talk to each other.

### Safety rules (in code, not in the prompt)

1. **Allow-list.** With `AllowedTools` empty, only tools the server marks `readOnlyHint: true` are used. Any tool that can write, move or delete must be named in `AllowedTools` on purpose ([McpClientHub.Decide](../Services/Mcp/McpClientHub.cs)).
2. **Tool results are data.** The instructions say so, and the same number guard as Stage 7 blocks any number that no tool returned.
3. **Size limit.** A result longer than `MaxToolResultChars` is cut.
4. **Isolation.** A server that is down only removes its own tools; it is retried on the next request.
5. **Names.** Tools are renamed `<server>__<tool>`, so two servers cannot both own `search_documents`.

### Endpoints

```http
### Which servers are connected, which tools are allowed and why
GET http://localhost:5017/agents/mcp/servers

### Ask the MCP agent
POST http://localhost:5017/agents/mcp
Content-Type: application/json

{ "question": "Which files are in the documents folder, and what does the travel policy say about hotels?" }
```

The response is the usual `AgentResult`: the `steps` show every MCP `tools/call`, and `extra.mcpTools` lists the tools the agent was given.

## MCP compared with what came before

| | Semantic Kernel plugin / AIFunction | MCP |
|---|---|---|
| Where the tool lives | Inside this app | In any process, local or remote |
| Who can use it | Only this app | Any MCP host |
| Adding a tool to the agent | New code + deploy | One configuration entry |
| Tool discovery | At compile time | At run time (`tools/list`) |
