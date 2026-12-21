export interface Story {
  id: number;
  title: string;
  /** Null for text-only posts such as Ask HN. */
  url: string | null;
  author: string;
  postedAt: string;
  discussionUrl: string;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}
