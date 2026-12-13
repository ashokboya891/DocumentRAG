import { Component, OnDestroy, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Subject, Subscription, debounceTime, distinctUntilChanged, switchMap, of, catchError } from 'rxjs';
import { AgentApiService, RouteDecision, RouteInfo, RoutedReply, WorkflowRun } from '../agent-api.service';

/** One bubble in the chat. */
interface ChatMessage {
  role: 'user' | 'assistant';
  text: string;
  reply?: RoutedReply;
  run?: WorkflowRun;
  error?: string;
  waiting?: boolean;
  showWhy?: boolean;
  showSteps?: boolean;
}

const FinishedStatuses = ['Completed', 'Cancelled', 'TimedOut', 'Failed'];

@Component({
  selector: 'app-chat-page',
  imports: [FormsModule, RouterLink],
  templateUrl: './chat-page.component.html',
  styleUrl: './chat-page.component.css'
})
export class ChatPageComponent implements OnInit, OnDestroy {
  messages: ChatMessage[] = [];
  routes: RouteInfo[] = [];

  draft = '';
  mode = 'auto';
  userId = 'demo-user';
  busy = false;
  waitedSeconds = 0;

  /** The router's guess while you type (rules only, no LLM). */
  preview: RouteDecision | null = null;

  /** One chat = one session id, so follow-ups ("how much is that…") work. */
  private sessionId = crypto.randomUUID().replace(/-/g, '');

  private typing = new Subject<string>();
  private subscriptions = new Subscription();
  private timer: ReturnType<typeof setInterval> | null = null;
  private polls: ReturnType<typeof setInterval>[] = [];

  constructor(private api: AgentApiService) {}

  ngOnInit(): void {
    this.subscriptions.add(
      this.api.routes().subscribe(routes => (this.routes = routes))
    );

    // Live preview: 300 ms after you stop typing, ask the router which agent it would pick.
    this.subscriptions.add(
      this.typing
        .pipe(
          debounceTime(300),
          distinctUntilChanged(),
          switchMap(text => {
            if (text.trim().length < 3) {
              return of(null);
            }
            return this.api.preview(text).pipe(catchError(() => of(null)));
          })
        )
        .subscribe(decision => (this.preview = decision))
    );
  }

  ngOnDestroy(): void {
    this.subscriptions.unsubscribe();
    this.stopTimer();

    for (const poll of this.polls) {
      clearInterval(poll);
    }
  }

  onTyping(text: string): void {
    this.typing.next(text);
  }

  /** Fill the box with an example question. */
  useExample(route: RouteInfo): void {
    this.draft = route.example;
    this.onTyping(this.draft);
  }

  nameOf(agent: string): string {
    for (const route of this.routes) {
      if (route.agent === agent) {
        return `${route.name} (${route.lesson})`;
      }
    }
    return agent;
  }

  send(): void {
    const text = this.draft.trim();

    if (text.length === 0 || this.busy) {
      return;
    }

    this.messages.push({ role: 'user', text });
    const answer: ChatMessage = { role: 'assistant', text: '', waiting: true };
    this.messages.push(answer);

    this.draft = '';
    this.preview = null;
    this.busy = true;
    this.startTimer();

    this.api.ask(text, this.sessionId, this.userId, this.mode).subscribe({
      next: reply => {
        answer.waiting = false;
        answer.reply = reply;

        if (reply.result) {
          answer.text = reply.result.answer;
        } else if (reply.run) {
          // A background job: show its ticket and keep checking on it.
          answer.run = reply.run;
          answer.text = `Working on it in the background (ticket ${reply.run.id})…`;
          this.watch(answer, reply.run.id);
        }

        this.done();
      },
      error: (error: HttpErrorResponse) => {
        answer.waiting = false;
        answer.error = this.describe(error);
        this.done();
      }
    });
  }

  cancelRun(message: ChatMessage): void {
    if (message.run) {
      this.api.cancelWorkflow(message.run.id).subscribe();
    }
  }

  seconds(ms: number): string {
    return (ms / 1000).toFixed(1);
  }

  /** 7.6: ask the background job for its progress every 3 seconds until it finishes. */
  private watch(message: ChatMessage, id: string): void {
    const poll = setInterval(() => {
      this.api.workflow(id).subscribe(run => {
        message.run = run;

        if (FinishedStatuses.includes(run.status)) {
          clearInterval(poll);

          if (run.result) {
            message.text = run.result.answer;
          } else {
            message.text = `The background job ended: ${run.status}. ${run.error ?? ''}`;
          }
        }
      });
    }, 3000);

    this.polls.push(poll);
  }

  private describe(error: HttpErrorResponse): string {
    if (error.status === 0 || error.status === 504) {
      return 'The API is not reachable. Is the .NET app running on https://localhost:7145?';
    }
    if (typeof error.error === 'string' && error.error.length > 0) {
      return `${error.status}: ${error.error}`;
    }
    return `${error.status}: ${error.message}`;
  }

  private done(): void {
    this.busy = false;
    this.stopTimer();
  }

  private startTimer(): void {
    this.waitedSeconds = 0;
    this.timer = setInterval(() => this.waitedSeconds++, 1000);
  }

  private stopTimer(): void {
    if (this.timer) {
      clearInterval(this.timer);
      this.timer = null;
    }
  }
}
