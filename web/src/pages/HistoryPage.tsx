import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { jobsApi } from '../api/jobs.ts'
import { formatDate } from '../components/format.ts'
import { ErrorMessage, Loading } from '../components/QueryState.tsx'
import { StatusBadge } from '../components/StatusBadge.tsx'

const PAGE_SIZE = 20

export const HistoryPage = () => {
  const navigate = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const page = Math.max(1, Number(searchParams.get('page')) || 1)

  const history = useQuery({
    queryKey: ['jobs', 'history', page],
    queryFn: () => jobsApi.history(page, PAGE_SIZE),
    placeholderData: keepPreviousData,
    refetchInterval: 5000,
  })

  if (history.isPending) return <Loading label="Loading history…" />
  if (history.isError) return <ErrorMessage error={history.error} />

  const { items, totalCount } = history.data
  const pageCount = Math.max(1, Math.ceil(totalCount / PAGE_SIZE))

  return (
    <section className="card">
      <h1>History</h1>
      {items.length === 0 ? (
        <p className="muted">
          No crawl jobs yet. <Link to="/">Start one</Link>.
        </p>
      ) : (
        <>
          <table className="table">
            <thead>
              <tr>
                <th>URL</th>
                <th>Status</th>
                <th>Pages</th>
                <th>Created</th>
                <th>Completed</th>
              </tr>
            </thead>
            <tbody>
              {items.map((job) => (
                <tr key={job.jobId} className="clickable" onClick={() => navigate(`/jobs/${job.jobId}`)}>
                  <td className="url-cell">
                    <Link to={`/jobs/${job.jobId}`} onClick={(e) => e.stopPropagation()}>
                      {job.url}
                    </Link>
                  </td>
                  <td>
                    <StatusBadge status={job.status} />
                  </td>
                  <td>{job.pageCount}</td>
                  <td>{formatDate(job.createdAt)}</td>
                  <td>{formatDate(job.completedAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <nav className="pagination" aria-label="History pages">
            <button type="button" disabled={page <= 1} onClick={() => setSearchParams({ page: String(page - 1) })}>
              Previous
            </button>
            <span className="muted">
              Page {page} of {pageCount} · {totalCount} jobs
            </span>
            <button
              type="button"
              disabled={page >= pageCount}
              onClick={() => setSearchParams({ page: String(page + 1) })}
            >
              Next
            </button>
          </nav>
        </>
      )}
    </section>
  )
}
