import type { Job } from '../api/jobs.ts'

export const formatDate = (value: string | null) => (value ? new Date(value).toLocaleString() : '—')

export const formatRatio = (ratio: number) => `${(ratio * 100).toFixed(1)}%`

/** 24-hour local time, e.g. 14:05:09. */
export const formatTime = (value: string) =>
  new Date(value).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false })

/** 3s, 2m 05s, 1h 04m. */
export function formatDuration(ms: number): string {
  const seconds = Math.max(0, Math.round(ms / 1000))
  if (seconds < 60) return `${seconds}s`
  const minutes = Math.floor(seconds / 60)
  if (minutes < 60) return `${minutes}m ${String(seconds % 60).padStart(2, '0')}s`
  return `${Math.floor(minutes / 60)}h ${String(minutes % 60).padStart(2, '0')}m`
}

type JobTimes = Pick<Job, 'status' | 'createdAt' | 'startedAt' | 'completedAt'>

/** "Created 14:05:09 · started +1s · took 12s" (or "running 4s" / "waiting to start" / "not started"). */
export function describeTimeline(job: JobTimes, now: number = Date.now()): string {
  const created = Date.parse(job.createdAt)
  const parts = [`Created ${formatTime(job.createdAt)}`]
  if (!job.startedAt) {
    // A job canceled or failed before any page was processed finishes without ever starting.
    parts.push(job.completedAt ? 'not started' : 'waiting to start')
    return parts.join(' · ')
  }

  const started = Date.parse(job.startedAt)
  parts.push(`started +${formatDuration(started - created)}`)
  parts.push(
    job.completedAt
      ? `took ${formatDuration(Date.parse(job.completedAt) - started)}`
      : `running ${formatDuration(now - started)}`,
  )
  return parts.join(' · ')
}

/** Full local date/time of each timestamp, for the timeline tooltip. */
export const describeTimelineDetails = (job: JobTimes) =>
  [
    `Created: ${formatDate(job.createdAt)}`,
    `Started: ${formatDate(job.startedAt)}`,
    `Finished: ${formatDate(job.completedAt)}`,
  ].join('\n')
