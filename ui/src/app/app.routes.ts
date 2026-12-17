import { Routes } from '@angular/router';
import { ChatPageComponent } from './chat/chat-page.component';
import { ApprovalsPageComponent } from './approvals/approvals-page.component';
import { GuidePageComponent } from './guide/guide-page.component';
import { AdminPageComponent } from './admin/admin-page.component';
import { LoginPageComponent } from './auth/login-page.component';
import { authGuard } from './auth/auth.guard';
import { AssistantPageComponent } from './flowpilot/assistant-page.component';
import { ShadowPageComponent } from './flowpilot/shadow-page.component';

/**
 * Three kinds of people, three windows:
 *   /        EMPLOYEE:  just ask, the router decides the rest.
 *   /admin   ADMIN:     upload and remove the company's policy documents.
 *   /dev     DEVELOPER: the same chat plus the inside view, approvals and the routing guide.
 * FlowPilot-lite (needs sign-in; the API checks the same roles again):
 *   /login             sign in / create an account
 *   /flowpilot         Procurement assistant (any signed-in user)
 *   /flowpilot/shadow  shadow mode dashboard (developer, admin, manager)
 * "data: { devMode }" is passed to ChatPageComponent's @Input() devMode (withComponentInputBinding).
 */
export const routes: Routes = [
  { path: '', component: ChatPageComponent, data: { devMode: false }, title: 'Policy Assistant' },
  { path: 'admin', component: AdminPageComponent, title: 'Company documents' },
  { path: 'dev', component: ChatPageComponent, data: { devMode: true }, title: 'Developer console' },
  { path: 'dev/approvals', component: ApprovalsPageComponent, title: 'Approvals' },
  { path: 'dev/how-it-decides', component: GuidePageComponent, title: 'How it decides' },
  { path: 'login', component: LoginPageComponent, title: 'Sign in' },
  { path: 'flowpilot', component: AssistantPageComponent, canActivate: [authGuard], title: 'Procurement assistant' },
  {
    path: 'flowpilot/shadow',
    component: ShadowPageComponent,
    canActivate: [authGuard],
    data: { roles: ['developer', 'admin', 'manager'] },
    title: 'Shadow mode'
  },
  { path: '**', redirectTo: '' }
];
