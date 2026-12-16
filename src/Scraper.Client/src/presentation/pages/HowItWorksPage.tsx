import { useState, type FormEvent, type ReactNode } from 'react';
import { useAsk } from '../../application/hooks';
import type { AskMode } from '../../domain/models';
import { AnswerView } from '../components/AnswerView';
import { ErrorBox, Icon, Loading, PageHeader } from '../components/common';

interface StepInfo {
  icon: string;
  title: string;
  note: string;
}

function Flow({ label, tone, steps }: { label: string; tone: 'index' | 'rag' | 'graph'; steps: StepInfo[] }) {
  return (
    <div className={`flow flow-${tone}`}>
      <p className="flow-label">{label}</p>
      <ol className="flow-steps">
        {steps.map((s, i) => (
          <li key={s.title}>
            <span className="flow-n">{i + 1}</span>
            <span className="flow-icon" aria-hidden="true">
              {s.icon}
            </span>
            <strong>{s.title}</strong>
            <small>{s.note}</small>
          </li>
        ))}
      </ol>
    </div>
  );
}

function Section({ n, title, intro, children }: { n: number; title: string; intro: string; children: ReactNode }) {
  return (
    <section className="panel learn-section">
      <div className="learn-head">
        <span className="learn-n">{n}</span>
        <div>
          <h2>{title}</h2>
          <p>{intro}</p>
        </div>
      </div>
      <div className="panel-body">{children}</div>
    </section>
  );
}

