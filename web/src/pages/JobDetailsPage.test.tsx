import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, expect, test, vi } from 'vitest'
import { JobDetailsPage } from './JobDetailsPage.tsx'

afterEach(() => vi.restoreAllMocks())

const POLL_MS = 1500

const runningJob = {
  jobId: 'abc12345-0000-0000-0000-000000000000',
  url: 'https://example.com/',
  status: 'Running',
  maxDepth: 2,
  maxPages: 200,
  createdAt: '2026-01-01T10:00:00Z',
  startedAt: '2026-01-01T10:00:01Z',
  completedAt: null,
  failureReason: null,
  pageLimitReached: false,
  pages: { total: 3, queued: 2, crawled: 1, skipped: 0, failed: 0 },
}

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status })

function renderPage() {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={[`/jobs/${runningJob.jobId}`]}>
        <Routes>
          <Route path="/jobs/:jobId" element={<JobDetailsPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms))

test('an unknown job shows the error view and stops polling', async () => {
  const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation(async () => json({ title: 'Not Found' }, 404))
  renderPage()

  expect(await screen.findByText('Job not found.')).toBeInTheDocument()
  const calls = fetchSpy.mock.calls.length
  await wait(POLL_MS + 300)
  expect(fetchSpy.mock.calls.length).toBe(calls)
})

test('a failed refresh keeps the job visible with a retry note', async () => {
  let call = 0
  vi.spyOn(globalThis, 'fetch').mockImplementation(async () =>
    call++ === 0 ? json(runningJob) : json({ title: 'Server error' }, 500),
  )
  renderPage()

  expect(await screen.findByText('Running')).toBeInTheDocument()
  expect(await screen.findByText('Refresh failed, retrying…', {}, { timeout: POLL_MS + 1500 })).toBeInTheDocument()
  expect(screen.getByText(runningJob.jobId)).toBeInTheDocument()
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
})
