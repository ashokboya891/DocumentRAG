import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { throwError } from 'rxjs';
import { catchError, switchMap } from 'rxjs/operators';
import { AuthService } from './auth.service';

/** Only these calls carry the token. Login/refresh themselves never do. */
function needsToken(request: HttpRequest<unknown>): boolean {
  return request.url.startsWith('/flowpilot') || request.url === '/auth/me' || request.url.startsWith('/auth/users');
}

/**
 * Adds "Authorization: Bearer <token>" to FlowPilot calls.
 * If the server says 401 (token expired), it refreshes ONCE and retries; if that fails, back to login.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!needsToken(request)) {
    return next(request);
  }

  const auth = inject(AuthService);
  const router = inject(Router);

  const withToken = (token: string | null) =>
    token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;

  return auth.ensureSignedIn().pipe(
    switchMap(() => next(withToken(auth.token))),
    catchError((error: HttpErrorResponse) => {
      if (error.status !== 401) {
        return throwError(() => error);
      }

      return auth.forceRefresh().pipe(
        switchMap(ok => {
          if (!ok) {
            router.navigate(['/login']);
            return throwError(() => error);
          }
          return next(withToken(auth.token));
        })
      );
    })
  );
};
