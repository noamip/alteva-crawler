import { useQuery } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { jobsApi, type PageNode } from '../api/jobs.ts'
import { ErrorMessage, Loading } from './QueryState.tsx'
import { displayUrl } from './tree.ts'

type LinkFilter = 'all' | 'internal' | 'external'

interface LinksDrawerProps {
  jobId: string
  page: PageNode
  origin: string
  onClose: () => void
}

export const LinksDrawer = ({ jobId, page, origin, onClose }: LinksDrawerProps) => {
  const [filter, setFilter] = useState<LinkFilter>('all')
  const closeButton = useRef<HTMLButtonElement>(null)
  const links = useQuery({
    queryKey: ['jobs', jobId, 'pages', page.pageId, 'links'],
    queryFn: () => jobsApi.pageLinks(jobId, page.pageId),
    staleTime: Infinity,
  })

  useEffect(() => {
    closeButton.current?.focus()
    const onKeyDown = (event: KeyboardEvent) => event.key === 'Escape' && onClose()
    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [onClose])

  const all = links.data ?? []
  const counts = { all: all.length, internal: all.filter((l) => l.isInternal).length, external: all.filter((l) => !l.isInternal).length }
  const shown = all.filter((l) => filter === 'all' || (filter === 'internal') === l.isInternal)

  return (
    <div className="drawer-backdrop" onClick={onClose}>
      <aside
        className="drawer"
        role="dialog"
        aria-modal="true"
        aria-labelledby="drawer-title"
        onClick={(e) => e.stopPropagation()}
      >
        <header className="drawer-header">
          <div className="drawer-title">
            <h2 id="drawer-title">Outgoing links</h2>
            <a href={page.url} target="_blank" rel="noreferrer" className="ellipsis" title={page.url}>
              {displayUrl(page.url, origin)}
            </a>
          </div>
          <button type="button" ref={closeButton} onClick={onClose} aria-label="Close links panel">
            ✕
          </button>
        </header>

        <div className="segmented" role="group" aria-label="Filter links">
          {(['all', 'internal', 'external'] as const).map((value) => (
            <button key={value} type="button" aria-pressed={filter === value} onClick={() => setFilter(value)}>
              {value[0].toUpperCase() + value.slice(1)} ({counts[value]})
            </button>
          ))}
        </div>

        {links.isPending && <Loading label="Loading links…" />}
        {links.isError && <ErrorMessage error={links.error} />}
        {links.isSuccess && shown.length === 0 && <p className="muted small">No {filter === 'all' ? '' : filter} links.</p>}
        <ul className="drawer-links">
          {shown.map((link) => (
            <li key={link.url}>
              <span className={link.isInternal ? 'tag tag-internal' : 'tag tag-external'}>
                {link.isInternal ? 'internal' : 'external'}
              </span>
              <a href={link.url} target="_blank" rel="noreferrer" className="ellipsis" title={link.url}>
                {link.isInternal ? displayUrl(link.url, origin) : link.url}
              </a>
            </li>
          ))}
        </ul>
      </aside>
    </div>
  )
}
