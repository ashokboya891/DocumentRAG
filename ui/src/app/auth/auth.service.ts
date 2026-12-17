import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, of } from 'rxjs';
import { catchError, map, shareReplay, tap } from 'rxjs/operators';

export interface UserInfo {
  id: string;
  displayName: string;
  roles: string[];
}

export interface AuthResult {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  user: UserInfo;
}

const REFRESH_KEY = 'flowpilot.refreshToken';

/**
 * Step 1: login.
 * - Access token (JWT, 15 min): kept in MEMORY only, sent with every /flowpilot call.
 * - Refresh token (7 days): kept in localStorage so a page reload keeps you signed in.
 *   (A production app would put it in an httpOnly cookie, where JavaScript cannot read it.)
 * The UI hides menus by role, but the SERVER decides: every endpoint checks the token again.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  user: UserInfo | null = null;

  private accessToken: string | null = null;
  private expiresAt = 0;
  private refreshing: Observable<boolean> | null = null;

  constructor(private http: HttpClient) {}

  get token(): string | null {
    return this.accessToken;
  }

  hasRole(...roles: string[]): boolean {
    if (!this.user) {
      return false;
    }
    return roles.some(role => this.user!.roles.includes(role));
  }

  login(userName: string, password: string): Observable<UserInfo> {
    return this.http.post<AuthResult>('/auth/login', { userName, password }).pipe(
      tap(result => this.keep(result)),
      map(result => result.user)
    );
  }

  register(userName: string, displayName: string, password: string): Observable<UserInfo> {
    return this.http.post<AuthResult>('/auth/register', { userName, displayName, password }).pipe(
      tap(result => this.keep(result)),
      map(result => result.user)
    );
  }

  logout(): void {
    const refreshToken = localStorage.getItem(REFRESH_KEY);
    if (refreshToken) {
      this.http.post('/auth/logout', { refreshToken }).subscribe({ error: () => {} });
    }
    this.clear();
  }

  /**
   * True when we hold a valid access token, getting a new one with the refresh token if needed.
   * Several callers at once share ONE refresh call (the old refresh token works only once).
   */
  ensureSignedIn(): Observable<boolean> {
    if (this.accessToken && Date.now() < this.expiresAt - 30_000) {
      return of(true);
    }

    const refreshToken = localStorage.getItem(REFRESH_KEY);
    if (!refreshToken) {
      return of(false);
    }

    if (!this.refreshing) {
      this.refreshing = this.http.post<AuthResult>('/auth/refresh', { refreshToken }).pipe(
        tap(result => this.keep(result)),
        map(() => true),
        catchError(() => {
          this.clear();
          return of(false);
        }),
        tap(() => (this.refreshing = null)),
        shareReplay(1)
      );
    }

    return this.refreshing;
  }

  /** After a 401: the access token is no longer accepted, so force a refresh. */
  forceRefresh(): Observable<boolean> {
    this.accessToken = null;
    return this.ensureSignedIn();
  }

  private keep(result: AuthResult): void {
    this.accessToken = result.accessToken;
    this.expiresAt = new Date(result.accessTokenExpiresAt).getTime();
    this.user = result.user;
    localStorage.setItem(REFRESH_KEY, result.refreshToken);
  }

  private clear(): void {
    this.accessToken = null;
    this.expiresAt = 0;
    this.user = null;
    localStorage.removeItem(REFRESH_KEY);
  }
}
