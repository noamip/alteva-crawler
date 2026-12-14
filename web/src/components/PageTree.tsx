import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { jobsApi, type PageNode } from '../api/jobs.ts'
import { formatRatio } from './format.ts'
import { ErrorMessage, Loading } from './QueryState.tsx'
import { StatusBadge } from './StatusBadge.tsx'

export function PageTree({ jobId, root }: { jobId: string; root: PageNode }) {
  return (
    <ul className="tree" role="tree">
      <PageTreeNode jobId={jobId} node={root} />
    </ul>
  )
}

function PageTreeNode({ jobId, node }: { jobId: string; node: PageNode }) {
  const [expanded, setExpanded] = useState(node.depth === 0)
  const [showLinks, setShowLinks] = useState(false)
  const hasChildren = node.children.length > 0

  return (
    <li role="treeitem" aria-expanded={hasChildren ? expanded : undefined}>
      <div className="tree-row">
        <button
          type="button"
          className="tree-toggle"
          onClick={() => setExpanded((e) => !e)}
          disabled={!hasChildren}
          aria-label={expanded ? 'Collapse' : 'Expand'}
        >
          {hasChildren ? (expanded ? '▾' : '▸') : '·'}
        </button>
        <a href={node.url} target="_blank" rel="noreferrer" className="tree-url" title={node.url}>
          {node.url}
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
        {hasChildren && <span className="muted small">{node.children.length} children</span>}
      </div>
      {showLinks && <PageLinksList jobId={jobId} pageId={node.pageId} />}
      {hasChildren && expanded && (
        <ul role="group">
          {node.children.map((child) => (
            <PageTreeNode key={child.pageId} jobId={jobId} node={child} />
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
