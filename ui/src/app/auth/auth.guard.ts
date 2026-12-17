import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { map } from 'rxjs/operators';
import { AuthService } from './auth.service';

/**
 * Route guard: signed in, and (if the route lists roles) one of those roles.
 * Usage in app.routes.ts: canActivate: [authGuard], data: { roles: ['developer', 'admin'] }
 * This only hides pages. The API checks the same roles again.
 */
export const authGuard: CanActivateFn = route => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const roles: string[] = route.data['roles'] ?? [];

  return auth.ensureSignedIn().pipe(
    map(signedIn => {
      if (!signedIn) {
        return router.createUrlTree(['/login'], { queryParams: { back: route.url.join('/') } });
      }

      if (roles.length > 0 && !auth.hasRole(...roles)) {
        return router.createUrlTree(['/flowpilot']);
      }

      return true;
    })
  );
};
