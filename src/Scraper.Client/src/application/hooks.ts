import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { DocumentQuery } from './ports';
import { usePorts } from './PortsContext';
import type { StartCrawlInput } from '../domain/models';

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
    mutationFn: (input: StartCrawlInput) => crawls.startCrawl(input),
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
