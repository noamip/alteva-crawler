import { render, screen } from '@testing-library/react'
import { expect, test } from 'vitest'
import type { Job, PageNode } from '../api/jobs.ts'
import { CrawlSummary } from './CrawlSummary.tsx'

const page = (url: string, depth: number, children: PageNode[] = [], overrides: Partial<PageNode> = {}): PageNode => ({
  pageId: url,
  url,
  finalUrl: null,
  depth,
  status: 'Crawled',
  httpStatusCode: 200,
  linkCount: 4,
  internalLinkCount: 3,
  domainLinkRatio: 0.75,
  error: null,
  children,
  ...overrides,
})

const root = page('https://example.com/', 0, [
  page('https://example.com/a', 1, [page('https://example.com/a/b', 2)], { domainLinkRatio: 0.25 }),
  page('https://example.com/c.pdf', 1, [], { status: 'Skipped' }),
])

const job = (overrides: Partial<Job> = {}): Job => ({
  jobId: 'job',
  url: 'https://example.com/',
  status: 'Completed',
  maxDepth: 3,
  maxPages: 200,
  createdAt: '2026-01-01T00:00:00Z',
  startedAt: null,
  completedAt: null,
  failureReason: null,
  pageLimitReached: false,
  pages: { total: 4, queued: 0, crawled: 3, skipped: 1, failed: 0 },
  ...overrides,
})

const card = (label: string) => screen.getByText(label).nextSibling

test('shows counts from the job and depth / average DLR from the tree', () => {
  render(<CrawlSummary job={job()} root={root} />)

  expect(card('Pages crawled')).toHaveTextContent('3')
  expect(card('Failed / skipped')).toHaveTextContent('0 / 1')
  expect(card('Max depth reached')).toHaveTextContent('2 of 3')
  expect(card('Average DLR')).toHaveTextContent('58.3%') // (75 + 25 + 75) / 3 crawled pages
  expect(screen.queryByText(/Stopped at max pages limit/)).not.toBeInTheDocument()
})

test('shows placeholders while the tree is loading', () => {
  render(<CrawlSummary job={job()} root={undefined} />)
  expect(card('Max depth reached')).toHaveTextContent('…')
  expect(card('Average DLR')).toHaveTextContent('…')
})

test('warns when the page limit was hit', () => {
  render(<CrawlSummary job={job({ pageLimitReached: true })} root={root} />)
  expect(screen.getByText(/Stopped at max pages limit \(200\)/)).toBeInTheDocument()
})
