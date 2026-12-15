# Phase 2 report: RAG and GraphRAG (Track 1)

> Skeleton. Every `TODO(measure)` is a number or a finding that must come from a real run; none is filled in yet.

## 1. What was built
Cited question answering over the crawled job postings, in two modes: RAG (hybrid retrieval over chunks) and GraphRAG (a typed
knowledge graph with evidence), sharing one answer-checking step. Track declared: **Track 1, GraphRAG**.

## 2. Architecture
Phase 1 diagram plus: `ai.jobs` queue (ChunkPage, EmbedChunks, ExtractGraph, ReconcileGraph), pgvector, `kg_*` tables, the `AiGateway`
(cache, rate limit, budget, cost) in front of `ILlmClient` / `IEmbeddingClient`. TODO(draw): updated diagram.

Sequence, URL to cited answer: crawl -> new version -> `ChunkPage` -> `EmbedChunks` + `ExtractGraph` -> question -> hybrid search / graph
traversal -> answer model -> citation check -> response.

## 3. Chunking (two settings compared)
`structure` (350 tokens, headings kept, no overlap) vs `sentence-window` (200 tokens, 40 overlap). Chosen: TODO(measure: Recall@5 and
correctness for both, `eval.mjs` with `Ai:ChunkSetting` changed). Vector store: pgvector HNSW vs a separate store (the repo's compose
also runs Qdrant from another project, not used): one database, transactional re-indexing, SQL filters; TODO(measure) latency.

## 4. Retrieval and answers
Hybrid = `tsvector` + vector, fused by RRF (k=60), site filter, per-site supplement for multi-source questions. Citations to
non-retrieved chunks are removed, uncited sentences are dropped, an answer with nothing left is a refusal.

Bonus re-ranking (`Ai:RerankTop`): a model re-orders the top retrieved chunks; compare Recall@5 and correctness with it on and off:
TODO(measure). Bonus link edges (`Ai:GraphLinkEdges`): with vs without on multi-hop questions: TODO(measure).

## 5. Models, cost and caching
Embedding model TODO(config), chat/extraction/judge TODO(config), one alternative each and why not chosen: TODO.
Total cost of indexing TODO(measure, `GET /ai/usage`), cache hit ratio on re-index TODO(measure), cost per 1000 chunks TODO(measure).

## 6. Knowledge graph
Ontology: [graph/ontology.md](../../graph/ontology.md). Nodes TODO(measure) / edges TODO(measure). Extraction rejections (from
`kg_extraction_log`) TODO(measure). Entity resolution hand check of 20 merges: TODO(measure) correct. Update flow demo: change a page,
re-crawl, the answer and the graph change (screenshots TODO).

## 7. Evaluation (30 questions)
| Category | n | RAG Recall@5 | RAG correct | Graph Recall@5 | Graph correct |
|---|---|---|---|---|---|
| single-fact | 10 | TODO | TODO | TODO | TODO |
| multi-source | 6 | TODO | TODO | TODO | TODO |
| multi-hop | 8 | TODO | TODO | TODO | TODO |
| listing | 2 | TODO | TODO | TODO | TODO |
| unanswerable (refusal rate) | 4 | TODO | | TODO | |

Judge vs hand check on 10 answers: TODO agreement. Questions are drafted from the sample data and must be verified against the live
pages first (`eval/README.md`).

## 8. Three failure analyses
TODO(measure) x3: question, what each mode returned, root cause, fix or limit. Expected themes: job pages give shallow graphs, so
graph mode may not beat RAG on multi-hop; questions about text not in the ontology (salary, benefits) cannot be answered from edges.

## 9. Compliance and limits
Remote OK excluded from AI processing; We Work Remotely and Arbeitnow text is sent to the model provider for inference only.
Known limits: model names and prices in `appsettings.json` are placeholders to confirm; tokens are estimated as chars/4 for chunk sizing.
