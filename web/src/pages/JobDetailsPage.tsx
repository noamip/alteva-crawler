import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from 'react-router'
import { ApiError } from '../api/client.ts'
import { isTerminal, jobsApi, type Job } from '../api/jobs.ts'
import { formatDate } from '../components/format.ts'
import { PageTree } from '../components/PageTree.tsx'
import { ErrorMessage, Loading } from '../components/QueryState.tsx'
import { StatusBadge } from '../components/StatusBadge.tsx'

const POLL_INTERVAL_MS = 1500

export const JobDetailsPage = () => {
  const { jobId = '' } = useParams()
  const queryClient = useQueryClient()

  const job = useQuery({
    queryKey: ['jobs', jobId],
    queryFn: () => jobsApi.get(jobId),
    refetchInterval: (query) => (query.state.data && isTerminal(query.state.data.status) ? false : POLL_INTERVAL_MS),
  })

  const finished = job.data ? isTerminal(job.data.status) : false
  const tree = useQuery({
    queryKey: ['jobs', jobId, 'tree'],
    queryFn: () => jobsApi.tree(jobId),
    enabled: finished,
  })

  const cancel = useMutation({
    mutationFn: () => jobsApi.cancel(jobId),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['jobs', jobId] }),
  })

  if (job.isPending) return <Loading label="Loading job…" />
  if (job.isError) {
    const notFound = job.error instanceof ApiError && job.error.status === 404
    return (
      <ErrorMessage
        error={notFound ? new Error('Job not found.') : job.error}
        action={<Link to="/history">Back to history</Link>}
      />
    )
  }

  const data = job.data
  return (
    <>
      <section className="card">
        <div className="card-header">
          <h1>Job details</h1>
          <StatusBadge status={data.status} />
        </div>
        <dl className="details">
          <dt>Job ID</dt>
          <dd className="mono">{data.jobId}</dd>
          <dt>URL</dt>
          <dd>
            <a href={data.url} target="_blank" rel="noreferrer">
              {data.url}
            </a>
          </dd>
          <dt>Max depth</dt>
          <dd>{data.maxDepth}</dd>
          <dt>Created</dt>
          <dd>{formatDate(data.createdAt)}</dd>
          <dt>Started</dt>
          <dd>{formatDate(data.startedAt)}</dd>
          <dt>Completed</dt>
          <dd>{formatDate(data.completedAt)}</dd>
          {data.failureReason && (
            <>
              <dt>Failure reason</dt>
              <dd className="error-text">{data.failureReason}</dd>
            </>
          )}
        </dl>

        <Progress job={data} />

        {!finished && (
          <button type="button" onClick={() => cancel.mutate()} disabled={cancel.isPending}>
            {cancel.isPending ? 'Canceling…' : 'Cancel job'}
          </button>
        )}
        {cancel.isError && <ErrorMessage error={cancel.error} />}
      </section>

      {finished && (
        <section className="card">
          <h2>Discovered pages</h2>
          {tree.isPending && <Loading label="Loading page tree…" />}
          {tree.isError && <ErrorMessage error={tree.error} />}
          {tree.data && <PageTree job={data} root={tree.data} />}
        </section>
      )}
    </>
  )
}

const Progress = ({ job }: { job: Job }) => {
  const { total, queued, crawled, skipped, failed } = job.pages
  const processed = total - queued
  const percent = total === 0 ? 0 : Math.round((processed / total) * 100)

  return (
    <div className="progress-block">
      <progress
        value={processed}
        max={Math.max(total, 1)}
        aria-label="Crawl progress"
      />
      <p className="muted small">
        {processed} of {total} discovered pages processed ({percent}%) · {crawled} crawled · {skipped} skipped ·{' '}
        {failed} failed · limit {job.maxPages} pages
      </p>
    </div>
  )
}
