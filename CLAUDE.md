# Project notes for Claude Code

Timed take-home (Alteva, Senior Software Engineer): job-based web crawler. Requirements are in the assessment PDF; README.md documents decisions.

## Layout
- `src/Crawler.Domain` — entities (CrawlJob, CrawlPage, PageLink) and pure logic (UrlNormalizer, PageLinkAnalyzer, DomainLinkRatio). No dependencies.
- `src/Crawler.Contracts` — message contracts (CrawlPageRequested).
- `src/Crawler.Infrastructure` — EF Core/Postgres (snake_case), migrations, MassTransit + RabbitMQ with EF outbox, HTTP fetcher, logging/health helpers.
- `src/Crawler.Api` — minimal API endpoints under /api/jobs; applies migrations on startup.
- `src/Crawler.Worker` — CrawlPageConsumer → CrawlPageHandler (idempotent; locks the job row).
- `tests/` — xUnit unit tests; integration tests use Testcontainers (Docker required).
- `web/` — React 19 + Vite + TS, TanStack Query, React Router 8, zod-validated API client.

## Commands
- `export PATH="$HOME/.dotnet:$PATH"` (SDK is installed in ~/.dotnet)
- `dotnet build`, `dotnet test`
- `dotnet ef migrations add <Name> -p src/Crawler.Infrastructure -s src/Crawler.Api -o Persistence/Migrations`
- `docker compose up --build` — UI :8080, API :5080, RabbitMQ UI :15672, Postgres :5433
- `cd web && pnpm dev | pnpm build | pnpm lint | pnpm test`

## Working rules
- Small steps, commit after each working step. TreatWarningsAsErrors is on.
- React components are arrow functions (`export const Page = () => {...}`); plain helpers may stay function declarations.
- Library versions are recent (React 19, React Router 8, Zod 4, Vite 8). Check current APIs with context7 when unsure.
