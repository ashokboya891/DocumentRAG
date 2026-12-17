import { Component } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './auth/auth.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.component.html',
  styleUrl: './app.component.css'
})
export class AppComponent {
  constructor(public auth: AuthService, private router: Router) {
    // After a page reload: sign in again quietly with the stored refresh token (if any).
    this.auth.ensureSignedIn().subscribe();
  }

  signOut(): void {
    this.auth.logout();
    this.router.navigate(['/login']);
  }
}
