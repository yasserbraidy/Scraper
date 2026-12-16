import { afterEach, describe, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import type { Ports } from '../../application/ports';
import { PortsProvider } from '../../application/PortsContext';
import type { AskResponse } from '../../domain/models';
import { ChatDock } from './ChatDock';

afterEach(cleanup);

const answer: AskResponse = {
  mode: 'rag',
  question: 'q',
  answered: true,
  answer: 'Kubernetes is required [1].',
  citations: [{ number: 1, url: 'https://example.com/a', site: 'x', snippet: 'Kubernetes is required', headingPath: 'Req', sourceId: 's1' }],
  sources: [],
  stats: { retrieval: 'hybrid', removedCitations: 0, removedClaims: 0, cacheHit: false, model: 'm' },
  subgraph: null,
};

function renderDock(path: string, ask = vi.fn().mockResolvedValue(answer)) {
  const ports = { ai: { ask }, crawl: { listSites: () => Promise.resolve([]) } } as unknown as Ports;
  render(
    <PortsProvider ports={ports}>
      <QueryClientProvider client={new QueryClient()}>
        <MemoryRouter initialEntries={[path]}>
          <ChatDock />
        </MemoryRouter>
      </QueryClientProvider>
    </PortsProvider>,
  );
  return ask;
}

describe('ChatDock', () => {
  /** The chat is a closed button on every page except /ask, opens on click and sends the question through the ai port. */
  it('opens from the floating button and shows a cited answer', async () => {
    const ask = renderDock('/graph');
    fireEvent.click(screen.getByRole('button', { name: 'Open the AI chat' }));
    fireEvent.change(screen.getByLabelText('Question'), { target: { value: 'Is Kubernetes required?' } });
    fireEvent.click(screen.getByRole('button', { name: 'Send' }));
    expect(await screen.findByText('Answered')).toBeTruthy();
    expect(ask).toHaveBeenCalledWith('Is Kubernetes required?', 'rag', undefined, undefined);
    expect(screen.getByText('Is Kubernetes required?')).toBeTruthy();
  });

  /** The Ask page is the full version of the chat, so the popup does not render there. */
  it('is hidden on the Ask page', () => {
    renderDock('/ask');
    expect(screen.queryByRole('button', { name: 'Open the AI chat' })).toBeNull();
  });
});
