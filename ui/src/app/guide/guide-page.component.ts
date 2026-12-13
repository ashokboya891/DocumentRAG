import { Component, OnInit } from '@angular/core';
import { AgentApiService, RouteInfo } from '../agent-api.service';

/** Explains how the router chooses an agent: the same list the API uses. */
@Component({
  selector: 'app-guide-page',
  templateUrl: './guide-page.component.html',
  styleUrl: './guide-page.component.css'
})
export class GuidePageComponent implements OnInit {
  routes: RouteInfo[] = [];

  constructor(private api: AgentApiService) {}

  ngOnInit(): void {
    this.api.routes().subscribe(routes => (this.routes = routes));
  }

  get automatic(): RouteInfo[] {
    return this.routes.filter(route => route.inAuto);
  }

  get byHandOnly(): RouteInfo[] {
    return this.routes.filter(route => !route.inAuto);
  }
}