/** Ask a real question and look at every stage: what was retrieved, how it ranked, what the model answered from. */
function TryIt() {
  const ask = useAsk();
  const [question, setQuestion] = useState('Which jobs need Kubernetes?');
  const [mode, setMode] = useState<AskMode>('rag');
  const r = ask.data;
  const maxScore = r ? Math.max(...r.sources.map((s) => s.score), 0) : 0;

  function submit(e: FormEvent) {
    e.preventDefault();
    if (question.trim()) ask.mutate({ question: question.trim(), mode });
  }

  return (
    <>
      <form className="tab-form" onSubmit={submit}>
        <div className="search-input">
          <Icon name="search" />
          <input type="text" aria-label="Question to trace" value={question} onChange={(e) => setQuestion(e.target.value)} />
        </div>
        <div className="chat-controls">
          <div role="group" aria-label="Answer mode" className="segmented">
            <button type="button" className={mode === 'rag' ? 'on' : ''} aria-pressed={mode === 'rag'} onClick={() => setMode('rag')}>
              RAG
            </button>
            <button type="button" className={mode === 'graph' ? 'on' : ''} aria-pressed={mode === 'graph'} onClick={() => setMode('graph')}>
              GraphRAG
            </button>
          </div>
          <button type="submit" className="primary" disabled={ask.isPending || !question.trim()}>
            Trace it
          </button>
        </div>
      </form>
      {ask.isPending && <Loading label="Retrieving and answering…" />}
      {ask.isError && <ErrorBox error={ask.error} />}
      {r && (
        <ol className="trace">
          <li>
            <h3>1 · Your question</h3>
            <p>{r.question}</p>
          </li>
          <li>
            <h3>2 · How it was retrieved</h3>
            <p>
              <code>{r.stats.retrieval}</code>
              {r.stats.retrieval.startsWith('graph:no-entity') && ' — no name in the question matched a graph node, so nothing was retrieved and the model was not called.'}
              {r.stats.retrieval.includes('fuzzy') && ' — the name was misspelt, so the closest node names (a couple of edits away) were used.'}
              {r.stats.retrieval.includes('embedding') && ' — no name matched, so nodes with a similar meaning (embedding distance) were used.'}
            </p>
          </li>
          <li>
            <h3>
              3 · {r.mode === 'graph' ? 'Facts' : 'Passages'} given to the model ({r.sources.length})
            </h3>
            {r.sources.length === 0 ? (
              <p className="muted">Nothing was retrieved.</p>
            ) : (
              <ul className="trace-hits">
                {r.sources.map((s) => (
                  <li key={s.id}>
                    <span className="trace-rank">{s.rank}</span>
                    <div>
                      <a href={s.url} target="_blank" rel="noreferrer">
                        {s.url}
                      </a>
                      <small>{s.headingPath || s.site}</small>
                    </div>
                    <span className="share" title={`score ${s.score.toFixed(3)}`}>
                      <span style={{ width: `${maxScore > 0 ? (s.score / maxScore) * 100 : 0}%` }} />
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </li>
          <li>
            <h3>4 · The answer</h3>
            <AnswerView result={r} idPrefix="trace" compact />
            <p className="muted">
              Model <code>{r.stats.model || 'none (not called)'}</code> · {r.stats.cacheHit ? 'served from the cache, free' : 'a paid call'}
              {r.stats.removedClaims + r.stats.removedCitations > 0 && ` · ${r.stats.removedClaims} unsupported sentence(s) and ${r.stats.removedCitations} citation(s) removed by the checker`}
            </p>
          </li>
        </ol>
      )}
    </>
  );
}

const TERMS: [string, string][] = [
  ['Chunk', 'A passage of a page (about 350 tokens, split at headings) that is embedded and retrieved on its own.'],
  ['Embedding', 'A list of 1536 numbers that captures the meaning of a text. Texts with similar meaning have vectors that point the same way.'],
  ['Cosine distance', '0 means the same direction (same meaning), 2 the opposite. Retrieval ranks chunks by the smallest distance to the question.'],
  ['RAG', 'Retrieval-augmented generation: find the best chunks first, then let the model answer using only those.'],
  ['GraphRAG', 'The same idea over a knowledge graph: find the entities in the question, walk their relations, and give the model those facts.'],
  ['Citation', 'Every claim in an answer points to the chunk it came from; sentences without support are removed.'],
  ['Cache hit', 'The same input was already embedded or answered, so the stored result is reused. It is recorded as a call with zero cost.'],
];

export function HowItWorksPage() {
  return (
    <>
      <PageHeader title="How it works" subtitle="From a crawled web page to a cited answer: every stage, with a live trace you can run on your own question." />

      <Section n={1} title="The pipeline" intro="Indexing happens ahead of time on the workers; answering happens when you ask. Model work never runs inside an API request, except the one answer you are waiting for.">
        <div className="flows">
          <Flow
            label="A · Indexing (workers, in the background)"
            tone="index"
            steps={[
              { icon: '🕷️', title: 'Crawl', note: 'Polite crawler fetches pages, respects robots.txt, retries with backoff' },
              { icon: '🧹', title: 'Clean', note: 'Boilerplate removed, text kept, every change versioned' },
              { icon: '✂️', title: 'Chunk', note: 'Split at headings, about 350 tokens each' },
              { icon: '🔢', title: 'Embed', note: 'text-embedding-3-small, 1536 numbers per chunk, cached by content hash' },
              { icon: '🗄️', title: 'Store', note: 'PostgreSQL with pgvector (HNSW index)' },
            ]}
          />
          <Flow
            label="B · RAG answer (when you ask)"
            tone="rag"
            steps={[
              { icon: '❓', title: 'Question', note: 'Your words, any language' },
              { icon: '🔢', title: 'Embed', note: 'Same model, same 1536 dimensions' },
              { icon: '🎯', title: 'Search', note: 'Vector + keyword search, best 8 chunks' },
              { icon: '🧩', title: 'Prompt', note: 'The chunks are pasted in as the only allowed context' },
              { icon: '🤖', title: 'Answer', note: 'gpt-4o-mini answers; unsupported sentences are removed' },
            ]}
          />
          <Flow
            label="C · GraphRAG answer (relations instead of passages)"
            tone="graph"
            steps={[
              { icon: '❓', title: 'Question', note: '“Which companies hiring in Berlin want Kubernetes?”' },
              { icon: '🏷️', title: 'Find entities', note: 'Names in the question, typos tolerated, else by meaning' },
              { icon: '🕸️', title: 'Walk the graph', note: 'Up to 2 hops, at most 30 facts, each with its evidence' },
              { icon: '🧩', title: 'Prompt', note: 'The facts and their source text are the only context' },
              { icon: '🤖', title: 'Answer', note: 'Cited against the pages the facts came from' },
            ]}
          />
        </div>
      </Section>

      <Section n={2} title="Trace a question" intro="Run a real question and see what was retrieved, how it ranked and what the model answered from. This makes one paid model call (cached if you repeat it).">
        <TryIt />
      </Section>

      <Section n={3} title="RAG or GraphRAG?" intro="They answer from the same pages but find them differently, so each wins on different questions.">
        <div className="compare">
          <div>
            <h3>RAG</h3>
            <p>Finds passages whose <em>meaning</em> is close to the question. Best for single facts and anything phrased naturally: “What does Camunda want in a Senior SRE?”</p>
          </div>
          <div>
            <h3>GraphRAG</h3>
            <p>Starts from <em>named things</em> (companies, skills, places) and follows their links. Best for listings and multi-hop questions: “Which Berlin jobs need Kubernetes?” It needs a name it knows, so a question without one returns nothing.</p>
          </div>
        </div>
      </Section>

      <Section n={4} title="Where the other tabs fit" intro="The assistant panel has three tools over the same data.">
        <ul className="plain-list">
          <li>
            <strong>Ask</strong>: a question in words, answered with citations (RAG or GraphRAG).
          </li>
          <li>
            <strong>Search</strong>: keyword search; returns documents, no model involved, free.
          </li>
          <li>
            <strong>Graph</strong>: the picture of the relations around one name; click an edge to see the text it came from.
          </li>
        </ul>
      </Section>

      <Section n={5} title="Glossary" intro="The words you will see in answers and on the AI cost page.">
        <dl className="glossary">
          {TERMS.map(([t, d]) => (
            <div key={t}>
              <dt>{t}</dt>
              <dd>{d}</dd>
            </div>
          ))}
        </dl>
      </Section>
    </>
  );
}
