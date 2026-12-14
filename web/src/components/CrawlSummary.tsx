import { useMemo } from 'react'
import type { Job, PageNode } from '../api/jobs.ts'
import { formatRatio } from './format.ts'
import { summarize } from './tree.ts'

/** Result cards for a finished job. Depth and average DLR need the page tree; counts come from the job. */
export const CrawlSummary = ({ job, root }: { job: Job; root: PageNode | undefined }) => {
  const summary = useMemo(() => (root ? summarize(root) : null), [root])
  const pending = '…'

  return (
    <>
      {job.pageLimitReached && (
        <p className="warning" role="status">
          Stopped at max pages limit ({job.maxPages}). Some internal links were not crawled.
        </p>
      )}
      <dl className="summary-bar">
        <div>
          <dt>Pages crawled</dt>
          <dd>{job.pages.crawled}</dd>
        </div>
        <div>
          <dt>Failed / skipped</dt>
          <dd>
            {job.pages.failed} / {job.pages.skipped}
          </dd>
        </div>
        <div>
          <dt>Max depth reached</dt>
          <dd>{summary ? `${summary.maxDepthReached} of ${job.maxDepth}` : pending}</dd>
        </div>
        <div>
          <dt>Average DLR</dt>
          <dd>{!summary ? pending : summary.averageRatio === null ? '—' : formatRatio(summary.averageRatio)}</dd>
        </div>
      </dl>
    </>
  )
}
