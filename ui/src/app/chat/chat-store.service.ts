import { Injectable } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { AgentApiService, RoutedReply, WorkflowRun } from '../agent-api.service';

/** One bubble in the chat. */
export interface ChatMessage {
  role: 'user' | 'assistant';
  text: string;
  reply?: RoutedReply;
  run?: WorkflowRun;
  error?: string;
  waiting?: boolean;
  startedAt?: number;
  showWhy?: boolean;
  showSteps?: boolean;
}

/** One conversation in the history. Its id is also the session id the server uses for follow-ups. */
export interface Conversation {
  id: string;
  title: string;
  createdAt: number;
  messages: ChatMessage[];
}

/** "employee" and "dev" keep separate histories. */
export type ChatWindow = 'employee' | 'dev';

interface WindowState {
  conversations: Conversation[];
  currentId: string;
}

const MaxConversations = 20;
const FinishedStatuses = ['Completed', 'Cancelled', 'TimedOut', 'Failed'];

/**
 * Keeps the chats ALIVE while you move between pages, and saves them in the browser (localStorage),
 * so they survive a refresh and closing the browser.
 *
 * Why a service: a page component is destroyed when you navigate away, and everything inside it with it.
 * A service ("providedIn: 'root'") is created once and lives as long as the app is open.
 */
@Injectable({ providedIn: 'root' })
export class ChatStoreService {
  private windows = new Map<ChatWindow, WindowState>();
  private polling = new Set<string>();

  constructor(private api: AgentApiService) {}

  // ---------------- Reading ----------------

  conversations(window: ChatWindow): Conversation[] {
    return this.state(window).conversations;
  }

  current(window: ChatWindow): Conversation {
    const state = this.state(window);

    for (const conversation of state.conversations) {
      if (conversation.id === state.currentId) {
        return conversation;
      }
    }

    // Nothing selected (or it was deleted): start a new one.
    return this.newChat(window);
  }

  /** True while the current chat waits for an answer. */
  isBusy(window: ChatWindow): boolean {
    for (const message of this.current(window).messages) {
      if (message.waiting) {
        return true;
      }
    }
    return false;
  }

  // ---------------- Changing ----------------

  newChat(window: ChatWindow): Conversation {
    const state = this.state(window);

    // Reuse an empty chat instead of piling up empty ones.
    for (const conversation of state.conversations) {
      if (conversation.messages.length === 0) {
        state.currentId = conversation.id;
        this.save(window);
        return conversation;
      }
    }

    const conversation: Conversation = {
      id: crypto.randomUUID().replace(/-/g, ''),
      title: 'New chat',
      createdAt: Date.now(),
      messages: []
    };

    state.conversations.unshift(conversation); // newest first

    // Keep the history small: forget the oldest chats.
    while (state.conversations.length > MaxConversations) {
      state.conversations.pop();
    }

    state.currentId = conversation.id;
    this.save(window);
    return conversation;
  }

  open(window: ChatWindow, id: string): void {
    this.state(window).currentId = id;
    this.save(window);
  }

  remove(window: ChatWindow, id: string): void {
    const state = this.state(window);
    state.conversations = state.conversations.filter(conversation => conversation.id !== id);

    if (state.currentId === id) {
      state.currentId = '';
    }

    this.save(window);
  }

  /** Sends a message in the current chat. The answer lands in the store, even if you left the page. */
  send(window: ChatWindow, text: string, userId: string, mode: string): void {
    const conversation = this.current(window);

    if (conversation.messages.length === 0) {
      conversation.title = text.length > 40 ? text.substring(0, 40) + '…' : text;
    }

    conversation.messages.push({ role: 'user', text });

    const answer: ChatMessage = { role: 'assistant', text: '', waiting: true, startedAt: Date.now() };
    conversation.messages.push(answer);
    this.save(window);

    // The conversation id is the session id: the server remembers the last answer for follow-ups.
    this.api.ask(text, conversation.id, userId, mode).subscribe({
      next: reply => {
        answer.waiting = false;
        answer.reply = reply;

        if (reply.result) {
          answer.text = reply.result.answer;
        } else if (reply.run) {
          answer.run = reply.run;
          answer.text = window === 'dev'
            ? `Working on it in the background (ticket ${reply.run.id})…`
            : 'This takes a few minutes. I will show the result here when it is ready.';
          this.watch(window, answer);
        }

        this.save(window);
      },
      error: (error: HttpErrorResponse) => {
        answer.waiting = false;
        answer.error = this.describe(error);
        this.save(window);
      }
    });
  }

  cancelRun(message: ChatMessage): void {
    if (message.run) {
      this.api.cancelWorkflow(message.run.id).subscribe();
    }
  }

  /** Call after changing a message in the page (e.g. opening "Why this agent?"), to keep it saved. */
  save(window: ChatWindow): void {
    try {
      localStorage.setItem(this.storageKey(window), JSON.stringify(this.state(window)));
    } catch {
      // Storage full or blocked: the chat still works, it just isn't saved.
    }
  }

  // ---------------- Inside ----------------

  private state(window: ChatWindow): WindowState {
    let state = this.windows.get(window);

    if (!state) {
      state = this.load(window);
      this.windows.set(window, state);
    }

    return state;
  }

  /** Reads the saved history once, when the app starts. */
  private load(window: ChatWindow): WindowState {
    let state: WindowState = { conversations: [], currentId: '' };

    try {
      const saved = localStorage.getItem(this.storageKey(window));
      if (saved) {
        state = JSON.parse(saved) as WindowState;
      }
    } catch {
      // Broken data: start with an empty history.
    }

    for (const conversation of state.conversations) {
      for (const message of conversation.messages) {
        // A question that was waiting when the page was closed will never get its answer.
        if (message.waiting) {
          message.waiting = false;
          message.error = 'No answer: the page was closed or refreshed while waiting. Please ask again.';
        }

        // A background job keeps running on the server: keep watching it.
        if (message.run && !FinishedStatuses.includes(message.run.status)) {
          setTimeout(() => this.watch(window, message));
        }
      }
    }

    return state;
  }

  /** 7.6: ask the background job for its progress every 3 seconds until it finishes. */
  private watch(window: ChatWindow, message: ChatMessage): void {
    if (!message.run || this.polling.has(message.run.id)) {
      return;
    }

    const id = message.run.id;
    this.polling.add(id);

    const poll = setInterval(() => {
      this.api.workflow(id).subscribe({
        next: run => {
          message.run = run;

          if (FinishedStatuses.includes(run.status)) {
            clearInterval(poll);
            this.polling.delete(id);

            if (run.result) {
              message.text = run.result.answer;
            } else {
              message.text = `The background job ended: ${run.status}. ${run.error ?? ''}`;
            }
          }

          this.save(window);
        },
        error: (error: HttpErrorResponse) => {
          // 404: the server restarted and forgot the job.
          if (error.status === 404) {
            clearInterval(poll);
            this.polling.delete(id);
            message.error = 'The background job is no longer known (the server was restarted).';
            this.save(window);
          }
        }
      });
    }, 3000);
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

  private storageKey(window: ChatWindow): string {
    return `policy-assistant.chats.${window}`;
  }
}
