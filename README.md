# Job-Based Web Crawler

Submit a URL; the system crawls the site asynchronously up to a maximum depth, stores every page with its outgoing
links and **Domain Link Ratio** (internal links / all outgoing links), and shows the result as a tree in a React UI.

| Layer | Tech |
|---|---|
| Crawl API | ASP.NET Core 8 minimal APIs, EF Core 8, Swagger (Swashbuckle) |
| Crawl Worker | .NET 8, AngleSharp, `Microsoft.Extensions.Http.Resilience` — runs as **2 replicas** |
| Messaging | RabbitMQ 3.13 via MassTransit 8 (EF Core transactional outbox + inbox) |
| Database | PostgreSQL 17 |
| UI | React 19 + Vite + TypeScript, TanStack Query, React Router, zod (served by nginx) |

## How to run locally

Prerequisite: Docker Desktop (or Docker Engine + Compose v2).

```bash
docker compose up --build
```

| What | URL |
|---|---|
| UI | http://localhost:8080 |
| API + Swagger UI | http://localhost:5080/swagger |
| API health | http://localhost:5080/health/ready |
| RabbitMQ management | http://localhost:15672 (crawler / crawler) |
| PostgreSQL | localhost:5433 (crawler / crawler, database `crawler`) |

- The API applies EF Core migrations on startup; workers start once the API is healthy.
- Ports can be changed with `WEB_PORT`, `API_PORT`, `POSTGRES_PORT`, `RABBITMQ_PORT`, `RABBITMQ_UI_PORT`.
- Stop with `docker compose down` (add `-v` to delete the database volume).
- A crawl-friendly site to try: `https://books.toscrape.com/` with max depth 1.

### Run from source (optional)

Prerequisites: .NET 8 SDK, Node 22+, pnpm, Docker.

```bash
docker compose up -d postgres rabbitmq
dotnet run --project src/Crawler.Api      # http://localhost:5080
dotnet run --project src/Crawler.Worker   # health on http://localhost:5081
cd web && pnpm install && pnpm dev        # http://localhost:5173, proxies /api to :5080
```

### Tests

```bash
dotnet test                 # unit + integration (integration needs Docker running)
cd web && pnpm test         # UI tests
```

- **`tests/Crawler.UnitTests` (84)**: URL normalization (relative links, `../`, protocol-relative, query, fragments,
  default ports, credentials, non-http schemes), Domain Link Ratio, link de-duplication, HTML link extraction
  (`<a>`, `<area>`, `<base href>`), job status transitions, and the **redirect policy** of the page fetcher (all
  redirect codes, relative `Location`, HTTPS → HTTP upgrade/refusal, off-domain, loop, more than 5 hops, missing
  `Location`, non-http targets), case-insensitive HTML media types, and the page timeout (a body that never completes
  → `Timed out`; a body that throws `IOException` / `InvalidDataException` → `Response could not be read`; caller
  cancellation is not reported as a timeout).
- **`tests/Crawler.IntegrationTests` (15)**: the real worker pipeline against **PostgreSQL in Testcontainers** (a
  throwaway container on a random port, migrated from scratch — it never touches the docker-compose database) and a
  **local HTML fixture site** (`Fixtures/site`) served by a fake HTTP handler — no network. Covers: full crawl to max
  depth (expected pages, parent → child edges, ratios, `www.` host, PDF skipped, 404 failed), a site with redirects
  (308 trailing slash, final URL as link base, redirect-target de-dup, loop failed, off-domain skipped), the **same message
  delivered twice, and three times concurrently, without duplicate rows or messages**, page limit, max depth 0, start
  page failure fails the job, a skipped start page (JSON response, off-domain redirect) fails the job with
  `Start page was not crawled: …`, canceled job is not crawled, unknown page is rejected as poison, and the **dead-letter
  path through the real MassTransit consumers** (dead-lettered child → page `Failed`, job `Completed`; dead-lettered
  start page → job `Failed`; unknown page ignored; redelivered fault is a no-op).
