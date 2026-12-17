import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { AgentResult } from '../agent-api.service';

/** An action the agent prepared. Nothing happens until the user confirms. */
export interface ActionProposal {
  id: string;
  operation: string;
  requestId: number;
  requestTitle: string;
  decision: string;
  reason: string;
  requestVersion: number;
  status: string;
  resultMessage: string;
  createdAt: string;
  expiresAt: string;
  finishedAt: string | null;
}

export interface DiscoveredOperation {
  operationId: string;
  method: string;
  path: string;
  summary: string;
  allowed: boolean;
  write: boolean;
}

export interface ShadowSummary {
  promptVersion: string;
  total: number;
  compared: number;
  agree: number;
  falseApprovals: number;
  falseRejections: number;
  deferred: number;
  waitingForHuman: number;
  agreementPercent: number | null;
}

export interface ShadowEvaluation {
  id: number;
  requestId: number;
  stage: string;
  contentVersion: number;
  snapshotJson: string;
  snapshotHash: string;
  aiDecision: string;
  aiReasons: string;
  checkedBy: string;
  promptVersion: string;
  model: string;
  evaluatedAt: string;
  humanDecision: string | null;
  humanReason: string | null;
  humanDecidedBy: string | null;
  humanDecidedAt: string | null;
  outcome: string;
}

/** FlowPilot-lite calls. The auth interceptor adds the user's token to each of them. */
@Injectable({ providedIn: 'root' })
export class FlowPilotApiService {
  constructor(private http: HttpClient) {}

  ask(question: string): Observable<AgentResult> {
    return this.http.post<AgentResult>('/flowpilot/ask', { question });
  }

  proposals(): Observable<ActionProposal[]> {
    return this.http.get<ActionProposal[]>('/flowpilot/proposals');
  }

  confirm(id: string): Observable<ActionProposal> {
    return this.http.post<ActionProposal>(`/flowpilot/proposals/${id}/confirm`, {});
  }

  cancel(id: string): Observable<ActionProposal> {
    return this.http.post<ActionProposal>(`/flowpilot/proposals/${id}/cancel`, {});
  }

  tools(): Observable<DiscoveredOperation[]> {
    return this.http.get<DiscoveredOperation[]>('/flowpilot/tools');
  }

  shadowSummary(): Observable<ShadowSummary[]> {
    return this.http.get<ShadowSummary[]>('/flowpilot/shadow/summary');
  }

  shadowEvaluations(): Observable<ShadowEvaluation[]> {
    return this.http.get<ShadowEvaluation[]>('/flowpilot/shadow/evaluations');
  }

  shadowSync(): Observable<{ queued: number; message: string }> {
    return this.http.post<{ queued: number; message: string }>('/flowpilot/shadow/sync', {});
  }
}
