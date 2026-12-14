import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, expect, test, vi } from 'vitest'
import { StartCrawlPage } from './StartCrawlPage.tsx'

afterEach(() => vi.restoreAllMocks())

function renderPage() {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter>
        <Routes>
          <Route path="/" element={<StartCrawlPage />} />
          <Route path="/jobs/:jobId" element={<p>Job page</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const submit = () => fireEvent.click(screen.getByRole('button', { name: 'Start Crawl' }))

test('validates the URL and depth before calling the API', () => {
  const fetchSpy = vi.spyOn(globalThis, 'fetch')
  renderPage()

  submit()
  expect(screen.getByText('URL is required.')).toBeInTheDocument()

  fireEvent.change(screen.getByLabelText(/Website URL/), { target: { value: 'mailto:a@b.c' } })
  fireEvent.change(screen.getByLabelText(/Max depth/), { target: { value: '9' } })
  submit()
  expect(screen.getByText(/Enter a web address/)).toBeInTheDocument()
  expect(screen.getByText(/Max depth must be a whole number/)).toBeInTheDocument()
  expect(fetchSpy).not.toHaveBeenCalled()
})

test('creates the job and navigates to its details page', async () => {
  const fetchSpy = vi
    .spyOn(globalThis, 'fetch')
    .mockResolvedValue(new Response(JSON.stringify({ jobId: 'abc' }), { status: 202 }))
  renderPage()

  fireEvent.change(screen.getByLabelText(/Website URL/), { target: { value: 'https://example.com' } })
  submit()

  expect(await screen.findByText('Job page')).toBeInTheDocument()
  expect(JSON.parse(fetchSpy.mock.calls[0][1]!.body as string)).toEqual({ url: 'https://example.com/' })
})

test('adds https:// when the scheme is left out', async () => {
  const fetchSpy = vi
    .spyOn(globalThis, 'fetch')
    .mockResolvedValue(new Response(JSON.stringify({ jobId: 'abc' }), { status: 202 }))
  renderPage()

  fireEvent.change(screen.getByLabelText(/Website URL/), { target: { value: '  books.toscrape.com/catalogue ' } })
  submit()

  expect(await screen.findByText('Job page')).toBeInTheDocument()
  expect(JSON.parse(fetchSpy.mock.calls[0][1]!.body as string)).toEqual({ url: 'https://books.toscrape.com/catalogue' })
})

test('shows field errors returned by the API', async () => {
  vi.spyOn(globalThis, 'fetch').mockResolvedValue(
    new Response(JSON.stringify({ title: 'Validation failed', errors: { url: ['Server says no.'] } }), { status: 400 }),
  )
  renderPage()

  fireEvent.change(screen.getByLabelText(/Website URL/), { target: { value: 'https://example.com' } })
  submit()

  expect(await screen.findByText('Server says no.')).toBeInTheDocument()
})