- **`web` (34)**: Start Crawl validation (client and server field errors, navigation); `url` (`https://` default for
  URLs without a scheme, rejected schemes); page tree (columns, default expansion, path filter, expand/collapse all,
  child counts, max-depth label, links panel with filter); crawl summary and page-limit warning; `format` (durations
  and the job timeline, including a job that finished without starting); `CopyButton` (copy and clipboard failure);
  Job Details (an unknown job stops polling; a failed refresh keeps the job visible with a retry note).
- **CI** (`.github/workflows/ci.yml`): .NET build + all tests, web lint + test + build, `docker compose build`.

## Screenshots

| Start crawl (validation) | Job running (live progress, cancel) |
|---|---|
| ![Validation](docs/images/validation.png) | ![Job running](docs/images/job-running.png) |
| **Job completed: summary + page tree** (DLR bars, ↪ = redirected) | **Outgoing links panel (All / Internal / External)** |
| ![Job completed](docs/images/job-completed.png) | ![Page links](docs/images/page-links.png) |
| **Filtering the tree by path** | **Failed job (reason shown prominently)** |
| ![Tree filter](docs/images/tree-filter.png) | ![Failed job](docs/images/job-failed.png) |
| **History** | **API (Swagger UI)** |
| ![History](docs/images/history.png) | ![Swagger](docs/images/swagger.png) |

## Architecture

```mermaid
flowchart LR
    UI["React UI<br/>(nginx :8080)"] -- "/api" --> API["Crawl API<br/>(ASP.NET Core)"]
    API -- "job + root page + outbox row<br/>(one transaction)" --> DB[("PostgreSQL")]
    DB -. "outbox delivery" .-> MQ{{"RabbitMQ<br/>crawl-page"}}
    MQ --> W1["Worker 1"]
    MQ --> W2["Worker 2"]
    W1 & W2 -- "page result + links + child pages<br/>+ outbox rows (one transaction)" --> DB
    MQ -. "poison / retries exhausted" .-> DLQ{{"crawl-page_error"}}
    MQ -. "Fault of CrawlPageRequested" .-> FC["Fault consumer<br/>(page → Failed,<br/>job completes)"]
    FC --> DB
```

**One message per page.** Creating a job inserts the job, its root page (status `Queued`) and a `CrawlPageRequested`
message in one transaction. A worker fetches the page, stores the result and its links, inserts newly discovered
internal pages as `Queued` and publishes one message per new page — again in one transaction. The job is
`Completed` when no page is `Queued` any more. Because work is split per page, any number of workers can crawl the
same job in parallel.

**Projects (clean architecture):**

| Project | Responsibility |
|---|---|
| `Crawler.Domain` | Entities (`CrawlJob`, `CrawlPage`, `PageLink`) with their state rules, and pure logic: `UrlNormalizer`, `PageLinkAnalyzer`, `DomainLinkRatio`. No dependencies. |
| `Crawler.Contracts` | Message contracts shared by API and worker. |
| `Crawler.Infrastructure` | EF Core model + migrations, MassTransit/RabbitMQ setup, HTTP page fetcher with resilience, HTML link extraction, logging and health check helpers. |
| `Crawler.Api` | REST endpoints, validation, job creation/cancel commands and read queries. |
| `Crawler.Worker` | `CrawlPageConsumer` (transport concerns: retry, outbox, log scope) → `CrawlPageHandler` (the crawl step). |

## API

Base path `/api/jobs`. JSON, enums as strings, timestamps in UTC. Errors are `application/problem+json`.
Interactive docs: **http://localhost:5080/swagger** (OpenAPI JSON at `/swagger/v1/swagger.json`).

