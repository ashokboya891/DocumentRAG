import { Routes } from '@angular/router';
import { ChatPageComponent } from './chat/chat-page.component';
import { ApprovalsPageComponent } from './approvals/approvals-page.component';
import { GuidePageComponent } from './guide/guide-page.component';
import { AdminPageComponent } from './admin/admin-page.component';

/**
 * Three kinds of people, three windows:
 *   /        EMPLOYEE:  just ask, the router decides the rest.
 *   /admin   ADMIN:     upload and remove the company's policy documents.
 *   /dev     DEVELOPER: the same chat plus the inside view, approvals and the routing guide.
 * "data: { devMode }" is passed to ChatPageComponent's @Input() devMode (withComponentInputBinding).
 */
export const routes: Routes = [
  { path: '', component: ChatPageComponent, data: { devMode: false }, title: 'Policy Assistant' },
  { path: 'admin', component: AdminPageComponent, title: 'Company documents' },
  { path: 'dev', component: ChatPageComponent, data: { devMode: true }, title: 'Developer console' },
  { path: 'dev/approvals', component: ApprovalsPageComponent, title: 'Approvals' },
  { path: 'dev/how-it-decides', component: GuidePageComponent, title: 'How it decides' },
  { path: '**', redirectTo: '' }
];
