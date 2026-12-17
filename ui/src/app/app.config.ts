import { ApplicationConfig, provideZoneChangeDetection } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';

import { routes } from './app.routes';
import { authInterceptor } from './auth/auth.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    // withComponentInputBinding: a route's "data" fills the page's @Input()s (used for devMode).
    provideRouter(routes, withComponentInputBinding()),
    // The interceptor adds the signed-in user's token to FlowPilot calls.
    provideHttpClient(withInterceptors([authInterceptor]))
  ]
};
