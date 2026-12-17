import { Component, OnDestroy, OnInit } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FlowPilotApiService, ShadowEvaluation, ShadowSummary } from './flowpilot-api.service';

/**
 * Steps 6-7: shadow mode dashboard. The AI reviewed the procurement desk silently; here we see how often
 * it agreed with the human, and every disagreement to investigate (sometimes the human was wrong).
 */
@Component({
  selector: 'app-shadow-page',
  imports: [DatePipe],
  templateUrl: './shadow-page.component.html',
  styleUrl: './shadow-page.component.css'
})
export class ShadowPageComponent implements OnInit, OnDestroy {
  summaries: ShadowSummary[] = [];
  evaluations: ShadowEvaluation[] = [];
  filter: 'all' | 'disagree' = 'all';
  message = '';
  error = '';
  opened: number | null = null;

  private refresh: ReturnType<typeof setInterval> | null = null;

  constructor(private api: FlowPilotApiService) {}

  get shown(): ShadowEvaluation[] {
    if (this.filter === 'disagree') {
      return this.evaluations.filter(e => e.outcome === 'FalseApproval' || e.outcome === 'FalseRejection');
    }
    return this.evaluations;
  }

  ngOnInit(): void {
    this.load();
    this.refresh = setInterval(() => this.load(), 10000);
  }

  ngOnDestroy(): void {
    if (this.refresh) {
      clearInterval(this.refresh);
    }
  }

  sync(): void {
    this.api.shadowSync().subscribe({
      next: reply => (this.message = `${reply.queued} requests queued. ${reply.message}`),
      error: error => (this.error = error.error?.error ?? 'Could not start. Is the Procurement app running?')
    });
  }

  toggle(id: number): void {
    this.opened = this.opened === id ? null : id;
  }

  /** The snapshot the AI saw, pretty-printed. */
  pretty(json: string): string {
    try {
      return JSON.stringify(JSON.parse(json), null, 2);
    } catch {
      return json;
    }
  }

  private load(): void {
    this.api.shadowSummary().subscribe({
      next: summaries => {
        this.summaries = summaries;
        this.error = '';
      },
      error: () => (this.error = 'Could not load the dashboard. Is the .NET app running, and are you a developer, admin or manager?')
    });
    this.api.shadowEvaluations().subscribe({ next: list => (this.evaluations = list), error: () => {} });
  }
}
