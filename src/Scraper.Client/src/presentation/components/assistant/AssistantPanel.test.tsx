import { afterEach, describe, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import type { Ports } from '../../../application/ports';
import { PortsProvider } from '../../../application/PortsContext';
import type { AskResponse } from '../../../domain/models';
import { AssistantPanel } from './AssistantPanel';
import { AssistantProvider, useAssistant } from './context';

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

function Opener() {
  const { show } = useAssistant();
  return <button onClick={() => show()}>open</button>;
}

function renderPanel(ask = vi.fn().mockResolvedValue(answer)) {
  const ports = { ai: { ask }, crawl: { listSites: () => Promise.resolve([]) } } as unknown as Ports;
  render(
    <PortsProvider ports={ports}>
      <QueryClientProvider client={new QueryClient()}>
        <MemoryRouter>
          <AssistantProvider>
            <Opener />
            <AssistantPanel />
          </AssistantProvider>
        </MemoryRouter>
      </QueryClientProvider>
    </PortsProvider>,
  );
  return ask;
}

describe('AssistantPanel', () => {
  /** The panel is hidden until opened, then a question goes through the ai port and the cited answer is shown. */
  it('opens and shows a cited answer', async () => {
    const ask = renderPanel();
    expect(screen.queryByRole('complementary', { name: 'AI assistant' })).toBeNull();
    fireEvent.click(screen.getByText('open'));
    fireEvent.change(screen.getByLabelText('Question'), { target: { value: 'Is Kubernetes required?' } });
    fireEvent.click(screen.getByRole('button', { name: 'Send' }));
    expect(await screen.findByText('Answered')).toBeTruthy();
    expect(ask).toHaveBeenCalledWith('Is Kubernetes required?', 'rag', undefined, undefined);
  });

  /** Ask, Search and Graph live in one panel; switching tabs keeps the panel open and changes the selected tab. */
  it('switches between the Ask, Search and Graph tabs', () => {
    renderPanel();
    fireEvent.click(screen.getByText('open'));
    fireEvent.click(screen.getByRole('tab', { name: 'Graph' }));
    expect(screen.getByRole('tab', { name: 'Graph' }).getAttribute('aria-selected')).toBe('true');
    expect(screen.getByLabelText('Node name')).toBeTruthy();
  });
});
