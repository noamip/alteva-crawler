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

test('renders the tree with ratios and expands children on demand', () => {
  const root = node('https://example.com/', 0, [
    node('https://example.com/a', 1, [node('https://example.com/a/b', 2)]),
    node('https://example.com/c.pdf', 1, [], { status: 'Skipped', error: 'Not HTML (application/pdf)' }),
  ])

  render(
    <QueryClientProvider client={new QueryClient()}>
      <PageTree jobId="job" root={root} />
    </QueryClientProvider>,
  )

  expect(screen.getAllByText('DLR 75.0%')).toHaveLength(2)
  expect(screen.getByText('Not HTML (application/pdf)')).toBeInTheDocument()
  expect(screen.queryByText('https://example.com/a/b')).not.toBeInTheDocument()

  fireEvent.click(screen.getAllByRole('button', { name: 'Expand' })[0])
  expect(screen.getByText('https://example.com/a/b')).toBeInTheDocument()
})
