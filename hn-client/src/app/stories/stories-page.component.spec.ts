import { TestBed, ComponentFixture } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { SEARCH_DEBOUNCE_MS, StoriesPageComponent } from './stories-page.component';
import { StoriesService } from './stories.service';
import { PagedResult, Story } from './story.model';

const story = (id: number, url: string | null): Story => ({
  id,
  title: `Story ${id}`,
  url,
  author: 'alice',
  postedAt: '2026-01-01T00:00:00Z',
  discussionUrl: `https://news.ycombinator.com/item?id=${id}`,
});

const pageOf = (page: number, totalPages: number, items: Story[]): PagedResult<Story> => ({
  items,
  page,
  pageSize: 20,
  totalCount: totalPages * 20,
  totalPages,
});

class FakeStoriesService {
  calls: { page: number; pageSize: number; search: string }[] = [];
  response$: Observable<PagedResult<Story>> = of(
    pageOf(1, 3, [story(1, 'https://example.com/1'), story(2, null)]),
  );

  getStories(page: number, pageSize: number, search: string) {
    this.calls.push({ page, pageSize, search });
    return this.response$;
  }
}

describe('StoriesPageComponent', () => {
  let fixture: ComponentFixture<StoriesPageComponent>;
  let api: FakeStoriesService;

  const el = () => fixture.nativeElement as HTMLElement;
  const query = <T extends Element>(selector: string) => el().querySelector<T>(selector);

  async function render() {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(() => {
    api = new FakeStoriesService();
    TestBed.configureTestingModule({
      imports: [StoriesPageComponent],
      providers: [{ provide: StoriesService, useValue: api }],
    });
    fixture = TestBed.createComponent(StoriesPageComponent);
  });

  it('loads the first page on init', async () => {
    await render();
    expect(api.calls).toEqual([{ page: 1, pageSize: 20, search: '' }]);
  });

  it('renders a link only for stories that have a url', async () => {
    await render();

    const items = el().querySelectorAll('[data-test="story"]');
    expect(items.length).toBe(2);

    const linked = items[0].querySelector<HTMLAnchorElement>('a.title');
    expect(linked?.getAttribute('href')).toBe('https://example.com/1');

    expect(items[1].querySelector('a.title')).toBeNull();
    expect(items[1].querySelector('span.title')?.textContent).toContain('Story 2');
    expect(items[1].textContent).toContain('(no link)');
  });

  it('disables Previous on the first page and enables Next', async () => {
    await render();

    expect(query<HTMLButtonElement>('[data-test="prev"]')?.disabled).toBe(true);
    expect(query<HTMLButtonElement>('[data-test="next"]')?.disabled).toBe(false);
    expect(query('[data-test="page-info"]')?.textContent).toContain('Page 1 of 3');
  });

  it('requests the next page when Next is clicked', async () => {
    await render();

    query<HTMLButtonElement>('[data-test="next"]')!.click();

    expect(api.calls.at(-1)).toEqual({ page: 2, pageSize: 20, search: '' });
  });

  it('debounces search input and resets to page 1', async () => {
    await render();
    query<HTMLButtonElement>('[data-test="next"]')!.click(); // move to page 2 first

    const input = query<HTMLInputElement>('input[type="search"]')!;
    input.value = 'ang';
    input.dispatchEvent(new Event('input'));
    input.value = 'angular';
    input.dispatchEvent(new Event('input'));

    await new Promise((resolve) => setTimeout(resolve, SEARCH_DEBOUNCE_MS + 100));

    const searchCalls = api.calls.filter((c) => c.search !== '');
    expect(searchCalls).toEqual([{ page: 1, pageSize: 20, search: 'angular' }]);
  });

  it('clears the search and restores the unfiltered stories', async () => {
    await render();
    const input = query<HTMLInputElement>('input[type="search"]')!;
    input.value = 'angular';
    input.dispatchEvent(new Event('input'));
    await new Promise((resolve) => setTimeout(resolve, SEARCH_DEBOUNCE_MS + 100));

    query<HTMLButtonElement>('[data-test="clear-search"]')!.click();
    await new Promise((resolve) => setTimeout(resolve, SEARCH_DEBOUNCE_MS + 100));

    expect(input.value).toBe('');
    expect(api.calls.at(-1)).toEqual({ page: 1, pageSize: 20, search: '' });
  });

  it('shows an empty state when nothing matches', async () => {
    api.response$ = of(pageOf(1, 0, []));
    await render();

    expect(query('[data-test="empty"]')).not.toBeNull();
    expect(query<HTMLButtonElement>('[data-test="next"]')?.disabled).toBe(true);
  });

  it('retries the request from the error state', async () => {
    api.response$ = throwError(() => new Error('boom'));
    await render();

    expect(el().textContent).toContain("Couldn't load stories");
    expect(api.calls).toHaveLength(1);

    api.response$ = of(pageOf(1, 1, [story(1, null)]));
    query<HTMLButtonElement>('[data-test="retry"]')!.click();
    await render();

    expect(api.calls).toHaveLength(2);
    expect(el().textContent).not.toContain("Couldn't load stories");
    expect(el().querySelectorAll('[data-test="story"]').length).toBe(1);
  });
});
