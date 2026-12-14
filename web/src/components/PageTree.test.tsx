import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen } from '@testing-library/react'
import { expect, test } from 'vitest'
import type { PageNode } from '../api/jobs.ts'
import { PageTree } from './PageTree.tsx'

const node = (url: string, depth: number, children: PageNode[] = [], overrides: Partial<PageNode> = {}): PageNode => ({
  pageId: url,
  url,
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
  node('https://example.com/a', 1, [node('https://example.com/a/b', 2, [node('https://example.com/a/b/c', 3)])]),
  node('https://example.com/c.pdf', 1, [], { status: 'Skipped', error: 'Not HTML (application/pdf)' }),
])

function renderTree() {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <PageTree jobId="job" root={tree} />
    </QueryClientProvider>,
  )
}

test('shows the first two levels expanded, with paths, depth and ratios', () => {
  renderTree()

  expect(screen.getByText('/a')).toHaveAttribute('href', 'https://example.com/a')
  expect(screen.getByText('/a/b')).toBeInTheDocument()
  expect(screen.queryByText('/a/b/c')).not.toBeInTheDocument()
  expect(screen.getByText('1 child')).toBeInTheDocument()
  expect(screen.getByText('d2')).toBeInTheDocument()
  expect(screen.getAllByText('DLR 75.0%')).toHaveLength(3)
  expect(screen.getByText('Not HTML (application/pdf)')).toBeInTheDocument()
  expect(screen.getByText(/5 pages · 4 levels/)).toBeInTheDocument()
})

test('expands and collapses single nodes and the whole tree', () => {
  renderTree()

  fireEvent.click(screen.getByRole('button', { name: 'Expand https://example.com/a/b' }))
  expect(screen.getByText('/a/b/c')).toBeInTheDocument()

  fireEvent.click(screen.getByRole('button', { name: 'Collapse all' }))
  expect(screen.queryByText('/a')).not.toBeInTheDocument()

  fireEvent.click(screen.getByRole('button', { name: 'Expand all' }))
  expect(screen.getByText('/a/b/c')).toBeInTheDocument()
})