| Method | Path | Result |
|---|---|---|
| `POST` | `/api/jobs` | Body `{ "url": "https://example.com", "maxDepth": 2 }` (`maxDepth` optional, default 2, max 5; a URL without a scheme such as `example.com` is treated as `https://`). **202** + `Location` + `{ "jobId" }`. **400** with field errors. |
| `GET` | `/api/jobs/{jobId}` | Status, timestamps, failure reason, `pageLimitReached` and progress `pages { total, queued, crawled, skipped, failed }`. **404** if unknown. Polled by the UI. |
| `GET` | `/api/jobs/{jobId}/tree` | Nested page tree: URL, final URL after redirects, depth, status, HTTP status, link counts, `domainLinkRatio`, error, `children`. |
| `GET` | `/api/jobs/{jobId}/pages/{pageId}/links` | Outgoing links of one page: `[{ url, isInternal }]` (loaded on demand by the UI). |
| `GET` | `/api/jobs?page=1&pageSize=20` | History, newest first: `{ items, page, pageSize, totalCount }`. `pageSize` 1–100. |
| `POST` | `/api/jobs/{jobId}/cancel` | **204** canceled, **409** already finished, **404** unknown. |
| `GET` | `/health/live`, `/health/ready` | Liveness (process up) and readiness (PostgreSQL + RabbitMQ bus). Same endpoints on the worker. |

## Crawling rules

- **Job URL input**: a URL typed without a scheme (`example.com`, `localhost:8080/x`) is treated as `https://`; any scheme
  other than http/https (`mailto:`, `javascript:`, `ftp://`, `file://`) is rejected, on the server and in the form.
- **Normalization** (`UrlNormalizer`): resolve relative links against the page URL (or `<base href>`), keep only
  `http`/`https`, lower-case scheme and host, remove default port, fragment and user info, empty path becomes `/`.
  The query string is kept because it can identify a different page. Trailing slashes are not changed
  (`/a` and `/a/` can be different resources).
- **Outgoing links** are the distinct normalized `href`s of `<a>` and `<area>` elements. `mailto:`, `tel:`,
  `javascript:` and other non-http(s) links are ignored and do not count toward the ratio.
- A fragment-only link such as `#top` resolves to the page's own URL, so it counts as one internal link (a self-link).
- **Starting domain** = host of the job URL. A leading `www.` is ignored, so `example.com` and `www.example.com` are
  the same site; subdomains such as `blog.example.com` are external. Same-site links are queued under the starting
  host so a page reachable via both hosts is crawled once.
- **Domain Link Ratio** = internal links / all outgoing links; **0** when a page has no outgoing links.
- **Only internal links are followed**, breadth-first by message order, while `depth < maxDepth` (root = depth 0).
- **De-duplication**: a normalized URL is stored and crawled at most once per job (unique key on `(job_id, url_hash)`).
- **HTML only**: pages whose `Content-Type` is not `text/html` / `application/xhtml+xml` are marked `Skipped`
  (the body is not downloaded). HTML bodies are read up to 2 MB.
- **Limits**: max **200 pages per job** (configurable `Crawl:MaxPagesPerJob`; skipped and failed pages count), max
  depth 5 per request. When the limit drops internal links, the job records `pageLimitReached = true` and the UI shows
  a warning.
