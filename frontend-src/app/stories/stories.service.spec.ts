import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { StoriesService } from './stories.service';

describe('StoriesService', () => {
  let service: StoriesService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(StoriesService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('requests the page and page size', () => {
    service.getStories(2, 20, '').subscribe();

    const req = http.expectOne((r) => r.url === '/api/stories');
    expect(req.request.params.get('page')).toBe('2');
    expect(req.request.params.get('pageSize')).toBe('20');
    expect(req.request.params.has('search')).toBe(false);
    req.flush({ items: [], page: 2, pageSize: 20, totalCount: 0, totalPages: 0 });
  });

  it('includes the search term when provided', () => {
    service.getStories(1, 20, 'angular').subscribe();

    const req = http.expectOne((r) => r.url === '/api/stories');
    expect(req.request.params.get('search')).toBe('angular');
    req.flush({ items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });
  });
});
