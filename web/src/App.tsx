import { Link, NavLink, Route, Routes } from 'react-router'
import { HistoryPage } from './pages/HistoryPage.tsx'
import { JobDetailsPage } from './pages/JobDetailsPage.tsx'
import { StartCrawlPage } from './pages/StartCrawlPage.tsx'

const NotFound = () => {
  return (
    <section className="card">
      <h1>Page not found</h1>
      <Link to="/">Start a crawl</Link>
    </section>
  )
}

const App = () => {
  return (
    <>
      <header className="app-header">
        <div className="container header-inner">
          <Link to="/" className="brand">
            <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="2">
              <circle cx="12" cy="12" r="9" />
              <path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18" />
            </svg>
            Web Crawler
          </Link>
          <nav>
            <NavLink to="/" end>
              Start Crawl
            </NavLink>
            <NavLink to="/history">History</NavLink>
          </nav>
        </div>
      </header>
      <main className="container app-main">
        <Routes>
          <Route path="/" element={<StartCrawlPage />} />
          <Route path="/jobs/:jobId" element={<JobDetailsPage />} />
          <Route path="/history" element={<HistoryPage />} />
          <Route path="*" element={<NotFound />} />
        </Routes>
      </main>
    </>
  )
}

export default App
