import type {
  AiUsageReport,
  ChunkDetail,
  EmbeddingMap,
  AskMode,
  AskResponse,
  GraphNodeHit,
  Subgraph,
  ActivityEvent,
  Change,
  ChangeKind,
  Crawl,
  CrawlDetail,
  DeadLetter,
  DocumentDetail,
  DocumentDiff,
  DocumentLinks,
  DocumentListItem,
  DocumentVersion,
  DocumentVersionSummary,
  Health,
  Job,
  JobQuery,
  Paged,
  PageStatus,
  RawPage,
  SearchHit,
  Session,
  Site,
  StartCrawlInput,
  Throughput,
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

export interface TrackingPort {
  throughput(minutes: number, bucketSeconds: number): Promise<Throughput>;
  jobs(query: JobQuery): Promise<Paged<Job>>;
  activity(take: number, types: string[]): Promise<ActivityEvent[]>;
  changes(kind: ChangeKind, site: string | undefined, page: number, pageSize: number): Promise<Paged<Change>>;
  diff(id: string, from?: number, to?: number): Promise<DocumentDiff>;
}

export interface AiPort {
  ask(question: string, mode: AskMode, site?: string, depth?: number): Promise<AskResponse>;
  usage(days: number): Promise<AiUsageReport>;
  searchGraph(q: string, type?: string): Promise<GraphNodeHit[]>;
  neighbors(id: string, depth: number): Promise<Subgraph>;
  embeddingMap(site?: string, take?: number): Promise<EmbeddingMap>;
  chunkDetail(id: string): Promise<ChunkDetail>;
}

export interface Ports {
  ai: AiPort;
  auth: AuthPort;
  crawls: CrawlPort;
  documents: DocumentPort;
  operations: OperationsPort;
  tracking: TrackingPort;
}
