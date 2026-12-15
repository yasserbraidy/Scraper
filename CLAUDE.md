# CLAUDE.md

Rules for working in this repository (Phase 2: RAG and GraphRAG on top of the Phase 1 crawler).

## Secrets

- Never read, print, log or commit `.env` or any file or value that holds a key, token or password.
  `.env.example` (placeholders only) may be read.
- `OPENAI_API_KEY` is read **only from the process environment** (never from a file in the repo, never from `appsettings*.json`,
  never echoed in logs, errors, test output or commit messages). Code that needs it takes it through configuration
  binding of the environment variable; a missing key must fail the AI job with a clear error, not crash the host.

## Workflow

- Work in stages (see `docs/phase2-plan.md`). Make **one git commit after every finished stage**, with a clear
  conventional-commit message (`feat(ai): ...`, `feat(search): ...`, `test: ...`, `docs: ...`).
- Before each commit run `dotnet build Scraper.slnx` and `dotnet test tests/Scraper.UnitTests`; both must pass. Also run the
  client checks (`npm run lint && npm test && npm run build` in `src/Scraper.Client`) when the client changed, and
  `dotnet format Scraper.slnx --verify-no-changes --severity error` as CI does.
- Do not commit generated secrets, `bin/`, `obj/`, `node_modules/`, or `.env`.
- Never push or merge without being asked.

## Architecture conventions (keep the existing ones)

- Clean Architecture: `Scraper.Domain` (no dependencies) <- `Scraper.Application` (ports, CQRS) <- `Scraper.Infrastructure`
  (EF Core, RabbitMQ, Redis, HTTP clients) <- `Scraper.Api` / `Scraper.Worker` / `Scraper.Migrator`.
- CQRS with MediatR: commands implement `ICommand`/`ICommand<T>`, queries `IQuery<T>`, handlers return `Result`/`Result<T>`
  (no exceptions for expected failures). Features live in `Application/Features/<Area>/` as `*Dtos.cs` + `*Handlers.cs`.
  Validators are FluentValidation, run by the existing pipeline behavior.
- Ports are interfaces in `Application/Abstractions`; implementations are in `Infrastructure` and registered in
  `Infrastructure/DependencyInjection.cs`. Persistence goes through repositories and `IUnitOfWork`; schema changes are EF Core
  migrations applied by `Scraper.Migrator`.
- Controllers stay thin: they send a command or query and map the `Result` with `ToActionResult`. Same JWT policies as Phase 1.
- Worker jobs must be idempotent (running a job twice, or on two workers, equals running it once), as the crawl jobs are.

## AI rules

- **All LLM and embedding calls go through two swappable interfaces**, `ILlmClient` and `IEmbeddingClient`
  (in `Application/Abstractions`), with an OpenAI implementation in `Infrastructure`. No other code references an OpenAI type,
  URL or model name.
- **Model names, dimensions, prices and limits come from configuration** (an `Ai` options section), never from code constants.
- **Model work never runs inside an API request.** It is a queued job on the workers, reusing Phase 1 retries, exponential
  backoff and the dead-letter queue. The API may only enqueue, read results, and (for `/ask`) call the model for the
  one interactive answer through the same interfaces; embedding or extracting content is always a job.
- **Cache by content hash**: the cache key is `sha256(model | prompt version | input)`; unchanged content is never embedded or
  extracted twice. A cache hit is recorded as a call with zero cost.
- **Record cost per call** (`ai_usage`: operation, model, input/output tokens, computed cost, cache hit, job id, latency) so the
  total cost of indexing can be reported.
- Prompt templates live in the repository (`prompts/`), versioned; the version is part of the cache key.
- LLM output is validated (JSON schema / ontology) before it is stored; invalid output is rejected and logged, never stored.

## Tests

- Every new .NET test method carries an XML doc comment: `/// <summary>what it proves</summary>`.
- Unit tests use saved fixtures or fakes: no network, no Docker, no real model calls (fake `ILlmClient` / `IEmbeddingClient`).
- Follow the existing xUnit style in `tests/Scraper.UnitTests`.