- **Redirects**: see [Redirect policy](#redirect-policy).
- **HTTP**: 10 s per attempt, up to 2 retries with exponential backoff + jitter on transient failures (network errors,
  408, 429, 5xx), 30 s per request until headers arrive, and about 45 s per page including redirects and body (a
  server that stalls mid-body cannot block a worker slot). A connection dropped or an undecodable body while reading
  marks the page `Failed` ("Response could not be read: …") instead of dead-lettering the message. No circuit breaker
  on purpose: a single shared breaker would let one broken site pause crawling for every job.
- **Failures**: a page that still fails is stored as `Failed` with the reason (e.g. `HTTP 404`, `Timed out`) and the
  crawl continues.
- **Start page not crawled → job `Failed`**: a job is only useful if its start page was crawled, so
  - start page `Failed` while fetching (HTTP error, timeout, redirect loop …) → job `Failed`:
    `Start page could not be fetched: <page reason>`;
  - start page message dead-lettered (a processing failure, not necessarily a fetch failure) → job `Failed`:
    `Start page could not be processed: <page reason>`;
  - start page `Skipped` (not HTML, off-domain redirect, refused HTTPS → HTTP redirect …) → job `Failed`:
    `Start page was not crawled: <page reason>`, e.g. `Start page was not crawled: Not HTML (application/json)`.

  The same rule (`CrawlJob.FailIfStartPageNotCrawled`) is applied by the crawl handler and the dead-letter fault
  consumer. A start page skipped because the job was already canceled keeps the job `Canceled`.

### Redirect policy

The worker follows redirects itself (auto-redirect is off) so every hop can be checked:

| Situation | Result |
|---|---|
| 301 / 302 / 303 / 307 / 308 with a `Location` (relative or absolute) on the same site | Followed, **up to 5 hops** |
| Final page reached | Page is `Crawled`; the **final URL is stored** (`finalUrl`) and used as the base for relative links (`/docs` → `/docs/` makes `intro.html` resolve to `/docs/intro.html`) |
| Final URL was already crawled by another page of the job (e.g. `/old` → `/about` and `/about` linked directly) | Page is `Skipped` as `Duplicate: …`; links already known as some page's redirect target are not queued again |
| Redirect to another site (host differs from the start domain, ignoring `www.`) | `Skipped` — "Redirected off-domain to …"; the other site is never requested |
| HTTPS → HTTP on the **same host** (e.g. quotes.toscrape.com sends `https://…/author/X` → `308 http://…/author/X/`) | Upgraded: the HTTPS version of the target is requested instead. **No request is ever sent over HTTP after HTTPS.** |
| HTTPS → HTTP to another host, or the upgraded URL redirects back to HTTP | `Skipped` — "Refused HTTPS → HTTP redirect to …" |
| Redirect to a non-http(s) URL (`mailto:`, `ftp:` …) | `Skipped` — "Redirect to unsupported URL …" |
| Redirect loop, more than 5 hops, or 3xx without `Location` | `Failed` with that reason. **Not retried**: it is a deterministic result, so the message completes normally (no message retry, no DLQ). |

When the **start page** ends `Skipped` because of a redirect, the job fails (see "Start page not crawled" above).

Why upgrade instead of refusing every HTTPS → HTTP redirect: a site that redirects its HTTPS pages to HTTP on the same
host is almost always a misconfigured proxy that still serves the HTTPS URL. Refusing would lose those pages (40 of
~150 pages on quotes.toscrape.com); upgrading keeps the "never downgrade" guarantee and still crawls them.

## Event-driven design

### Message schema

Queue `crawl-page` (bound to the MassTransit exchange `Crawler.Contracts:CrawlPageRequested`):

```jsonc
{
  "jobId": "3f0c…",      // GUID, also used as the message CorrelationId
  "pageId": "9b1e…",     // GUID of the crawl_pages row, which already exists with status Queued
  "url": "https://example.com/about",
  "depth": 1
}
```

The message only identifies work; the database row is the source of truth. `url` and `depth` are carried for logs and
debugging.

### Idempotency strategy (at-least-once delivery)

1. **Page row created before its message.** The message refers to an existing `crawl_pages` row with status `Queued`.
2. **Status check under a row lock.** The handler fetches the page, then locks the job row
   (`SELECT … FROM crawl_jobs WHERE id = @job FOR UPDATE`) and re-reads the page. If it is no longer `Queued`, the
   delivery is a duplicate and is acknowledged without changes. The lock also serializes the page-limit check and the
   completion check across workers, so two workers can never both miss the "last page done" moment.
3. **Unique keys as a safety net.** `crawl_pages (job_id, url_hash)` and `page_links (page_id, url_hash)` are unique.
   A duplicate that slipped through would fail the transaction; that error is retried, and the retry becomes a no-op
   via step 2.
4. **Transactional outbox + inbox (MassTransit EF Core).** The page result, its links, the new child pages and the
   messages for them commit in **one** database transaction; messages are sent to RabbitMQ only after commit. A crash
   can therefore neither lose a child message nor publish one for a page that was never saved. The inbox also drops a
   redelivered message with an already-consumed `MessageId`.

URLs are stored with a SHA-256 hash (`bytea`, 32 bytes) because unique indexes on long text URLs exceed B-tree entry
limits and are slower to compare.

Covered by integration tests: same message delivered twice in sequence, and three times concurrently.

### Retry policy — what is transient

| Failure | Handling |
|---|---|
| Page HTTP errors (network, timeout, 408, 429, 5xx) | Retried inside the HTTP client (2 retries, backoff). If it still fails, the page is stored as `Failed` — the **message succeeds**; a broken page is a result, not a poison message. |
| PostgreSQL transient errors (`NpgsqlException.IsTransient`: connection loss, deadlock, serialization failure, too many connections) and `TimeoutException` | Message retried by MassTransit: **5 times, exponential 0.5 s → 30 s**. Each retry runs in a new transaction. |
| Unique-key violation (duplicate race) | Retried; the retry sees the page is processed and does nothing. |
| Anything else (bug, unknown page, invalid message) | Not retried. |

### DLQ handling

MassTransit moves a message to **`crawl-page_error`** when the consumer throws a non-transient exception or retries are
exhausted. The message keeps its body plus fault headers (exception type, message, stack trace, host). Examples:
a message for a page that does not exist (`UnknownPageException`), a message that cannot be deserialized, a bug that
throws while processing a page, or a database outage longer than the retry window.

**Dead-lettered pages do not leave the job stuck.** MassTransit also publishes a `Fault<CrawlPageRequested>`, which the
worker's **`CrawlPageFaultConsumer`** (queue `crawl-page-fault`) handles under the same job-row lock as the crawl
handler:

1. If the page is still `Queued`, mark it `Failed` with reason `Dead-lettered: <first exception message>`. If it is
   no longer `Queued`, do nothing — a redelivered fault is harmless.
2. If it was the **start page**, the job becomes `Failed` (`Start page could not be processed: Dead-lettered: …`),
   via the same rule as the crawl handler.
3. Otherwise run the same "no page left `Queued` → `Completed`" check as the crawl handler, so the rest of the job
   finishes normally.
4. A fault for an unknown job/page is logged and acknowledged (no exception, so no fault-of-a-fault).

The fault consumer uses the same transient-only retry policy. Messages in `crawl-page_error` can still be inspected in
the RabbitMQ UI. Moving one back to `crawl-page` is a no-op once its page is marked `Failed` (the handler only processes
`Queued` pages); re-crawling it would need the page reset to `Queued` first (see "Next").

Covered by integration tests that run the worker's real MassTransit consumers, retry policy and EF outbox on the
in-memory transport against PostgreSQL: a child page whose processing always throws ends `Failed` while the job ends
`Completed`; a failing start page fails the job; an unknown page is ignored; a redelivered fault changes nothing.
Also verified live by publishing a message with an unknown `pageId` to RabbitMQ.

## SQL model and performance

```
crawl_jobs  (id PK, url, starting_host, max_depth, max_pages, status, page_limit_reached, created_at, started_at,
             completed_at, failure_reason)
crawl_pages (id PK, job_id FK, parent_page_id FK → crawl_pages, url, url_hash, final_url, final_url_hash, depth, status,
             http_status_code, link_count, internal_link_count, domain_link_ratio, error, discovered_at, processed_at)
page_links  (id PK, page_id FK, url, url_hash, is_internal)
+ MassTransit outbox_message, outbox_state, inbox_state
```

- **Edges**: `crawl_pages.parent_page_id` is the tree edge (parent → child, the page through which a URL was first
  discovered). `page_links` stores every outgoing link of every page, including links to already-known pages and
  external sites.
- **Indexes**:
  - `crawl_jobs (created_at DESC)` — history, newest first.
  - `crawl_pages (job_id, url_hash)` UNIQUE — de-duplication and "which of these links are new?" lookup.
  - `crawl_pages (job_id, status)` — progress counts and the "any page still queued?" completion check.
  - `crawl_pages (job_id, final_url_hash)` — "was this URL already crawled as another page's redirect target?"
  - `crawl_pages (parent_page_id)`, `page_links (page_id, url_hash)` UNIQUE — tree and links per page.
- **Derived values stored once**: link counts and the ratio are written when the page is crawled, so the tree endpoint
  never aggregates `page_links`. Links are loaded per page on demand.
- Read endpoints use `AsNoTracking` and projections; the tree is built in memory from one query (≤ 200 rows per job).
- The job-row lock keeps updates within one job serialized while different jobs proceed fully in parallel. The lock is
  taken only **after** the HTTP fetch, so pages of the same job are still downloaded concurrently.

## Observability

- **Structured JSON logs** (one object per line) from API and worker. Every log line written while a worker handles a message carries
  `JobId`, `PageId`, `Url` and `Depth` as scope fields; API logs carry `JobId`. The `JobId` is also the MassTransit `CorrelationId`.
- **Health checks** on API and worker: `/health/live` and `/health/ready` (PostgreSQL + RabbitMQ). Docker Compose uses
  them to start the workers and UI only when the API is ready.
- **Worker health**: the worker's port isn't published to the host (2 replicas). `docker compose ps` shows each worker
  (healthy) via its `/health/ready` probe; from source: http://localhost:5081/health/ready.

## What I implemented first, what I cut, what's next

**First: a thin end-to-end slice with the final data model.** Domain logic and its unit tests (correctness is 30% of
the rubric and the logic is cheap to test), then the database schema with its unique keys, then API → RabbitMQ →
worker → DB, then the three UI screens. The schema and the per-page message shape were designed for idempotency from
the start, because those are expensive to change later. After a real crawl worked in Docker, I spent the remaining
time proving robustness: integration tests for duplicate and concurrent delivery, the DLQ path, and CI.

**Cut (on purpose):**
- **Live updates via SSE/SignalR** — polling every 1.5 s is simple and acceptable per the brief.
- **robots.txt and per-domain politeness/rate limiting** — important for a real crawler, not required here.
- **JavaScript-rendered pages** — only server-side HTML is parsed.
- **Authentication, multi-tenancy, API rate limiting.**

**Next, with more time:**
1. A safety-net sweeper for pages that stay `Queued` too long without any message (e.g. broker data loss of both the
   message and its fault), and an admin action to reset a dead-lettered page to `Queued` and re-publish it.
2. robots.txt, per-host concurrency limits and crawl delay.
3. Server-sent events for progress instead of polling; show a live-growing tree while running.
4. OpenTelemetry traces across API → broker → worker and metrics (pages/s, queue depth, failures).
5. A DLQ replay tool, and alerting on DLQ depth.
6. Partitioned or archived `page_links` for very large crawls; retention policy for old jobs.
7. Scale the read side for jobs much larger than the 200-page limit, where returning the whole tree in one response
   gets slow to send and render. A tree is not paginated directly (a page boundary would split parents from their
   children), so the two read shapes scale differently:
   - **Tree: lazy loading.** `GET /api/jobs/{id}/tree?levels=1` returns the top levels with a `childCount` per node,
     and `GET /api/jobs/{id}/pages/{pageId}/children?page=&pageSize=` loads one node's children on expand, paginated
     per parent (backed by the existing `crawl_pages (parent_page_id)` index).
   - **Flat list: pagination + filters.** `GET /api/jobs/{id}/pages?status=&depth=&page=&pageSize=` for views such as
     "all failed pages" (backed by the existing `crawl_pages (job_id, status)` index).
8. SSRF protection: block private, loopback and link-local IPs at connect time (`SocketsHttpHandler.ConnectCallback`),
   so neither a job URL nor a redirect can reach internal addresses (see "Known limitations").

## Known limitations and assumptions

- The HTTP fetch runs inside the consumer's database transaction (MassTransit consumer outbox), so each in-flight
  message holds a database connection while its page is fetched (about 45 s at most per page including redirects and
  body). With 8 concurrent messages per worker this is fine; at larger
  scale the fetch should move before the transaction.
- Cancel is cooperative: pages already being fetched finish, but no new pages are crawled and remaining ones are
  marked `Skipped` when their messages arrive.
- `www.` is treated as the same site; other subdomains are external. URLs differing only by trailing slash or query
  parameter order are treated as different pages.
- The page tree shows the first path through which each page was discovered; other links to the same page appear in
  that page's outgoing link list.
- Credentials in `docker-compose.yml` are local-development defaults and can be overridden with environment variables.
- No SSRF protection: a job URL (or a redirect) can point at internal addresses such as localhost, docker service names
  or 169.254.169.254. Next step: block private, loopback and link-local IPs at connect time
  (`SocketsHttpHandler.ConnectCallback`).
