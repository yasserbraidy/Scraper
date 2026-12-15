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

---

# Round 2: ontology changes and re-extraction (smoke test, not final)

**Smoke test, not final**: gold answers are not human-checked, one run per side, model answers are not deterministic. `eval/questions.json` and the gold answers were not touched.

## What changed (ontology only; the quote check is unchanged)

| Change | Where |
|---|---|
| (a) Optional salary property on Job: `min`, `max`, `currency`, `period`. Stored as one `HAS_SALARY` self-edge of the Job (so it has evidence and follows the update flow); accepted only if a quote shows the amount: at least one amount, min not above max, and every amount's digits occur in the quote (`200k` shows 200000) | `Ontology.cs`, `OntologyValidator` (`salary_invalid`, `salary_not_in_span`), `ExtractionSchema`, `GraphFacts` (one readable fact "Job X has salary 50000 - 60000 EUR per year") |
| (b) One edge from company pages: `Company -LOCATED_IN-> Location` (headquarters), verbatim quote required; no job counts, nothing else | validator rejects every other edge on a company page; a company-to-location edge on a job page is rejected (`company_location_only_on_company_pages`) |
| (c) Closed vocabulary for Seniority: Junior, Mid, Senior, Lead (after the existing alias table) | validator reason `seniority_not_in_vocabulary` |
| Prompt | `prompts/extract.v5.md` (v4 was the first attempt, see below); `graph/ontology.md` updated; 263 unit tests pass |
| Eval | every question now stores a judge reason (the judge's own, or why it was not graded), the retrieval path and the source count |

Before state kept: `db/dump.sql.gz` of commit `19bb514` (still in git history), `eval/results.graph.before.json` (first graph run), `eval/results.graph.before-ontology.json` and
`eval/results.rag.before-ontology.json` (the runs just before this change), `eval/extraction-stats.before.txt`.

## Re-extraction (existing update flow: `reindex.mjs` per site, then ChunkPage, EmbedChunks, ExtractGraph; the version's evidence is deleted, re-extracted, edges without evidence pruned)

Two passes were run, both on all 229 weworkremotely and arbeitnow pages:

1. **`extract.v4`** (cost about $0.37): `unknown_node_ref` rejections rose from 29 to 593. The model wrote edges whose target was missing from `nodes` (`"nodes": []`) or wrote a type ("Location") instead of a ref. 0 of 325 company-page proposals were accepted. Result kept in `eval/extraction-stats.after-v4.txt`. During the pass the edge count first fell to 0 (chunks are replaced, their evidence goes with them) and rebuilt as versions finished.
2. **`extract.v5`** (cost about $0.47): the prompt states that every ref used by an edge must be declared in `nodes`, never a type or name as ref, with an example for a headquarters and for a salary. Result in `eval/extraction-stats.after.txt`.

Dead letters: 0 in both passes. Cost of this task: $0.8685 (total in `ai_usage` $0.3034 to $1.1719; the cap was $1 more).

### Proposals per page kind and edge type

| Page kind | Edge type | Before: stored / rejected | After (v5): stored / rejected |
|---|---|---:|---:|
| job | REQUIRES_SKILL | 959 / 222 | 775 / 199 |
| job | LOCATED_IN | 311 / 78 | 245 / 73 |
| job | POSTED_BY | 163 / 17 | 107 / 15 |
| job | HAS_SENIORITY | 88 / 68 | 56 / 67 |
| job | IN_CATEGORY | 70 / 30 | 39 / 14 |
| job | HAS_SALARY | not extracted | 133 / 13 |
| job | PART_OF | 1 / 0 | 0 / 0 |
| job | no edge type (invalid JSON) | 0 / 7 | 0 / 20 |
| company | LOCATED_IN (headquarters) | page skipped | 189 / 149 |

"Stored" counts evidence rows of model edges, "rejected" counts rejected log rows. Stored proposals on job pages are lower than before for every type; the reason was not investigated (Seniority is now closed, which explains only that row).

Stored graph after v5: nodes Skill 485, Company 145, Job 130, Location 94, Category 24, Seniority 4; edges REQUIRES_SKILL 724, LOCATED_IN 292 (109 of them Company to Location), POSTED_BY 139, HAS_SALARY 63, HAS_SENIORITY 54, IN_CATEGORY 30 (1,302 in total; before: 1,406). Seniority nodes now: Senior 29, Mid 14, Lead 6, Junior 5 (before: also Entry, Manager, Founding, Creative Strategist, Director, Commercial). 88 of the 99 weworkremotely company pages have at least one stored edge.

Rejections after v5: job pages `span_not_in_chunk` 265, `unknown_node_ref` 64, `endpoint_types_not_allowed` 34, `invalid_json` 20, `salary_invalid` 7, `company_location_only_on_company_pages` 6, `salary_not_in_span` 3, `seniority_not_in_vocabulary` 2; company pages `unknown_node_ref` 137 and `span_not_in_chunk` 12. The `unknown_node_ref` problem is smaller than with v4 (201 against 593) but still there, mostly on company pages.

## Eval, before and after (graph and RAG, each run once)

| Metric | Graph before | Graph after | RAG before | RAG after |
|---|---:|---:|---:|---:|
| Recall@5 | 56.4 % | **82.7 %** | 86.8 % | 86.8 % |
| Correctness (judge) | 23.1 % | **46.2 %** | 57.7 % | 65.4 % |
| Groundedness | 46.2 % | 57.9 % | 50.0 % | 44.0 % |
| Refusal on unanswerable | 100 % | 100 % | 100 % | 100 % |
| False refusals | 50.0 % | **26.9 %** | 7.7 % | 3.8 % |
| single-fact recall / correct | 60 / 20 | 100 / 60 | 100 / 80 | 100 / 90 |
| multi-source recall / correct | 36.1 / 0 | 91.7 / 16.7 | 94.4 / 50 | 94.4 / 66.7 |
| multi-hop recall / correct | 56.3 / 25 | 50 / 50 | 68.8 / 37.5 | 68.8 / 37.5 |
| listing recall / correct | 100 / 100 | 100 / 50 | 70 / 50 | 70 / 50 |

Graph still trails RAG (46.2 % against 65.4 % correct). Per-question traces: `eval/graph-diagnosis.after-ontology.json`; per-question results with judge reasons: `eval/results.graph.json`, `eval/results.rag.json`.

Caveats observed:
- **Recall@5 for graph counts a page as found when one of its facts is retrieved.** q03, q04, q09, q11, q12 and q15 now have recall 1 (the company pages are now in the facts, presumably through their headquarters edge; not checked per question) but are still wrong or refused, because the job counts they ask for are deliberately not extracted.
- RAG code, prompts and settings were not changed, yet its correctness moved from 57.7 % to 65.4 % (q06 and q13 became correct, q11 became answered but stayed wrong). Cause not investigated; the reindex re-chunked and re-embedded the pages, and the model is not deterministic. Treat differences of one question as noise.
- Graph groundedness (57.9 %) is judged on the cited fact texts.

## What changed per graph question (before to after)

Became correct: q01, q02, q06, q08, q14 (salary), q17, q22, q23. Became answered but still wrong: q05, q09, q13. Became wrong: q24 (answered before, refused now), q26 (judged correct before, wrong now). Unchanged wrong or refused: q03, q04, q11, q12, q15, q16, q18, q19, q20.

## Still unexplained: q17, q20, q23 (now with the judge's reason)

- **q17** (Detection Engineer, other roles of the company): wrong before, now correct. The answer lists Security Research Engineer and Senior Account Executive; judge: "accurately states the company and other roles". Recall is 0.5 (one gold page in the first five sources). The old failure is not explained by anything stored; the new facts were enough.
- **q23** (Principal Software Engineer in Germany, other technical product roles): wrong before, now correct; judge: "includes the correct company and lists roles consistent with the expected answer". Recall 0.5.
- **q20** (Fraud Prevention Engineer in Hamburg, "other Hamburg roles ... for that kind of company"): still wrong. Judge: "incorrectly states that other roles include the same Fraud Prevention Engineer position instead of listing the specified roles". Both gold pages (adjoe and the ACCELERATED Hamburg roles) are in the first five sources (recall 1), so the facts were there; the model answered about adjoe only and repeated the same role. The question is ambiguous ("that kind of company"); the expected answer names another employer (ACCELERATED). Cause on the model side, not diagnosed further.

## Still not fixed

- Job counts and "how many jobs" questions (q03, q04, q09, q11, q12, q15, q18, q16): not extracted by design (you ruled it out).
- q05 and q09 are answered but wrong (they ask for the headquarters and the job count together).
- q19, q24 (refused now), q26: not diagnosed.
- `span_not_in_chunk` is still the biggest rejection reason (265 on job pages); the quote check was not loosened.
