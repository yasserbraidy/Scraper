# Evaluation

`questions.json` holds 30 questions (10 single-fact, 6 multi-source, 8 multi-hop, 2 listing, 4 unanswerable), each with
`expected_answer`, `source_urls` (the pages that contain the answer) and `gold_status`.

**The set is a draft.** Every question was drafted from the cleaned sample documents in `docs/sample-data/`, and the expected
answers have to be checked against the live pages by a person. Every gold answer carries a `gold_status`: `human checked` (a person compared it with the live page), `verified against stored chunks (auto)` (compared with the text in `page_chunks`, not by a person) or `needs human check`;
do not report results as final while any are not `human checked`. Gold evidence is by page URL; chunk ids exist only after indexing, so adding them needs a running, indexed stack. The unanswerable questions were chosen because the corpus
does not contain the answer.

Run (needs the stack up and a key exported in the shell for the answer and judge calls):

```bash
EVAL_EMAIL=... EVAL_PASSWORD=... node scripts/eval.mjs --mode rag --sample 10
```

Once the pages are indexed, `node scripts/eval-resolve-chunks.mjs` adds `evidence_chunks` (chunk ids of each source page) to every question; picking the chunk that really holds the answer stays a human check.

Run both modes (`--mode rag`, then `--mode graph`): it writes `results.<mode>.json`, the two side by side per category in `results.json`, and, with `--sample`, `handcheck.<mode>.md` for grading ten answers by hand.
Metrics: groundedness (`prompts/grounded.v1.md`: every claim supported by the cited snippets), Recall@5 (expected pages among the first five retrieved), correctness (LLM judge, `prompts/judge.v1.md`), refusal
rate on the unanswerable questions.
