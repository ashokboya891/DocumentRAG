import { Component, Input, OnDestroy, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subject, Subscription, debounceTime, distinctUntilChanged, switchMap, of, catchError } from 'rxjs';
import { AgentApiService, RouteDecision, RouteInfo } from '../agent-api.service';
import { ChatMessage, ChatStoreService, ChatWindow, Conversation } from './chat-store.service';

/**
 * The chat SCREEN. It only shows things: the chats themselves live in ChatStoreService,
 * so they survive moving to another page, a refresh, and closing the browser.
 */
@Component({
  selector: 'app-chat-page',
  imports: [FormsModule, RouterLink],
  templateUrl: './chat-page.component.html',
  styleUrl: './chat-page.component.css'
})
export class ChatPageComponent implements OnInit, OnDestroy {
  /**
   * Set from the route (app.routes.ts): false on "/" (employees), true on "/dev" (developers).
   * Employees never choose an agent: the router decides everything.
   */
  @Input() devMode = false;

  routes: RouteInfo[] = [];

  draft = '';
  mode = 'auto';
  userId = 'demo-user';

  /** The router's guess while you type (developers only; rules only, no LLM). */
  preview: RouteDecision | null = null;

  /** Ticks every second, so "Thinking… 12 s" counts up. */
  now = Date.now();

  private typing = new Subject<string>();
  private subscriptions = new Subscription();
  private clock: ReturnType<typeof setInterval> | null = null;

  constructor(private api: AgentApiService, private store: ChatStoreService) {}

  /** Employee and developer keep separate histories. */
  get window(): ChatWindow {
    return this.devMode ? 'dev' : 'employee';
  }

  get conversation(): Conversation {
    return this.store.current(this.window);
  }

  get history(): Conversation[] {
    return this.store.conversations(this.window);
  }

  get busy(): boolean {
    return this.store.isBusy(this.window);
  }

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

    this.clock = setInterval(() => (this.now = Date.now()), 1000);
  }

  ngOnDestroy(): void {
    // Only the screen goes away. A question still waiting keeps going inside the store.
    this.subscriptions.unsubscribe();

    if (this.clock) {
      clearInterval(this.clock);
    }
  }

  // ---------------- History sidebar ----------------

  newChat(): void {
    this.store.newChat(this.window);
    this.draft = '';
    this.preview = null;
  }

  open(conversation: Conversation): void {
    this.store.open(this.window, conversation.id);
  }

  remove(conversation: Conversation, event: Event): void {
    event.stopPropagation(); // don't also open it
    this.store.remove(this.window, conversation.id);
  }

  // ---------------- Chat ----------------

  onTyping(text: string): void {
    if (this.devMode) {
      this.typing.next(text);
    }
  }

  useExample(route: RouteInfo): void {
    this.draft = route.example;
    this.onTyping(this.draft);
  }

  send(): void {
    const text = this.draft.trim();

    if (text.length === 0 || this.busy) {
      return;
    }

    // Employees always get "auto": the router decides which agent answers.
    let mode = 'auto';

    if (this.devMode) {
      mode = this.mode;
    }

    this.store.send(this.window, text, this.userId, mode);
    this.draft = '';
    this.preview = null;
  }

  cancelRun(message: ChatMessage): void {
    this.store.cancelRun(message);
  }

  toggleWhy(message: ChatMessage): void {
    message.showWhy = !message.showWhy;
    this.store.save(this.window);
  }

  toggleSteps(message: ChatMessage): void {
    message.showSteps = !message.showSteps;
    this.store.save(this.window);
  }

  // ---------------- Display helpers ----------------

  waitedSeconds(message: ChatMessage): number {
    if (!message.startedAt) {
      return 0;
    }
    return Math.max(0, Math.floor((this.now - message.startedAt) / 1000));
  }

  nameOf(agent: string): string {
    for (const route of this.routes) {
      if (route.agent === agent) {
        return `${route.name} (${route.lesson})`;
      }
    }
    return agent;
  }

  seconds(ms: number): string {
    return (ms / 1000).toFixed(1);
  }

  /** Words an employee understands, instead of the internal status names. */
  statusText(status: string): string {
    if (!this.devMode) {
      if (status === 'Queued' || status === 'Running') {
        return 'Working on it…';
      }
      if (status === 'Completed') {
        return 'Done';
      }
    }
    return status;
  }

  /**
   * True only when the agent really PROPOSED an action (a file move or a request) that waits for approval,
   * not for every answer of the file or tools agent.
   */
  proposedAction(message: ChatMessage): boolean {
    const steps = message.reply?.result?.steps ?? [];

    for (const step of steps) {
      const result = step.result ?? '';

      // The exact words the tools use when they create an approval request.
      const plannedMove = step.detail.startsWith('propose_move') && result.startsWith('Planned:');
      const waitingRequest = step.detail.startsWith('submit_request') && result.includes('WAITING FOR HUMAN APPROVAL');

      if (step.kind === 'tool' && (plannedMove || waitingRequest)) {
        return true;
      }
    }

    return false;
  }

  errorText(message: ChatMessage): string {
    if (this.devMode) {
      return message.error ?? '';
    }
    return 'Sorry, something went wrong. Please try again in a moment.';
  }
}
