import { Routes } from '@angular/router';
import { ChatPageComponent } from './chat/chat-page.component';
import { ApprovalsPageComponent } from './approvals/approvals-page.component';
import { GuidePageComponent } from './guide/guide-page.component';

export const routes: Routes = [
  { path: '', component: ChatPageComponent, title: 'Policy Assistant' },
  { path: 'approvals', component: ApprovalsPageComponent, title: 'Approvals' },
  { path: 'how-it-decides', component: GuidePageComponent, title: 'How it decides' },
  { path: '**', redirectTo: '' }
];
