# Ontology (Track 1: GraphRAG)

Domain: remote job postings (We Work Remotely, Arbeitnow; Remote OK is excluded from AI processing, see the README).
The graph is a **typed** graph: only the node and edge types below exist, and an edge type is only allowed between the
endpoint types listed. Anything else produced by the model is rejected by `OntologyValidator` and logged, never stored.
The same table is encoded in `Scraper.Domain/Graph/Ontology.cs` (the code is what is enforced; this file is the reference).

## Node types (5)

| Type | Meaning | Identity (two mentions are the same node when...) |
|---|---|---|
| `Job` | One job posting | the same source URL (a posting page is one Job; its title is its name) |
| `Company` | An employer | same normalized name (case, accents, punctuation and legal suffixes Inc/LLC/Ltd/GmbH/AG/SE/Corp removed) |
| `Skill` | A technology, tool or discipline | same normalized name after the alias table (`js` = `javascript`, `k8s` = `kubernetes`, `golang` = `go`, ...) |
| `Location` | A city, region or country | same normalized name after the alias table (`münchen` = `munich`, `usa` = `united states`, ...) |
| `Category` | A job category (for example "Back-End Programming") | same normalized name |

## Edge types (6 extracted + 1 from links)

| Edge | From -> To | Properties | Meaning |
|---|---|---|---|
| `POSTED_BY` | Job -> Company | | the posting was published by the company |
| `REQUIRES_SKILL` | Job -> Skill | `kind`: `required` or `preferred` | the posting asks for the skill |
| `LOCATED_IN` | Job -> Location | `remote`: true/false | where the job is based or open to |
| `IN_CATEGORY` | Job -> Category | | the posting's category |
| `HQ_IN` | Company -> Location | | the company's headquarters |
| `RELATED_SKILL` | Skill -> Skill | | the text itself pairs two skills ("React/Next.js"); never inferred |

| `LINKS_TO` (bonus) | Job -> Company, Company -> Job | | built from the crawler's link table, never by the model: a posting links to the company profile it points to and back. Evidence is the link URL. Switch off with `Ai:GraphLinkEdges=false` and re-index to compare |

Every edge carries at least one **evidence** row: the chunk it came from, the source URL and a verbatim `span` of the chunk
(checked to be a substring). An edge without evidence is deleted.

## Entity resolution

Applied by `EntityResolver` (pure, unit-tested). Each merge is recorded in `kg_merge_log` with the rule that caused it and
the original spelling stays in `kg_alias`, so every merge can be audited (`scripts/export-merges.mjs` samples 20 for the hand check).

1. `exact`: same type and same normalized text.
2. `suffix`: company names equal after removing legal suffixes (`Acme GmbH` = `Acme`).
3. `alias`: skill and location names equal after the alias table.
4. `accent`: equal after removing accents (`Düsseldorf` = `Dusseldorf`).

Rules deliberately **not** applied: fuzzy or embedding similarity between names (too many false merges such as `Go`/`Golang
Inc`), and merging a skill with a company of the same name (different types never merge).

## Linking questions to nodes

A question is linked to every node one of whose spellings occurs in it (alias match). When none does, and `Ai:GraphLinkMaxDistance`
is above 0, the question is embedded and linked to nodes whose "Type: Name" embedding is within that cosine distance
(`kg_node.embedding`, HNSW). Node embeddings are written by the extraction job.

## Updates

When a page gets a new version its old chunks stop being current. The graph is updated by: (1) deleting the evidence rows of the
page's non-current chunks, (2) extracting the new version, (3) deleting edges that have no evidence left, (4) deleting nodes that
have no edge left. Running it twice gives the same graph.

## Known limits

Job pages are shallow (a job points to a company, some skills and a place), so most multi-hop questions have chains of only
two or three edges. Listing pages (category pages) are not extracted; their links are the bonus `LINKS_TO` idea and are not part
of this ontology.
