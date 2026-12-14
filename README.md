# <Project name>

<One-paragraph summary of what the app does.>

## Requirements checklist

<!-- Copy every requirement from the assessment PDF here and tick them off. -->
- [ ] …

## Tech stack

- **Web**: React 19 + Vite + TypeScript, TanStack Query, React Router, zod. Served by nginx in Docker.
- **API**: Node 24 + Express 5 + TypeScript, zod validation, problem+json errors.

## How to run

### Docker (recommended)

```bash
docker compose up --build
```

| What | URL |
|---|---|
| UI | http://localhost:8080 |
| API | http://localhost:4000/api/health |

Ports can be changed with `WEB_PORT` / `API_PORT`.

### From source

Prerequisites: Node 22+, pnpm.

```bash
pnpm install:all
pnpm dev          # API on :4000, UI on :5173 (proxies /api to the API)
```

### Tests

```bash
pnpm test
```

## Architecture

<Diagram / description.>

## API

| Method | Path | Result |
|---|---|---|
| `GET` | `/api/health` | `{ "status": "ok" }` |

## Design decisions & trade-offs

See [docs/DECISIONS.md](docs/DECISIONS.md).

## What I'd do with more time

- …
