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
        <span className="brand">Web Crawler</span>
        <nav>
          <NavLink to="/" end>
            Start Crawl
          </NavLink>
          <NavLink to="/history">History</NavLink>
        </nav>
      </header>
      <main className="app-main">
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
