# Why graph mode scored low (smoke test, not final)

All numbers are from the 30-question eval on the Phase 1 sample (gold answers not human-checked). Evidence: `eval/graph-diagnosis.before.json` and
`eval/graph-diagnosis.after.json` (written by `node --env-file=.env scripts/graph-diagnose.mjs`: per question the retrieval path, seeds, depth, nodes
reached, facts passed to the answer prompt, how many of them come from the gold pages), `eval/results.graph.before.json` (first run) and
`eval/results.graph.json` (after the fix). Nothing in `eval/questions.json`, the ontology, the extraction or the quote check was changed.

## How graph mode answers (code, `AskHandler`)

1. Seeds: node names/aliases found in the question (`LinkEntitiesAsync`, up to 6); if none, nodes whose embedding is within `Ai:GraphLinkMaxDistance` (0.4).
2. No seed: refusal `graph:no-entity-found`, **no model call**.
3. `TraverseAsync` walks `Ai:GraphMaxDepth` (2) hops and returns at most `Ai:GraphMaxFacts` (30) edges; each edge becomes one numbered fact ("Job X -[POSTED_BY]-> Company Y. Evidence: span").
4. The model answers from those facts only, or refuses.
There is no distance or score threshold on graph answers (`AskMaxDistance` applies to RAG only), so "refusal threshold too strict" is not a cause. All 30 questions took the
entity path or ended in no-entity-found; none is labelled `embedding`.

## Result of the first run (before), per question

26 answerable questions: 13 refused, 13 answered; 3 correct (q07, q24, q25). Primary cause per answerable question:

