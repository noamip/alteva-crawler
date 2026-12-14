import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from 'react-router'
import { ApiError } from '../api/client.ts'
import { isTerminal, jobsApi, type Job } from '../api/jobs.ts'
import { CopyButton } from '../components/CopyButton.tsx'
import { CrawlSummary } from '../components/CrawlSummary.tsx'
import { describeTimeline, describeTimelineDetails } from '../components/format.ts'
import { PageTree } from '../components/PageTree.tsx'
import { ErrorMessage, Loading } from '../components/QueryState.tsx'
import { StatusBadge } from '../components/StatusBadge.tsx'

const POLL_INTERVAL_MS = 1500

export const JobDetailsPage = () => {
  const { jobId = '' } = useParams()

  return (
    <>
      <nav className="breadcrumb" aria-label="Breadcrumb">
        <Link to="/history">History</Link>
        <span aria-hidden="true">›</span>
        <span aria-current="page">Job {jobId.slice(0, 8)}</span>
      </nav>
      <JobDetails jobId={jobId} />
    </>
  )
}

const JobDetails = ({ jobId }: { jobId: string }) => {
  const queryClient = useQueryClient()

  const job = useQuery({
    queryKey: ['jobs', jobId],
    queryFn: () => jobsApi.get(jobId),
    refetchInterval: ({ state }) => {
      // Never loaded (e.g. unknown job id): stop instead of polling an error forever.
      if (!state.data) return state.status === 'error' ? false : POLL_INTERVAL_MS
      return isTerminal(state.data.status) ? false : POLL_INTERVAL_MS
    },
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
  if (!job.data) {
    // Full error view only when there is nothing to show; a failed refresh keeps the last known job (see below).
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
        <p className="timeline muted small" title={describeTimelineDetails(data)}>
          {describeTimeline(data)}
        </p>
        {job.isError && (
          <p className="refresh-note small" role="status">
            Refresh failed, retrying…
          </p>
        )}

        {data.failureReason && (
          <div className="error" role="alert">
            <strong>Failed:</strong> <span>{data.failureReason}</span>
          </div>
        )}

        <dl className="details">
          <dt>Job ID</dt>
          <dd className="job-id">
            <span className="mono">{data.jobId}</span>
            <CopyButton text={data.jobId} label="Copy job ID" />
          </dd>
          <dt>URL</dt>
          <dd>
            <a href={data.url} target="_blank" rel="noreferrer">
              {data.url}
            </a>
          </dd>
          <dt>Max depth</dt>
          <dd>{data.maxDepth}</dd>
        </dl>

        {finished ? (
          <CrawlSummary job={data} root={tree.data} />
        ) : (
          <>
            <Progress job={data} />
            <button type="button" onClick={() => cancel.mutate()} disabled={cancel.isPending}>
              {cancel.isPending ? 'Canceling…' : 'Cancel job'}
            </button>
          </>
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
      <progress value={processed} max={Math.max(total, 1)} aria-label="Crawl progress" />
      <p className="muted small">
        {processed} of {total} discovered pages processed ({percent}%) · {crawled} crawled · {skipped} skipped ·{' '}
        {failed} failed · limit {job.maxPages} pages
      </p>
    </div>
  )
}
