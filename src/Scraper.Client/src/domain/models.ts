export type UserRole = 'Admin' | 'Viewer';
export type CrawlMode = 'Full' | 'Incremental';
export type CrawlStatus = 'Running' | 'Completed' | 'Cancelled';
export type CrawlUrlStatus =
  | 'Queued'
  | 'Processing'
  | 'Retrying'
  | 'Succeeded'
  | 'Failed'
  | 'Dead'
  | 'Skipped';
export type PageStatus = 'Active' | 'Removed';
export type FetchMode = 'Http' | 'Browser';
export type DeadLetterStatus = 'Dead' | 'Retried';
export type ContentBlockType = 'Heading' | 'Paragraph' | 'List' | 'Table' | 'Code' | 'Quote';

export interface User {
  id: string;
  email: string;
  role: UserRole;
}

export interface Session {
  accessToken: string;
  expiresInSeconds: number;
  user: User;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface Site {
  key: string;
  name: string;
  description: string;
  baseUrl: string;
  fetchMode: FetchMode;
  requestsPerSecond: number;
  maxPages: number;
  maxDepth: number;
}

export interface CrawlCounts {
  total: number;
  queued: number;
  processing: number;
  retrying: number;
  succeeded: number;
  failed: number;
  dead: number;
  skipped: number;
  newPages: number;
  changedPages: number;
  unchangedPages: number;
  finished?: number;
}

export interface Crawl {
  id: string;
  site: string;
  mode: CrawlMode;
  status: CrawlStatus;
  maxPages: number;
  maxDepth: number;
  limitReached: boolean;
  startedAt: string;
  finishedAt: string | null;
  counts: CrawlCounts;
}

export interface CrawlError {
  url: string;
  status: CrawlUrlStatus;
  attempts: number;
  httpStatus: number | null;
  error: string | null;
  updatedAt: string;
}

export interface CrawlDetail {
  crawl: Crawl;
  errors: CrawlError[];
}

export interface StartCrawlInput {
  site: string;
  mode: CrawlMode;
  maxPages?: number;
  maxDepth?: number;
}

export interface ContentBlock {
  type: ContentBlockType;
  level?: number | null;
  text?: string | null;
  ordered?: boolean | null;
  items?: string[] | null;
  headers?: string[] | null;
  rows?: string[][] | null;
}

export interface DocumentListItem {
  id: string;
  site: string;
  url: string;
  title: string;
  status: PageStatus;
  version: number;
  contentHash: string;
  crawledAt: string;
  fields: Record<string, string>;
}

export interface DocumentDetail {
  id: string;
  site: string;
  url: string;
  title: string;
  status: PageStatus;
  version: number;
  versionCount: number;
  contentHash: string;
  crawledAt: string;
  firstSeenAt: string;
  lastSeenAt: string;
  removedAt: string | null;
  blocks: ContentBlock[];
  fields: Record<string, string>;
  linkCount: number;
}

export interface DocumentVersionSummary {
  versionNo: number;
  title: string;
  contentHash: string;
  crawledAt: string;
  crawlId: string;
  isCurrent: boolean;
}

export interface DocumentVersion extends DocumentVersionSummary {
  documentId: string;
  blocks: ContentBlock[];
  fields: Record<string, string>;
}

export interface OutgoingLink {
  targetUrl: string;
  text: string;
  targetDocumentId: string | null;
  targetTitle: string | null;
}

export interface IncomingLink {
  sourceDocumentId: string;
  sourceUrl: string;
  sourceTitle: string;
  text: string;
}

export interface DocumentLinks {
  outgoing: OutgoingLink[];
  incoming: IncomingLink[];
}

export interface SearchHit {
  documentId: string;
  site: string;
  url: string;
  title: string;
  snippet: string;
  rank: number;
  version: number;
  crawledAt: string;
}

export interface RawPage {
  pageId: string;
  crawlId: string;
  url: string;
  statusCode: number;
  contentType: string | null;
  eTag: string | null;
  lastModified: string | null;
  fetchedAt: string;
  fetchDurationMs: number;
  html: string;
}

export interface DeadLetter {
  id: string;
  crawlId: string;
  site: string;
  url: string;
  attempts: number;
  lastError: string;
  status: DeadLetterStatus;
  failedAt: string;
  retriedAt: string | null;
}

export interface Health {
  status: string;
  time: string;
  dependencies: Record<string, boolean>;
  queue: { ready: number; retrying: number; deadLettered: number; total: number };
  activeWorkerCount: number;
  workers: {
    id: string;
    host: string;
    concurrency: number;
    jobsProcessed: number;
    startedAt: string;
    lastSeen: string;
  }[];
}

export interface ThroughputPoint {
  time: string;
  succeeded: number;
  failed: number;
  retried: number;
  skipped: number;
}

export interface Throughput {
  windowMinutes: number;
  bucketSeconds: number;
  totalFinished: number;
  pagesPerMinute: number;
  points: ThroughputPoint[];
}

export type CrawlOutcome =
  | 'None'
  | 'New'
  | 'Changed'
  | 'Unchanged'
  | 'NotModified'
  | 'Removed'
  | 'Rejected'
  | 'BlockedByRobots'
  | 'NotHtml';

export interface Job {
  crawlId: string;
  site: string;
  url: string;
  depth: number;
  status: CrawlUrlStatus;
  outcome: CrawlOutcome;
  attempts: number;
  httpStatus: number | null;
  lastError: string | null;
  createdAt: string;
  updatedAt: string;
  documentId: string | null;
}

export interface JobQuery {
  crawlId?: string;
  site?: string;
  status?: CrawlUrlStatus;
  q?: string;
  page: number;
  pageSize: number;
}

export type ChangeKind = 'Changed' | 'New' | 'Removed';

export interface Change {
  documentId: string;
  site: string;
  url: string;
  title: string;
  kind: ChangeKind;
  versionNo: number;
  previousVersionNo: number | null;
  at: string;
  crawlId: string | null;
}

export type ActivitySeverity = 'ok' | 'info' | 'warn' | 'bad';

export interface ActivityEvent {
  type: string;
  severity: ActivitySeverity;
  time: string;
  title: string;
  detail: string | null;
  site: string | null;
  url: string | null;
  crawlId: string | null;
  documentId: string | null;
}

export type DiffKind = 'Same' | 'Added' | 'Removed';

export interface BlockDiff {
  kind: DiffKind;
  blockType: string;
  text: string;
}

export interface FieldDiff {
  name: string;
  before: string | null;
  after: string | null;
}

export interface DocumentDiff {
  documentId: string;
  fromVersion: number;
  toVersion: number;
  titleBefore: string | null;
  titleAfter: string | null;
  added: number;
  removed: number;
  fields: FieldDiff[];
  blocks: BlockDiff[];
}
