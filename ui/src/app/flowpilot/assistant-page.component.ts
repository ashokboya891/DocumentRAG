import { Component, OnInit } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { AgentResult } from '../agent-api.service';
import { AuthService } from '../auth/auth.service';
import { ActionProposal, DiscoveredOperation, FlowPilotApiService } from './flowpilot-api.service';

/**
 * Steps 3-5: ask about purchase requests. The agent reads the Procurement app AS YOU (your token).
 * When you ask it to approve / send back / reject, it only PREPARES the action: you confirm it here.
 */
@Component({
  selector: 'app-assistant-page',
  imports: [FormsModule, DatePipe],
  templateUrl: './assistant-page.component.html',
  styleUrl: './assistant-page.component.css'
})
export class AssistantPageComponent implements OnInit {
  question = '';
  busy = false;
  error = '';
  result: AgentResult | null = null;
  showSteps = false;
  proposals: ActionProposal[] = [];
  tools: DiscoveredOperation[] = [];

  constructor(public auth: AuthService, private api: FlowPilotApiService) {}

  get examples(): string[] {
    if (this.auth.hasRole('procurement-reviewer', 'finance-reviewer', 'manager')) {
      return ['What is waiting for my review?', 'Show me request 11', 'Who decided request 2 and why?', 'Send back request 12: say who needs it'];
    }
    return ['Show my purchase requests', 'Why was request 2 returned?', 'Show me request 1'];
  }

  ngOnInit(): void {
    this.loadProposals();

    if (this.auth.hasRole('developer', 'admin')) {
      this.api.tools().subscribe({ next: tools => (this.tools = tools), error: () => (this.tools = []) });
    }
  }

  ask(text?: string): void {
    if (text) {
      this.question = text;
    }
    if (!this.question.trim()) {
      return;
    }

    this.busy = true;
    this.error = '';
    this.result = null;

    this.api.ask(this.question).subscribe({
      next: result => {
        this.result = result;
        this.busy = false;
        this.loadProposals();
      },
      error: (error: HttpErrorResponse) => {
        this.busy = false;
        this.error = error.error?.error ?? 'The assistant did not answer. Are both apps (DocumentRAG and ProcurementDemo) running?';
      }
    });
  }

  confirm(proposal: ActionProposal): void {
    this.api.confirm(proposal.id).subscribe({ next: () => this.loadProposals(), error: () => this.loadProposals() });
  }

  cancel(proposal: ActionProposal): void {
    this.api.cancel(proposal.id).subscribe({ next: () => this.loadProposals(), error: () => this.loadProposals() });
  }

  /** {"message":"Request 11: Approve recorded..."} -> the sentence. */
  readable(message: string): string {
    try {
      const parsed = JSON.parse(message);
      return parsed.message ?? parsed.error ?? message;
    } catch {
      return message;
    }
  }

  private loadProposals(): void {
    this.api.proposals().subscribe({ next: list => (this.proposals = list), error: () => {} });
  }
}
