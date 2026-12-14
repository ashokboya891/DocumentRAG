import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

// ---- The shapes the .NET API returns (camelCase JSON) ----

/** One line of an agent's diary: what it did, and what came back. */
export interface AgentStep {
  number: number;
  kind: string;
  detail: string;
  result: string | null;
  atMs: number;
}

export interface AgentSource {
  citation: number;
  fileName: string;
  chunkIndex: number;
  parentChunkIndex: number;
}

/** What every agent returns. */
export interface AgentResult {
  topic: string;
  answer: string;
  steps: AgentStep[];
  sources: AgentSource[];
  llmCalls: number;
  elapsedMs: number;
  extra: unknown;
}

/** One rule the router checked. */
export interface RouteCheck {
  rule: string;
  agent: string;
  matched: boolean;
  explanation: string;
}

/** Which agent the router chose, and why. */
export interface RouteDecision {
  agent: string;
  reason: string;
  question: string;
  original: string | null;
  checks: RouteCheck[];
}

/** A background job (7.6 autonomous workflow). */
export interface WorkflowRun {
  id: string;
  goal: string;
  status: string;
  error: string | null;
  result: AgentResult | null;
  progress: AgentStep[];
}

/** What POST /agents/ask returns: the decision + the answer, or a background run to watch. */
export interface RoutedReply {
  decision: RouteDecision;
  result: AgentResult | null;
  run: WorkflowRun | null;
}

/** An agent the router can choose (for the dropdown and the guide page). */
export interface RouteInfo {
  agent: string;
  lesson: string;
  name: string;
  whenToUse: string;
  example: string;
  inAuto: boolean;
}

export interface PendingAction {
  id: string;
  type: string;
  details: string;
  createdAt: string;
}

export interface DecidedAction {
  action: PendingAction;
  approved: boolean;
  decidedAt: string;
  /** For a file move (7.10): what really happened, e.g. "Moved 12 of 12 files." */
  outcome?: string | null;
}

/** One uploaded company document (admin page). */
export interface StoredDocument {
  documentId: string;
  fileName: string;
  chunks: number;
}

/** What POST /documents/upload returns. */
export interface UploadResult {
  message?: string;
  fileName?: string;
  totalChunks?: number;
  previousVersionReplaced?: boolean;
  storedInQdrant: boolean;
}

export interface Approvals {
  pending: PendingAction[];
  decided: DecidedAction[];
}

/**
 * Every call the UI makes to the .NET API.
 * "/agents/..." and "/documents/..." go through the Angular dev proxy (proxy.conf.json) to https://localhost:7145.
 */
@Injectable({ providedIn: 'root' })
export class AgentApiService {
  constructor(private http: HttpClient) {}

  /** The front door: the router picks the agent and runs it (can take about a minute). */
  ask(message: string, sessionId: string, userId: string, mode: string): Observable<RoutedReply> {
    return this.http.post<RoutedReply>('/agents/ask', { message, sessionId, userId, mode });
  }

  /** Which agent WOULD answer? Rules only, no LLM: instant. */
  preview(question: string): Observable<RouteDecision> {
    return this.http.post<RouteDecision>('/agents/route', { question });
  }

  routes(): Observable<RouteInfo[]> {
    return this.http.get<RouteInfo[]>('/agents/routes');
  }

  workflow(id: string): Observable<WorkflowRun> {
    return this.http.get<WorkflowRun>(`/agents/autonomous/${id}`);
  }

  cancelWorkflow(id: string): Observable<unknown> {
    return this.http.delete(`/agents/autonomous/${id}`);
  }

  approvals(): Observable<Approvals> {
    return this.http.get<Approvals>('/agents/approvals');
  }

  decide(id: string, approve: boolean): Observable<DecidedAction> {
    return this.http.post<DecidedAction>(`/agents/approvals/${id}`, { approve });
  }

  // ---- Admin: the company's documents ----

  documents(): Observable<StoredDocument[]> {
    return this.http.get<StoredDocument[]>('/documents');
  }

  /** Read the file, cut it into chunks, embed them and store them in Qdrant (can take a while). */
  upload(file: File): Observable<UploadResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<UploadResult>('/documents/upload', form);
  }

  deleteDocument(documentId: string): Observable<unknown> {
    return this.http.delete(`/documents/${documentId}`);
  }

  /** Start fresh: removes every document. The server insists on the confirm word. */
  deleteAllDocuments(): Observable<{ deletedChunks: number }> {
    return this.http.delete<{ deletedChunks: number }>('/documents?confirm=DELETE-ALL');
  }
}
