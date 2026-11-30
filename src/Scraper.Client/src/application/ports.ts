import type {
  Crawl,
  CrawlDetail,
  DeadLetter,
  DocumentDetail,
  DocumentLinks,
  DocumentListItem,
  DocumentVersion,
  DocumentVersionSummary,
  Health,
  Paged,
  PageStatus,
  RawPage,
  SearchHit,
  Session,
  Site,
  StartCrawlInput,
} from '../domain/models';

/** Ports: the application layer depends on these interfaces; infrastructure implements them. */
export interface AuthPort {
  login(email: string, password: string): Promise<Session>;
  /** Restores a session from the refresh cookie. Resolves null when there is none. */
  refresh(): Promise<Session | null>;
  logout(): Promise<void>;
  onSessionExpired(handler: () => void): void;
}

export interface CrawlPort {
  listSites(): Promise<Site[]>;
  listCrawls(page: number, pageSize: number): Promise<Paged<Crawl>>;
  getCrawl(id: string): Promise<CrawlDetail>;
  startCrawl(input: StartCrawlInput): Promise<Crawl>;
}

export interface DocumentQuery {
  site?: string;
  status?: PageStatus;
  q?: string;
  page: number;
  pageSize: number;
}

export interface DocumentPort {
  list(query: DocumentQuery): Promise<Paged<DocumentListItem>>;
  get(id: string): Promise<DocumentDetail>;
  versions(id: string): Promise<DocumentVersionSummary[]>;
  version(id: string, versionNo: number): Promise<DocumentVersion>;
  links(id: string): Promise<DocumentLinks>;
  raw(id: string): Promise<RawPage>;
  search(q: string, site: string | undefined, page: number, pageSize: number): Promise<Paged<SearchHit>>;
}

export interface OperationsPort {
  health(): Promise<Health>;
  listDeadLetters(page: number, pageSize: number): Promise<Paged<DeadLetter>>;
  retryDeadLetter(id: string): Promise<DeadLetter>;
}

export interface Ports {
  auth: AuthPort;
  crawls: CrawlPort;
  documents: DocumentPort;
  operations: OperationsPort;
}
