import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, expect, test, vi } from 'vitest'
import type { Job, PageNode } from '../api/jobs.ts'
import { PageTree } from './PageTree.tsx'

afterEach(() => vi.restoreAllMocks())

const node = (url: string, depth: number, children: PageNode[] = [], overrides: Partial<PageNode> = {}): PageNode => ({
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

const tree = node('https://example.com/', 0, [
  node('https://example.com/a', 1, [node('https://example.com/a/b', 2, [node('https://example.com/a/b/c', 3)])], {
    domainLinkRatio: 0.25,
  }),
  node('https://example.com/c.pdf', 1, [], { status: 'Skipped', error: 'Not HTML (application/pdf)' }),
  node('https://example.com/moved', 1, [], { finalUrl: 'https://example.com/moved/' }),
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
  pages: { total: 5, queued: 0, crawled: 4, skipped: 1, failed: 0 },
  ...overrides,
})

function renderTree(jobOverrides: Partial<Job> = {}) {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <PageTree job={job(jobOverrides)} root={tree} />
    </QueryClientProvider>,
  )
}

const row = (path: string) => screen.getByText(path).closest('[role="treeitem"]') as HTMLElement

test('shows aligned columns with paths, ratio, links and child count', () => {
  renderTree()

  const a = row('/a')
  expect(within(a).getByText('/a')).toHaveAttribute('title', 'https://example.com/a')
  expect(within(a).getByText('25.0%')).toBeInTheDocument()
  expect(within(a).getByRole('button', { name: '4 (3 internal)' })).toBeInTheDocument()
  expect(within(a).getByText('1 child')).toHaveAttribute('title', 'New pages first discovered from this page')
  expect(within(row('/')).getByText('3 children')).toHaveAttribute('title', 'New pages first discovered from this page')
  expect(screen.queryByText('Children')).not.toBeInTheDocument()
  expect(within(a).getByText('25.0%')).toHaveStyle({ '--ratio': '25.0%' })
  expect(within(row('/')).getByText('(start page)')).toBeInTheDocument()
  expect(within(a).getByText('Crawled')).toHaveAttribute('title', 'HTTP 200')

  expect(within(row('/moved')).getByLabelText('Redirected to https://example.com/moved/')).toBeInTheDocument()

  const pdf = row('/c.pdf')
  expect(within(pdf).getByText('Skipped')).toHaveAttribute('title', 'Not HTML (application/pdf)')

  // Root and depth 1 start expanded; depth 2 starts collapsed.
  expect(screen.getByText('/a/b')).toBeInTheDocument()
  expect(screen.queryByText('/a/b/c')).not.toBeInTheDocument()
})

test('filters pages by path and keeps their ancestors', () => {
  renderTree()

  fireEvent.change(screen.getByLabelText('Filter pages by path'), { target: { value: 'B/C' } })

  expect(screen.getByText('/a/b/c')).toBeInTheDocument() // match, even though it was collapsed
  expect(screen.getByText('/a/b')).toBeInTheDocument() // ancestor
  expect(screen.queryByText('/c.pdf')).not.toBeInTheDocument()

  fireEvent.change(screen.getByLabelText('Filter pages by path'), { target: { value: 'nothing' } })
  expect(screen.getByText(/No pages match/)).toBeInTheDocument()
})

test('clicking anywhere on an expandable row toggles it, but not its link', () => {
  renderTree()
  expect(screen.queryByText('/a/b/c')).not.toBeInTheDocument()

  fireEvent.click(within(row('/a/b')).getByText('1 child'))
  expect(screen.getByText('/a/b/c')).toBeInTheDocument()

  fireEvent.click(screen.getByText('/a/b'))
  expect(screen.getByText('/a/b/c')).toBeInTheDocument()

  fireEvent.click(row('/a/b').querySelector('.num')!) // the DLR cell collapses it again
  expect(screen.queryByText('/a/b/c')).not.toBeInTheDocument()
})

test('marks crawled pages at max depth whose internal links were not followed', () => {
  renderTree() // job max depth 3; /a/b/c is at depth 3 with 3 internal links
  fireEvent.click(screen.getByRole('button', { name: 'Expand all' }))

  expect(within(row('/a/b/c')).getByText('max depth')).toHaveAttribute('title', 'Links not followed: max depth reached')
  expect(within(row('/a/b')).queryByText('max depth')).not.toBeInTheDocument()
})

test('no max depth label when the page has no internal links or was not crawled', () => {
  const leaf = (overrides: Partial<PageNode>) => node('https://example.com/leaf', 1, [], overrides)
  const render1 = (child: PageNode) =>
    render(
      <QueryClientProvider client={new QueryClient()}>
        <PageTree job={job({ maxDepth: 1 })} root={node('https://example.com/', 0, [child])} />
      </QueryClientProvider>,
    )

  render1(leaf({ internalLinkCount: 0 }))
  expect(screen.queryByText('max depth')).not.toBeInTheDocument()
  cleanup()

  render1(leaf({ status: 'Failed', internalLinkCount: 0, linkCount: 0 }))
  expect(screen.queryByText('max depth')).not.toBeInTheDocument()
  cleanup()

  render1(leaf({}))
  expect(screen.getByText('max depth')).toBeInTheDocument()
})

test('expand all and collapse all', () => {
  renderTree()
  fireEvent.click(screen.getByRole('button', { name: 'Expand all' }))
  expect(screen.getByText('/a/b/c')).toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'Collapse all' }))
  expect(screen.queryByText('/a')).not.toBeInTheDocument()
})

test('opens a links panel with internal/external filter', async () => {
  vi.spyOn(globalThis, 'fetch').mockResolvedValue(
    new Response(
      JSON.stringify([
        { url: 'https://example.com/x', isInternal: true },
        { url: 'https://other.com/y', isInternal: false },
      ]),
      { status: 200 },
    ),
  )
  renderTree()

  fireEvent.click(within(row('/a')).getByRole('button', { name: '4 (3 internal)' }))
  const panel = await screen.findByRole('dialog', { name: 'Outgoing links' })

  expect(await within(panel).findByText('/x')).toHaveAttribute('href', 'https://example.com/x')
  expect(within(panel).getByText('https://other.com/y')).toBeInTheDocument()

  fireEvent.click(within(panel).getByRole('button', { name: 'External (1)' }))
  expect(within(panel).queryByText('/x')).not.toBeInTheDocument()
  expect(within(panel).getByText('https://other.com/y')).toBeInTheDocument()

  fireEvent.keyDown(document, { key: 'Escape' })
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})
