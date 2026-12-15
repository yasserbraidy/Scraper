# Evaluation

`questions.json` holds 30 questions (10 single-fact, 6 multi-source, 8 multi-hop, 2 listing, 4 unanswerable), each with
`expected_answer`, `source_urls` (the pages that contain the answer) and `verified`.

**The set is a draft.** Every question was drafted from the cleaned sample documents in `docs/sample-data/`, and the expected
answers have to be checked against the live pages by a person. Questions stay `"verified": false` until that is done;
do not report results as final while any are unverified. The unanswerable questions were chosen because the corpus
does not contain the answer.

Run (needs the stack up and a key exported in the shell for the answer and judge calls):

```bash
EVAL_EMAIL=... EVAL_PASSWORD=... node scripts/eval.mjs --mode rag --sample 10
```

It writes `results.<mode>.json` and, with `--sample`, `handcheck.<mode>.md` for grading ten answers by hand.
Metrics: Recall@5 (expected pages among the first five retrieved), correctness (LLM judge, `prompts/judge.v1.md`), refusal
rate on the unanswerable questions.
