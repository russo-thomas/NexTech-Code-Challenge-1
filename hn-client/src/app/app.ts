import { Component, signal } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import {StoriesPageComponent} from './stories/stories-page.component';


@Component({
  imports: [RouterOutlet, StoriesPageComponent],
  selector: 'app-root',
  styleUrl: './app.css',
  //templateUrl: './app.html',
  template: `<app-stories-page />`,
})
export class App {
  protected readonly title = signal('hn-client');
}
