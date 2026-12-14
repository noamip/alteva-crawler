import type { JobStatus, PageStatus } from '../api/jobs.ts'

export function StatusBadge({ status, title }: { status: JobStatus | PageStatus; title?: string }) {
  return (
    <span className={`badge badge-${status.toLowerCase()}`} title={title}>
      {status}
    </span>
  )
}
