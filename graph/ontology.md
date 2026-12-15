# Ontology (Track 1: GraphRAG)

Domain: remote job postings (We Work Remotely, Arbeitnow; Remote OK is excluded from AI processing, see the README).
The graph is a **typed** graph: only the node and edge types below exist, and an edge type is only allowed between the
endpoint types listed. Anything else produced by the model is rejected by `OntologyValidator` and logged, never stored.
The same table is encoded in `Scraper.Domain/Graph/Ontology.cs` (the code is what is enforced; this file is the reference).

## Node types (6)

| Type | Definition | Example | Identity (two mentions are the same node when...) |
|---|---|---|---|
| `Job` | One job posting (a page of a job board). | "Senior Rust Engineer" at `weworkremotely.com/remote-jobs/acme-senior-rust-engineer` | the same source URL (its title is its name; never created by the model) |
| `Company` | An employer that posts jobs. | "Acme GmbH" | same normalized name: case, accents, punctuation and legal suffixes (Inc, LLC, Ltd, GmbH, AG, SE, Corp...) removed |
| `Skill` | A technology, tool, language or method a job asks for (not a soft skill). | "Kubernetes" | same normalized name after the alias table (`js` = `javascript`, `k8s` = `kubernetes`, `golang` = `go`...) |
| `Location` | A city, region or country where a job is based or open to. | "Berlin", "Germany", "Anywhere" | same normalized name after the alias table (`münchen` = `munich`, `usa` = `united states`...) |
| `Category` | The job board's own category of a posting. | "Back-End Programming" | same normalized name |
| `Seniority` | The level a posting is for. **Closed vocabulary: Junior, Mid, Senior, Lead** (enforced by `OntologyValidator`; any other name, such as a job title or "Manager", is rejected as `seniority_not_in_vocabulary`). | "Senior" | same level after the alias table (`sr` = `senior`, `entry level` = `junior`, `principal` = `lead`...) |

## Edge types (7 extracted + 1 from links)

| Edge | From -> To | Properties | Definition | Example |
|---|---|---|---|---|
| `POSTED_BY` | Job -> Company | | the posting was published by the company | Senior Rust Engineer `POSTED_BY` Acme GmbH |
| `REQUIRES_SKILL` | Job -> Skill | `kind`: `required` or `nice_to_have` | the posting asks for the skill; "nice to have", "bonus" and "preferred" are `nice_to_have` | Senior Rust Engineer `REQUIRES_SKILL` Kubernetes (`nice_to_have`) |
| `LOCATED_IN` | Job -> Location | `remote`: true/false | where the job is based or open to | Senior Rust Engineer `LOCATED_IN` Germany (`remote: true`) |
| `LOCATED_IN` | Company -> Location | | the company's **headquarters**, read only from a company profile page and only when the text says headquarters, HQ or head office. This is the only thing extracted from company pages (no job counts, nothing else) | Acme GmbH `LOCATED_IN` Berlin |
| `IN_CATEGORY` | Job -> Category | | the posting's category | Senior Rust Engineer `IN_CATEGORY` Back-End Programming |
| `HAS_SENIORITY` | Job -> Seniority | | the level the posting is for | Senior Rust Engineer `HAS_SENIORITY` Senior |
| `HAS_SALARY` | Job -> Job (itself) | `min`, `max` (numbers), `currency` (3 letters), `period` (hour, day, month, year) | **the salary property of a Job**, optional, only when the posting states an amount. Stored as a self-referencing edge so that it has evidence and follows the update flow; shown to the answer model as one fact ("Job X has salary 50000 - 60000 EUR per year"). At least one of min and max is required, min is not above max, and the digits of every amount must occur in the quote (`200k` shows 200000) | Senior Rust Engineer `HAS_SALARY` (itself) {min 50000, max 60000, EUR, year} |
| `PART_OF` | Skill -> Skill | | the first skill is a part, framework or member of the second; only when the text says so, never inferred | Next.js `PART_OF` React |
| `LINKS_TO` (bonus) | Job -> Company, Company -> Job | | built from the crawler's link table, never by the model: a posting links to the company profile it points to and back. Evidence is the link URL. Switch off with `Ai:GraphLinkEdges=false` and re-index to compare | |

The model is held to this ontology twice: the structured-output request carries a strict JSON schema generated from it
(`ExtractionSchema`, only these node and edge types, the properties `kind`, `remote`, `min`, `max`, `currency`, `period`, no extra fields), and `OntologyValidator` checks the reply again before
anything is stored (endpoint types, verbatim span). Invalid output is rejected and logged, never stored.

Every edge carries at least one **evidence** row: the chunk it came from, the source URL and a verbatim `span` of the chunk
(checked to be a substring). An edge without evidence is deleted.

## Entity resolution

Applied by `EntityResolver` (pure, unit-tested). Each merge is recorded in `kg_merge_log` with the rule that caused it and
the original spelling stays in `kg_alias`, so every merge can be audited (`scripts/export-merges.mjs` samples 20 for the hand check).

1. `exact`: same type and same normalized text.
2. `suffix`: company names equal after removing legal suffixes (`Acme GmbH` = `Acme`).
3. `alias`: skill and location names equal after the alias table.
4. `accent`: equal after removing accents (`Düsseldorf` = `Dusseldorf`).

5. `llm` (last resort, `Ai:EntityMergeLlm`): only for a name that no rule merged and that has existing nodes of the same type whose
   words strictly contain it or are contained by it (`Stripe` / `Stripe Payments`). A model is shown at most three such candidates and
   merges only on a confident "same" naming one of them; "not sure", an invalid reply or a failed call keep the nodes apart.
   Logged in `kg_merge_log` with rule `llm`.

Rules deliberately **not** applied: fuzzy or embedding similarity as a merge decision (too many false merges such as `Go`/`Golang
Inc`; the model check above only ever sees strict word-subset candidates), and merging a skill with a company of the same name (different types never merge).

## Linking questions to nodes

A question is linked to every node one of whose spellings occurs in it (alias match). When none does, and `Ai:GraphLinkMaxDistance`
is above 0, the question is embedded and linked to nodes whose "Type: Name" embedding is within that cosine distance
(`kg_node.embedding`, HNSW). Node embeddings are written by the extraction job.

## Updates

When a page gets a new version its old chunks stop being current. The graph is updated by: (1) deleting the evidence rows of the
page's non-current chunks, (2) extracting the new version, (3) deleting edges that have no evidence left, (4) deleting nodes that
have no edge left. Running it twice gives the same graph.

## Known limits

Company profile pages (`/company/<slug>`) yield **one edge only**, the headquarters (`Company LOCATED_IN Location`) with a verbatim quote. The number of jobs a
company has posted, its job list and everything else on those pages are **not** extracted (the validator rejects every other edge on a company page as
`company_page_edge_not_allowed`); they remain searchable by RAG. A company-to-location edge from a job page is rejected as `company_location_only_on_company_pages`.
(Before prompt `extract.v4` company pages were skipped altogether, because no edge could start at a Company.)

Salary is a property of the Job (one `HAS_SALARY` self-edge per job); there is no salary node. Currency is the 3-letter code the model gives, not a quote.

Job pages are shallow (a job points to a company, some skills and a place), so most multi-hop questions have chains of only
two or three edges. Listing pages (category pages) are not extracted; their links are only used through the bonus `LINKS_TO` edges.
