# Scraper.Client

React 19 + TypeScript (Vite) console for the distributed scraper: login, live dashboard, search and document pages.
It is built into `build/` and served by `Scraper.Api` from `wwwroot` (same origin as `/api/v1`).

## Layers (`src/`)

| Folder | Role |
|---|---|
| `domain/` | Types, role rules, snippet parsing. No dependencies. |
| `application/` | Ports (interfaces), auth provider, react-query hooks. Depends on `domain` only. |
| `infrastructure/` | `fetch` client (in-memory access token, single-flight refresh on 401) and the API adapters. |
| `presentation/` | Routes, layout, pages, components, CSS. |

## Commands

```bash
npm install
npm run dev        # http://localhost:5273, proxies /api to http://localhost:5080
npm run lint
npm run typecheck
npm test
npm run build      # output: build/
```

`VITE_API_BASE_URL` (default `/api/v1`) sets the API base at build time. The refresh token lives in an HttpOnly
cookie; the access token is kept in memory only and restored on load through `/auth/refresh`.
