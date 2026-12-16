import type {
  AiPort,
  AuthPort,
  CrawlPort,
  DocumentPort,
  OperationsPort,
  Ports,
  TrackingPort,
} from '../../application/ports';
import type {
  AiUsageReport,
  ChunkDetail,
  EmbeddingMap,
  AskResponse,
  GraphNodeHit,
  Subgraph,
  ActivityEvent,
  Change,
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
  Paged,
  RawPage,
  SearchHit,
  Session,
  Site,
  Throughput,
} from '../../domain/models';
import { HttpClient } from './httpClient';

class ApiAuth implements AuthPort {
  constructor(private readonly http: HttpClient) {}

  async login(email: string, password: string): Promise<Session> {
    const session = await this.http.post<Session>('/auth/login', { email, password }, false);
    this.http.setAccessToken(session.accessToken);
    return session;
  }

  refresh(): Promise<Session | null> {
    return this.http.refreshSession();
  }

  async logout(): Promise<void> {
    try {
      await this.http.post<void>('/auth/logout');
    } finally {
      this.http.setAccessToken(null);
    }
  }

  onSessionExpired(handler: () => void): void {
    this.http.onSessionExpired(handler);
  }
}

class ApiCrawls implements CrawlPort {
  constructor(private readonly http: HttpClient) {}
  listSites = () => this.http.get<Site[]>('/sites');
  listCrawls = (page: number, pageSize: number) =>
    this.http.get<Paged<Crawl>>('/crawls', { page, pageSize });
  getCrawl = (id: string) => this.http.get<CrawlDetail>(`/crawls/${id}`);
  startCrawl: CrawlPort['startCrawl'] = (input) => this.http.post<Crawl>('/crawls', input);
}

class ApiDocuments implements DocumentPort {
  constructor(private readonly http: HttpClient) {}
  list: DocumentPort['list'] = (q) =>
    this.http.get<Paged<DocumentListItem>>('/documents', {
      site: q.site,
      status: q.status,
      q: q.q,
      page: q.page,
      pageSize: q.pageSize,
    });
  get = (id: string) => this.http.get<DocumentDetail>(`/documents/${id}`);
  versions = (id: string) => this.http.get<DocumentVersionSummary[]>(`/documents/${id}/versions`);
  version = (id: string, n: number) => this.http.get<DocumentVersion>(`/documents/${id}/versions/${n}`);
  links = (id: string) => this.http.get<DocumentLinks>(`/documents/${id}/links`);
  raw = (id: string) => this.http.get<RawPage>(`/pages/${id}/raw`);
  search: DocumentPort['search'] = (q, site, page, pageSize) =>
    this.http.get<Paged<SearchHit>>('/search', { q, site, page, pageSize });
}

class ApiOperations implements OperationsPort {
  constructor(private readonly http: HttpClient) {}
  // Public endpoint: no token needed, so it never triggers a refresh loop on the login screen.
  health = () => this.http.request<Health>('GET', '/health', { auth: false });
  listDeadLetters = (page: number, pageSize: number) =>
    this.http.get<Paged<DeadLetter>>('/dlq', { page, pageSize });
  retryDeadLetter = (id: string) => this.http.post<DeadLetter>(`/dlq/${id}/retry`);
}

class ApiTracking implements TrackingPort {
  constructor(private readonly http: HttpClient) {}
  throughput: TrackingPort['throughput'] = (minutes, bucketSeconds) =>
    this.http.get<Throughput>('/metrics/throughput', { minutes, bucketSeconds });
  jobs: TrackingPort['jobs'] = (q) =>
    this.http.get<Paged<Job>>('/jobs', { crawlId: q.crawlId, site: q.site, status: q.status, q: q.q, page: q.page, pageSize: q.pageSize });
  activity: TrackingPort['activity'] = (take, types) =>
    this.http.get<ActivityEvent[]>('/activity', { take, types: types.length ? types.join(',') : undefined });
  changes: TrackingPort['changes'] = (kind, site, page, pageSize) =>
    this.http.get<Paged<Change>>('/changes', { kind, site, page, pageSize });
  diff: TrackingPort['diff'] = (id, from, to) => this.http.get<DocumentDiff>(`/documents/${id}/diff`, { from, to });
}

class ApiAi implements AiPort {
  constructor(private readonly http: HttpClient) {}
  ask: AiPort['ask'] = (question, mode, site, depth) => this.http.post<AskResponse>('/ask', { question, mode, site, depth });
  usage = (days: number) => this.http.get<AiUsageReport>('/ai/usage', { days });
  searchGraph = (q: string, type?: string) => this.http.get<GraphNodeHit[]>('/graph/search', { q, type, take: 20 });
  neighbors = (id: string, depth: number) => this.http.get<Subgraph>(`/graph/nodes/${id}/neighbors`, { depth });
  embeddingMap = (site?: string, take = 500) => this.http.get<EmbeddingMap>('/ai/map', { site, take });
  chunkDetail = (id: string) => this.http.get<ChunkDetail>(`/ai/chunks/${id}`);
}

export function createPorts(baseUrl: string = import.meta.env.VITE_API_BASE_URL ?? '/api/v1'): Ports {
  const http = new HttpClient(baseUrl);
  return {
    ai: new ApiAi(http),
    auth: new ApiAuth(http),
    crawls: new ApiCrawls(http),
    documents: new ApiDocuments(http),
    operations: new ApiOperations(http),
    tracking: new ApiTracking(http),
  };
}
