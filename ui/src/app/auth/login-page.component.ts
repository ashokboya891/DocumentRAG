import { Component } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { AuthService } from './auth.service';

/** Step 1: sign in or create an account. Demo people: asha, ravi, priya, kiran, meena, admin (password Demo@12345). */
@Component({
  selector: 'app-login-page',
  imports: [FormsModule],
  templateUrl: './login-page.component.html',
  styleUrl: './login-page.component.css'
})
export class LoginPageComponent {
  mode: 'login' | 'register' = 'login';
  userName = '';
  displayName = '';
  password = '';
  busy = false;
  error = '';

  readonly demoUsers = [
    { id: 'asha', note: 'requester' },
    { id: 'ravi', note: 'requester' },
    { id: 'priya', note: 'procurement reviewer' },
    { id: 'kiran', note: 'finance reviewer' },
    { id: 'meena', note: 'manager' },
    { id: 'admin', note: 'admin + developer' }
  ];

  constructor(public auth: AuthService, private router: Router, private route: ActivatedRoute) {}

  useDemo(id: string): void {
    this.mode = 'login';
    this.userName = id;
    this.password = 'Demo@12345';
  }

  submit(): void {
    this.busy = true;
    this.error = '';

    const call = this.mode === 'login'
      ? this.auth.login(this.userName, this.password)
      : this.auth.register(this.userName, this.displayName, this.password);

    call.subscribe({
      next: () => {
        this.busy = false;
        const back = this.route.snapshot.queryParamMap.get('back');
        this.router.navigateByUrl('/' + (back || 'flowpilot'));
      },
      error: (error: HttpErrorResponse) => {
        this.busy = false;
        if (error.status === 429) {
          this.error = 'Too many tries. Wait a minute.';
        } else {
          this.error = error.error?.error ?? 'Could not sign in. Is the .NET app running?';
        }
      }
    });
  }

  logout(): void {
    this.auth.logout();
  }
}
