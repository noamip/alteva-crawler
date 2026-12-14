# Project notes for Claude Code

Timed take-home assessment (4.5h). Requirements live in the assessment PDF; README.md holds the checklist.

## Layout
- `api/` — Express 5 + TypeScript (ESM, `nodenext`: relative imports need `.js`). Entry `src/server.ts`, app factory `src/app.ts`, errors in `src/http.ts` (throw `HttpError` or a `ZodError`; the handler emits problem+json).
- `web/` — React 19 + Vite + TS. `src/api/client.ts` `apiFetch(path, zodSchema)` validates responses. Dev server proxies `/api` → :4000.
- `docker-compose.yml` — `web` (nginx, proxies `/api` to `api`) on :8080, `api` on :4000.

## Commands (from repo root)
- `pnpm dev` / `pnpm test` / `pnpm build` / `pnpm lint`
- `docker compose up --build`

## Working rules
- Build the core end-to-end flow first, then polish. Small steps, commit after each working step.
- Validate input on both client and server with zod. Every screen needs loading, empty and error states.
- Keep README checklist and docs/DECISIONS.md updated as you go.
- Library versions are recent (React 19, React Router 8, Zod 4, Vite 8, Express 5, TypeScript 7). Check current APIs with context7 before using an unfamiliar one.
- Before submitting: run the app with Playwright, click through every flow, and save screenshots to docs/images/ for the README.