| Cause | Questions | Count | Kind |
|---|---|---:|---|
| Facts live only on company profile pages (job counts, headquarters, "listed on both sites"); those pages are skipped by extraction, so the graph has no edge for them | q03 q04 q05 q09 q11 q12 q13 q15 q16 q18 | 10 | extraction design (not retrieval) |
| of which no seed at all (the company only exists as a skipped company page): `graph:no-entity-found` | q04 q05 q09 q12 | 4 | |
| of which a seed matched but the needed fact is not in the graph (q15 matched `Skill:Docker`, there is no Company "Docker" node) | q03 q11 q13 q15 q16 q18 | 6 | |
| The question asks for a salary; the ontology has no salary property or edge, so no fact can carry it | q01 q02 q06 q08 q14 (q26 half) | 5 | ontology |
| **The 30-fact budget was filled by hub seeds**: the edges of the specific seed (company, job) were cut | q10, and q19 q21 q22 q24 (recall 0 or wrong) | 5 | **retrieval bug** |
| Answered, gold pages in the facts, still judged wrong; not diagnosed (the judge's reason is not stored) | q17 q20 q23 | 3 | unknown |
| Unanswerable (q27-q30): all refused correctly (q28 no seed; q27 q29 q30 seeds and facts, model refused) | 4 | 4 | fine |

Refusals in the first run (13): 4 `no-entity-found` (company pages), 4 company-page counts, 4 salary, 1 hub flooding (q10).

### Evidence for the retrieval bug

`TraverseAsync` kept the 30 edges with the smallest depth and broke ties by edge id. For q10 the six seeds were `Company:Auxilius.ai`, `Skill:Java`, `Skill:React`,
`Seniority:Senior`, the job and `Skill:TypeScript`. Of the 30 facts in the prompt, 3 belonged to the job; the other 27 were `Job -HAS_SENIORITY-> Senior` or
`Job -REQUIRES_SKILL-> Java/React` of unrelated jobs (Account Executive, Head of Customer Success, ...). The edge `LOCATED_IN Munich` of the gold job exists in `kg_edge`
(checked by SQL on the gold page's evidence) but is one hop further than the budget reached; the model refused. For q21 (seeds Agent Security Engineer, `Location:Berlin`,
`Skill:Security`, `Category:Security`) 27 of 30 facts were `Job -LOCATED_IN-> Berlin` of unrelated jobs; only 1 fact came from the gold pages.
The same ordering decided the first five sources, which the Recall@5 metric reads.

## Fix (one iteration)

`GraphRanking.FairShare` (`Application/Features/Graph/GraphRanking.cs`) and `GraphRepository.TraverseAsync`: every seed is walked on its own and keeps its nearest edges; the budget
is then shared round robin (nearest edge of each seed first, then the second nearest, ...); an edge reached from two seeds is kept once. One seed behaves as before. It does not look at
the question text, the gold answers or any node name. 4 unit tests added (hub vs specific seed, single seed order, shared edge, empty budget); 238 tests pass.

## Before and after (graph mode, same 30 questions, only the graph eval was rerun)

| Metric | Before | After |
|---|---:|---:|
| Recall@5 | 42.9 % | **56.4 %** |
| Correctness (judge) | 11.5 % | **23.1 %** |
| Groundedness | 46.2 % | 46.2 % |
| Refusal on unanswerable | 100 % | 100 % |
| False refusals | 50.0 % | 50.0 % |
| single-fact recall / correct | 40 / 10 | 60 / 20 |
| multi-source recall / correct | 27.8 / 0 | 36.1 / 0 |
| multi-hop recall / correct | 43.8 / 12.5 | 56.3 / 25 |
| listing recall / correct | 100 / 50 | 100 / 100 |

Per question: q10, q21, q26 became correct; q06, q07, q14, q19, q21, q24 gained recall; q22 lost recall (0.5 to 0) and q13 changed from answered to refused (both were wrong before and after).
False refusals stayed at 13 of 26: q10 was recovered, but q13 now refuses. The remaining refusals come from the causes the fix does not address (company pages, salary).
Model answers are not deterministic; one run per side. Cost of this task: $0.0137 (total in `ai_usage` $0.2897 to $0.3034). Only one fix iteration was needed; the other causes are not retrieval or refusal bugs.

## What is left (not fixed, by your rules)

- Company-page facts (10 of 26 answerable questions): extraction skips `/company/` pages, so job counts and headquarters are not in the graph. Needs an ontology/extraction decision.
- Salary (5 questions): the ontology has no salary. Needs an ontology decision.
- q17 q20 q23: wrong answers with the gold pages in the facts; not investigated (judge reasons are not kept).
- Hub seeds are still linked (`Seniority:Senior`, `Location:Berlin`, `Skill:Security`, `Skill:Camunda`): the fair share limits the damage, linking itself was not changed.

## Odd Seniority nodes ("Commercial", "Creative Strategist", "Founding"), observed

Seniority nodes in the graph: Senior (45 edges), Mid 11, Lead 4, Entry 4, Manager 2, and one each Founding, Creative Strategist, Director, Commercial.
The three odd ones, with the stored evidence:

| Node | Job page | Stored quote |
|---|---|---|
| Commercial | andercore ... recruiter-commercial-berlin | "Commercial Recruiter" (the job title) |
| Creative Strategist | 4creatives-gmbh ... creative-strategist-in-e-com-agency | "Creative Strategist" (the job title) |
| Founding | atlanticvc ... remote-founding-gtm-sales-manager-dach-nordics | "This is a launching role with a whole region to own" |

Why they were accepted (code): `graph/ontology.md` and `prompts/extract.v3.md` say a Seniority is one of Junior, Mid, Senior, Lead, but nothing enforces it.
`OntologyValidator` checks the node type, the edge type, the endpoint types, the node reference and the verbatim span; it never checks a Seniority name against the list.
The extraction schema leaves `name` a free string, and `EntityResolver` only maps known aliases (`SeniorityAliases`, e.g. `principal` to Lead) and passes any other value through as a new node.
The quotes are verbatim and in the chunk, so the quote check passes them. Other non-level nodes (Manager 2 edges, Director 1) follow the same path. Not fixed, as requested.
