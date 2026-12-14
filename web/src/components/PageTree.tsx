import { useMemo, useState, type MouseEvent } from 'react'
import type { Job, PageNode } from '../api/jobs.ts'
import { formatRatio } from './format.ts'
import { LinksDrawer } from './LinksDrawer.tsx'
import { StatusBadge } from './StatusBadge.tsx'
import { displayUrl, matchingWithAncestors, summarize, walk } from './tree.ts'

/** Levels shown expanded when the tree first renders: the root and its children. */
const DEFAULT_EXPANDED_DEPTH = 1
const INDENT_PX = 20

function expandableIds(root: PageNode, maxDepth = Infinity) {
  const ids: string[] = []
  walk(root, (node) => {
    if (node.children.length > 0 && node.depth <= maxDepth) ids.push(node.pageId)
  })
  return ids
}

export const PageTree = ({ job, root }: { job: Job; root: PageNode }) => {
  const origin = useMemo(() => new URL(root.url).origin, [root])
  const summary = useMemo(() => summarize(root), [root])
  const [expanded, setExpanded] = useState(() => new Set(expandableIds(root, DEFAULT_EXPANDED_DEPTH)))
  const [query, setQuery] = useState('')
  const [linksFor, setLinksFor] = useState<PageNode | null>(null)

  const filtering = query.trim().length > 0
  const matches = useMemo(
    () => (filtering ? matchingWithAncestors(root, query, origin) : null),
    [filtering, root, query, origin],
  )

  // Rows in display order: while filtering, show every match with its ancestors; otherwise follow expansion state.
  const rows: PageNode[] = []
  const addRows = (node: PageNode) => {
    if (matches && !matches.has(node.pageId)) return
    rows.push(node)
    if (matches || expanded.has(node.pageId)) node.children.forEach(addRows)
  }
  addRows(root)

  const toggle = (pageId: string) =>
    setExpanded((current) => {
      const next = new Set(current)
      if (!next.delete(pageId)) next.add(pageId)
      return next
    })

  return (
    <>
      <TreeSummaryBar job={job} summary={summary} />

      <div className="tree-toolbar">
        <input
          type="search"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Filter pages by path…"
          aria-label="Filter pages by path"
        />
        <button type="button" onClick={() => setExpanded(new Set(expandableIds(root)))} disabled={filtering}>
          Expand all
        </button>
        <button type="button" onClick={() => setExpanded(new Set())} disabled={filtering}>
          Collapse all
        </button>
      </div>

      <div className="tree-scroll">
        <div className="tree-grid" role="tree" aria-label="Discovered pages">
          <div className="tree-row tree-head" aria-hidden="true">
            <span>Page (paths relative to {origin})</span>
            <span>Status</span>
            <span className="num">DLR</span>
            <span>Links</span>
            <span>Children</span>
          </div>
          {rows.map((node) => (
            <TreeRow
              key={node.pageId}
              node={node}
              origin={origin}
              expanded={matches !== null || expanded.has(node.pageId)}
              canToggle={!filtering}
              onToggle={() => toggle(node.pageId)}
              onShowLinks={() => setLinksFor(node)}
            />
          ))}
          {rows.length === 0 && <p className="muted small tree-empty">No pages match “{query.trim()}”.</p>}
        </div>
      </div>

      {linksFor && <LinksDrawer jobId={job.jobId} page={linksFor} origin={origin} onClose={() => setLinksFor(null)} />}
    </>
  )
}

interface TreeRowProps {
  node: PageNode
  origin: string
  expanded: boolean
  canToggle: boolean
  onToggle: () => void
  onShowLinks: () => void
}

const TreeRow = ({ node, origin, expanded, canToggle, onToggle, onShowLinks }: TreeRowProps) => {
  const childCount = node.children.length
  const crawled = node.status === 'Crawled'
  const toggleable = childCount > 0 && canToggle

  // The whole row toggles; links and buttons inside it keep their own action, and selecting text does not toggle.
  const onRowClick = (event: MouseEvent<HTMLDivElement>) => {
    if ((event.target as HTMLElement).closest('a, button') || window.getSelection()?.toString()) return
    onToggle()
  }

  return (
    <div
      className={toggleable ? 'tree-row toggleable' : 'tree-row'}
      onClick={toggleable ? onRowClick : undefined}
      role="treeitem"
      aria-level={node.depth + 1}
      aria-expanded={childCount > 0 ? expanded : undefined}
    >
      <span className="cell-page" style={{ paddingLeft: node.depth * INDENT_PX }}>
        <button
          type="button"
          className="tree-toggle"
          onClick={onToggle}
          disabled={childCount === 0 || !canToggle}
          aria-label={childCount > 0 ? `${expanded ? 'Collapse' : 'Expand'} ${node.url}` : undefined}
        >
          {childCount > 0 ? (expanded ? '▾' : '▸') : ''}
        </button>
        <a href={node.url} target="_blank" rel="noreferrer" className="ellipsis" title={node.url}>
          {displayUrl(node.url, origin)}
        </a>
        {node.finalUrl && (
          <span className="redirect" title={`Redirected to ${node.finalUrl}`} aria-label={`Redirected to ${node.finalUrl}`}>
            ↪
          </span>
        )}
      </span>
      <span>
        {crawled ? (
          <span className="status-ok" title={node.httpStatusCode ? `HTTP ${node.httpStatusCode}` : undefined}>
            Crawled
          </span>
        ) : (
          <StatusBadge status={node.status} title={node.error ?? undefined} />
        )}
      </span>
      <span className="num">{crawled ? formatRatio(node.domainLinkRatio) : '—'}</span>
      <span>
        {crawled ? (
          <button type="button" className="link-button" onClick={onShowLinks}>
            {node.linkCount} · {node.internalLinkCount} internal
          </button>
        ) : (
          <span className="muted small ellipsis" title={node.error ?? undefined}>
            {node.error ?? '—'}
          </span>
        )}
      </span>
      <span className="muted small">
        {childCount > 0 ? `${childCount} ${childCount === 1 ? 'child' : 'children'}` : ''}
      </span>
    </div>
  )
}

const TreeSummaryBar = ({ job, summary }: { job: Job; summary: ReturnType<typeof summarize> }) => {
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
          <dd>{summary.crawled}</dd>
        </div>
        <div>
          <dt>Failed / skipped</dt>
          <dd>
            {summary.failed} / {summary.skipped}
          </dd>
        </div>
        <div>
          <dt>Max depth reached</dt>
          <dd>
            {summary.maxDepthReached} of {job.maxDepth}
          </dd>
        </div>
        <div>
          <dt>Average DLR</dt>
          <dd>{summary.averageRatio === null ? '—' : formatRatio(summary.averageRatio)}</dd>
        </div>
      </dl>
    </>
  )
}
