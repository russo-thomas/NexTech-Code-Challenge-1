import { AsyncPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  BehaviorSubject,
  Subject,
  catchError,
  debounceTime,
  filter,
  map,
  of,
  startWith,
  switchMap,
} from 'rxjs';
import { StoriesService } from './stories.service';
import { PagedResult, Story } from './story.model';

export const PAGE_SIZE = 20;
export const SEARCH_DEBOUNCE_MS = 300;

interface StoryQuery {
  page: number;
  search: string;
}

type ViewModel =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; result: PagedResult<Story> };

@Component({
  selector: 'app-stories-page',
  imports: [AsyncPipe, DatePipe],
  templateUrl: './stories-page.component.html',
  styleUrl: './stories-page.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StoriesPageComponent {
  private readonly api = inject(StoriesService);
  private readonly query$ = new BehaviorSubject<StoryQuery>({
    page: 1,
    search: '',
  });
  private readonly searchInput$ = new Subject<string>();
  readonly skeletonRows = [1, 2, 3, 4, 5];

  /** switchMap cancels in-flight requests, so a slow old response can never overwrite a newer one. */
  readonly vm$ = this.query$.pipe(
    switchMap(({ page, search }) =>
      this.api.getStories(page, PAGE_SIZE, search).pipe(
        map((result): ViewModel => ({ status: 'ready', result })),
        startWith<ViewModel>({ status: 'loading' }),
        catchError(() => of<ViewModel>({ status: 'error' })),
      ),
    ),
  );

  constructor() {
    this.searchInput$
      .pipe(
        debounceTime(SEARCH_DEBOUNCE_MS),
        map((term) => term.trim()),
        filter((term) => term !== this.query$.value.search),
        takeUntilDestroyed(),
      )
      .subscribe((search) => this.query$.next({ page: 1, search })); // a new search always restarts at page 1
  }

  onSearch(term: string): void {
    this.searchInput$.next(term);
  }

  clearSearch(searchInput: HTMLInputElement): void {
    searchInput.value = '';
    this.onSearch('');
    searchInput.focus();
  }

  goToPage(page: number): void {
    this.query$.next({ ...this.query$.value, page });
  }

  retry(): void {
    this.query$.next({ ...this.query$.value });
  }
}
