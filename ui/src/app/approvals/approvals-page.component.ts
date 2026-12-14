import { Component, OnDestroy, OnInit } from '@angular/core';
import { DatePipe } from '@angular/common';
import { AgentApiService, Approvals } from '../agent-api.service';

/**
 * 7.4 Human in the loop: the agent only PROPOSES actions (like "submit a leave request").
 * Nothing happens until a person approves it here.
 */
@Component({
  selector: 'app-approvals-page',
  imports: [DatePipe],
  templateUrl: './approvals-page.component.html',
  styleUrl: './approvals-page.component.css'
})
export class ApprovalsPageComponent implements OnInit, OnDestroy {
  approvals: Approvals = { pending: [], decided: [] };
  error = '';

  /** What the last decision did, e.g. "Moved 12 of 12 files." */
  lastOutcome = '';

  private refresh: ReturnType<typeof setInterval> | null = null;

  constructor(private api: AgentApiService) {}

  ngOnInit(): void {
    this.load();
    this.refresh = setInterval(() => this.load(), 5000);
  }

  ngOnDestroy(): void {
    if (this.refresh) {
      clearInterval(this.refresh);
    }
  }

  decide(id: string, approve: boolean): void {
    this.api.decide(id, approve).subscribe({
      next: decided => {
        if (decided.outcome) {
          this.lastOutcome = decided.outcome;
        } else {
          this.lastOutcome = decided.approved ? 'Approved.' : 'Rejected: nothing was done.';
        }
        this.load();
      },
      error: () => (this.error = 'Could not save the decision (already decided?).')
    });
  }

  private load(): void {
    this.api.approvals().subscribe({
      next: approvals => {
        this.approvals = approvals;
        this.error = '';
      },
      error: () => (this.error = 'The API is not reachable. Is the .NET app running?')
    });
  }
}
