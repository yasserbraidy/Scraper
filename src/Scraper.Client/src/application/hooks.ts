import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import type { DocumentQuery } from './ports';
import { usePorts } from './PortsContext';
import type { AskMode, ChangeKind, Health, JobQuery, StartCrawlInput } from '../domain/models';

/** Live views poll this often (the spec allows polling). */
export const POLL_MS = 3000;

export function useHealth() {
  const { operations } = usePorts();
  return useQuery({ queryKey: ['health'], queryFn: () => operations.health(), refetchInterval: POLL_MS });
}

export function useSites() {
  const { crawls } = usePorts();
  return useQuery({ queryKey: ['sites'], queryFn: () => crawls.listSites(), staleTime: 60_000 });
}

export function useCrawls(pageSize = 10) {
  const { crawls } = usePorts();
  return useQuery({
    queryKey: ['crawls', pageSize],
    queryFn: () => crawls.listCrawls(1, pageSize),
    refetchInterval: POLL_MS,
  });
}

export function useCrawlDetail(id: string | null) {
  const { crawls } = usePorts();
  return useQuery({
    queryKey: ['crawl', id],
    queryFn: () => crawls.getCrawl(id as string),
    enabled: !!id,
    refetchInterval: POLL_MS,
  });
}

export function useStartCrawl() {
  const { crawls } = usePorts();
  const queryClient = useQueryClient();
  return useMutation({
    // One crawl per site; starting several at once lets the workers share the load.
    mutationFn: (inputs: StartCrawlInput[]) => Promise.all(inputs.map((input) => crawls.startCrawl(input))),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['crawls'] }),
  });
}

export function useDeadLetters(enabled: boolean) {
  const { operations } = usePorts();
  return useQuery({
    queryKey: ['dlq'],
    queryFn: () => operations.listDeadLetters(1, 20),
    enabled,
    refetchInterval: POLL_MS,
  });
}

export function useRetryDeadLetter() {
  const { operations } = usePorts();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => operations.retryDeadLetter(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['dlq'] }),
  });
}

export function useDocuments(query: DocumentQuery) {
  const { documents } = usePorts();
  return useQuery({
    queryKey: ['documents', query],
    queryFn: () => documents.list(query),
    placeholderData: keepPreviousData,
  });
}

export function useDocument(id: string) {
  const { documents } = usePorts();
  return useQuery({ queryKey: ['document', id], queryFn: () => documents.get(id) });
}

export function useDocumentVersions(id: string) {
  const { documents } = usePorts();
  return useQuery({ queryKey: ['document', id, 'versions'], queryFn: () => documents.versions(id) });
}

export function useDocumentVersion(id: string, versionNo: number | null) {
  const { documents } = usePorts();
  return useQuery({
    queryKey: ['document', id, 'version', versionNo],
    queryFn: () => documents.version(id, versionNo as number),
    enabled: versionNo !== null,
  });
}

export function useDocumentLinks(id: string) {
  const { documents } = usePorts();
  return useQuery({ queryKey: ['document', id, 'links'], queryFn: () => documents.links(id) });
}

export function useRawPage(id: string, enabled: boolean) {
  const { documents } = usePorts();
  return useQuery({ queryKey: ['document', id, 'raw'], queryFn: () => documents.raw(id), enabled });
}

export function useSearch(q: string, site: string | undefined, page: number, pageSize = 10) {
  const { documents } = usePorts();
  return useQuery({
    queryKey: ['search', q, site, page, pageSize],
    queryFn: () => documents.search(q, site, page, pageSize),
    enabled: q.trim().length > 0,
    placeholderData: keepPreviousData,
  });
}

export function useThroughput(minutes = 30, bucketSeconds = 60) {
  const { tracking } = usePorts();
  return useQuery({
    queryKey: ['throughput', minutes, bucketSeconds],
    queryFn: () => tracking.throughput(minutes, bucketSeconds),
    refetchInterval: POLL_MS,
  });
}

export interface QueueSample {
  time: number;
  ready: number;
  retrying: number;
  workers: number;
}

/** Keeps the last samples of the polled health data: the queue and worker history is built in the browser. */
export function useQueueHistory(health: Health | undefined, max = 60): QueueSample[] {
  const [samples, setSamples] = useState<QueueSample[]>([]);
  const last = useRef<string | undefined>(undefined);
  useEffect(() => {
    if (!health || last.current === health.time) return;
    last.current = health.time;
    setSamples((prev) =>
      [...prev, { time: Date.now(), ready: health.queue.ready, retrying: health.queue.retrying, workers: health.activeWorkerCount }].slice(-max),
    );
  }, [health, max]);
  return samples;
}

export function useJobs(query: JobQuery) {
  const { tracking } = usePorts();
  return useQuery({
    queryKey: ['jobs', query],
    queryFn: () => tracking.jobs(query),
    refetchInterval: POLL_MS,
    placeholderData: keepPreviousData,
  });
}

export function useActivity(types: string[], take = 60) {
  const { tracking } = usePorts();
  return useQuery({
    queryKey: ['activity', types, take],
    queryFn: () => tracking.activity(take, types),
    refetchInterval: POLL_MS,
    placeholderData: keepPreviousData,
  });
}

export function useChanges(kind: ChangeKind, site: string | undefined, page: number, pageSize = 20) {
  const { tracking } = usePorts();
  return useQuery({
    queryKey: ['changes', kind, site, page, pageSize],
    queryFn: () => tracking.changes(kind, site, page, pageSize),
    refetchInterval: 10_000,
    placeholderData: keepPreviousData,
  });
}

export function useDocumentDiff(id: string, from: number | undefined, to: number | undefined, enabled: boolean) {
  const { tracking } = usePorts();
  return useQuery({
    queryKey: ['document', id, 'diff', from, to],
    queryFn: () => tracking.diff(id, from, to),
    enabled,
  });
}

export function useAsk() {
  const { ai } = usePorts();
  return useMutation({
    mutationFn: (v: { question: string; mode: AskMode; site?: string; depth?: number }) => ai.ask(v.question, v.mode, v.site, v.depth),
  });
}

export function useAiUsage(days: number) {
  const { ai } = usePorts();
  return useQuery({ queryKey: ['ai-usage', days], queryFn: () => ai.usage(days), refetchInterval: POLL_MS * 5 });
}

export function useGraphSearch(q: string) {
  const { ai } = usePorts();
  return useQuery({ queryKey: ['graph-search', q], queryFn: () => ai.searchGraph(q), enabled: q.trim().length > 0 });
}

export function useNeighbors(id: string | null, depth: number) {
  const { ai } = usePorts();
  return useQuery({ queryKey: ['graph-neighbors', id, depth], queryFn: () => ai.neighbors(id as string, depth), enabled: !!id });
}

/** The 2D map of the vector space. Heavy to compute, so it is fetched once and kept for ten minutes. */
export function useEmbeddingMap(site?: string) {
  const { ai } = usePorts();
  return useQuery({ queryKey: ['embedding-map', site], queryFn: () => ai.embeddingMap(site), staleTime: 10 * 60_000 });
}

export function useChunkDetail(id: string | null) {
  const { ai } = usePorts();
  return useQuery({ queryKey: ['chunk-detail', id], queryFn: () => ai.chunkDetail(id as string), enabled: !!id, staleTime: 10 * 60_000 });
}
