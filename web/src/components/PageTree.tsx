import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { jobsApi, type PageNode } from '../api/jobs.ts'
import { formatRatio } from './format.ts'
import { ErrorMessage, Loading } from './QueryState.tsx'
import { StatusBadge } from './StatusBadge.tsx'

/** Levels shown expanded when the tree first renders: the root and its children. */
const DEFAULT_EXPANDED_DEPTH = 1

function collect(node: PageNode, keep: (n: PageNode) => boolean, ids: string[] = []): string[] {
  if (keep(node)) ids.push(node.pageId)
  node.children.forEach((child) => collect(child, keep, ids))
  return ids
}

function treeStats(node: PageNode): { pages: number; depth: number } {
  return node.children.reduce(
    (acc, child) => {
      const sub = treeStats(child)
      return { pages: acc.pages + sub.pages, depth: Math.max(acc.depth, sub.depth) }
    },
    { pages: 1, depth: node.depth },
  )
}

/** Shows same-origin URLs as path + query so the hierarchy is readable; other URLs stay absolute. */
function displayUrl(url: string, origin: string) {
  try {
    const parsed = new URL(url)
    return parsed.origin === origin ? `${parsed.pathname}${parsed.search}` : url
  } catch {
    return url
  }
}

interface TreeContext {
  jobId: string
  origin: string
  expanded: Set<string>
  toggle: (pageId: string) => void
}

export function PageTree({ jobId, root }: { jobId: string; root: PageNode }) {
  const expandable = useMemo(() => collect(root, (n) => n.children.length > 0), [root])
  const stats = useMemo(() => treeStats(root), [root])
  const [expanded, setExpanded] = useState(
    () => new Set(collect(root, (n) => n.children.length > 0 && n.depth < DEFAULT_EXPANDED_DEPTH + 1)),
  )

  const context: TreeContext = {
    jobId,
    origin: new URL(root.url).origin,
    expanded,
    toggle: (pageId) =>
      setExpanded((current) => {
        const next = new Set(current)
        if (!next.delete(pageId)) next.add(pageId)
        return next
      }),
  }

  return (
    <>
      <div className="tree-toolbar">
        <span className="muted small">
          {stats.pages} pages · {stats.depth + 1} levels · paths relative to {context.origin}
        </span>
        <button type="button" onClick={() => setExpanded(new Set(expandable))}>
          Expand all
        </button>
        <button type="button" onClick={() => setExpanded(new Set())}>
          Collapse all
        </button>
      </div>
      <ul className="tree" role="tree">
        <PageTreeNode node={root} context={context} />
      </ul>
    </>
  )
}

function PageTreeNode({ node, context }: { node: PageNode; context: TreeContext }) {
  const [showLinks, setShowLinks] = useState(false)
  const hasChildren = node.children.length > 0
  const expanded = context.expanded.has(node.pageId)

  return (
    <li role="treeitem" aria-expanded={hasChildren ? expanded : undefined}>
      <div className="tree-row">
        <button
          type="button"
          className="tree-toggle"
          onClick={() => context.toggle(node.pageId)}
          disabled={!hasChildren}
          aria-label={hasChildren ? `${expanded ? 'Collapse' : 'Expand'} ${node.url}` : undefined}
        >
          {hasChildren ? (expanded ? '▾' : '▸') : '•'}
        </button>
        <span className="depth" title={`Depth ${node.depth}`}>
          d{node.depth}
        </span>
        <a href={node.url} target="_blank" rel="noreferrer" className="tree-url" title={node.url}>
          {displayUrl(node.url, context.origin)}
        </a>
        <StatusBadge status={node.status} />
        {node.status === 'Crawled' ? (
          <>
            <span className="metric" title="Domain Link Ratio = internal links / all outgoing links">
              DLR {formatRatio(node.domainLinkRatio)}
            </span>
            <button type="button" className="link-button" onClick={() => setShowLinks((s) => !s)}>
              {node.internalLinkCount}/{node.linkCount} links
            </button>
          </>
        ) : (
          node.error && <span className="muted small">{node.error}</span>
        )}
        {hasChildren && !expanded && (
          <span className="muted small">
            {node.children.length} {node.children.length === 1 ? 'child' : 'children'}
          </span>
        )}
      </div>
      {showLinks && <PageLinksList jobId={context.jobId} pageId={node.pageId} />}
      {hasChildren && expanded && (
        <ul role="group">
          {node.children.map((child) => (
            <PageTreeNode key={child.pageId} node={child} context={context} />
          ))}
        </ul>
      )}
    </li>
  )
}

function PageLinksList({ jobId, pageId }: { jobId: string; pageId: string }) {
  const links = useQuery({
    queryKey: ['jobs', jobId, 'pages', pageId, 'links'],
    queryFn: () => jobsApi.pageLinks(jobId, pageId),
    staleTime: Infinity,
  })

  if (links.isPending) return <Loading label="Loading links…" />
  if (links.isError) return <ErrorMessage error={links.error} />
  if (links.data.length === 0) return <p className="muted small links">No outgoing links.</p>

  return (
    <ul className="links">
      {links.data.map((link) => (
        <li key={link.url}>
          <span className={link.isInternal ? 'tag tag-internal' : 'tag tag-external'}>
            {link.isInternal ? 'internal' : 'external'}
          </span>{' '}
          <a href={link.url} target="_blank" rel="noreferrer">
            {link.url}
          </a>
        </li>
      ))}
    </ul>
  )
}
