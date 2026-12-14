import { useQuery } from '@tanstack/react-query'
import { Link, Route, Routes } from 'react-router'
import { z } from 'zod'
import { apiFetch } from './api/client.ts'

const healthSchema = z.object({ status: z.string() })

function Home() {
  const health = useQuery({
    queryKey: ['health'],
    queryFn: () => apiFetch('/health', healthSchema),
  })

  return (
    <section>
      <h1>App</h1>
      <p>
        API status:{' '}
        {health.isPending ? 'checking…' : health.isError ? 'unreachable' : health.data.status}
      </p>
    </section>
  )
}

function NotFound() {
  return (
    <section>
      <h1>Page not found</h1>
      <Link to="/">Back home</Link>
    </section>
  )
}

export default function App() {
  return (
    <>
      <header className="app-header">
        <nav>
          <Link to="/">Home</Link>
        </nav>
      </header>
      <main className="app-main">
        <Routes>
          <Route path="/" element={<Home />} />
          <Route path="*" element={<NotFound />} />
        </Routes>
      </main>
    </>
  )
}
