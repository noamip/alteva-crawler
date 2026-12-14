import { useMemo, useState, type CSSProperties, type MouseEvent } from 'react'
import type { Job, PageNode } from '../api/jobs.ts'
import { formatRatio } from './format.ts'
import { LinksDrawer } from './LinksDrawer.tsx'
import { StatusBadge } from './StatusBadge.tsx'
import { displayUrl, matchingWithAncestors, walk } from './tree.ts'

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
          </div>
          {rows.map((node) => (
            <TreeRow
              key={node.pageId}
              node={node}
              origin={origin}
              jobMaxDepth={job.maxDepth}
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
  jobMaxDepth: number
  expanded: boolean
  canToggle: boolean
  onToggle: () => void
  onShowLinks: () => void
}

const TreeRow = ({ node, origin, jobMaxDepth, expanded, canToggle, onToggle, onShowLinks }: TreeRowProps) => {
  const childCount = node.children.length
  const crawled = node.status === 'Crawled'
  const toggleable = childCount > 0 && canToggle
  // Its internal links exist but were not queued because the page is already at the job's max depth.
  const stoppedAtMaxDepth = crawled && node.depth >= jobMaxDepth && node.internalLinkCount > 0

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
        {node.depth === 0 && <span className="start-label">(start page)</span>}
        {node.finalUrl && (
          <span className="redirect" title={`Redirected to ${node.finalUrl}`} aria-label={`Redirected to ${node.finalUrl}`}>
            ↪
          </span>
        )}
        {childCount > 0 && (
          <span
            className="row-note"
            title={`${childCount} new ${childCount === 1 ? 'page' : 'pages'} first discovered from this page`}
          >
            {childCount}
          </span>
        )}
        {stoppedAtMaxDepth && (
          <span className="row-note" title="Links not followed: max depth reached">
            max depth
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
      {crawled ? (
        <span className="num dlr" style={{ '--ratio': formatRatio(node.domainLinkRatio) } as CSSProperties}>
          {formatRatio(node.domainLinkRatio)}
        </span>
      ) : (
        <span className="num">—</span>
      )}
      <span>
        {crawled ? (
          <button type="button" className="link-button" onClick={onShowLinks}>
            {node.linkCount} ({node.internalLinkCount} internal)
          </button>
        ) : (
          <span className="muted small ellipsis" title={node.error ?? undefined}>
            {node.error ?? '—'}
          </span>
        )}
      </span>
    </div>
  )
}
