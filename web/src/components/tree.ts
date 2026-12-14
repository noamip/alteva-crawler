import type { PageNode } from '../api/jobs.ts'

/** Same-origin URLs become path + query so the hierarchy is readable; other URLs stay absolute. */
export function displayUrl(url: string, origin: string): string {
  try {
    const parsed = new URL(url)
    return parsed.origin === origin ? `${parsed.pathname}${parsed.search}` : url
  } catch {
    return url
  }
}

export function walk(node: PageNode, visit: (node: PageNode, parent: PageNode | null) => void, parent: PageNode | null = null) {
  visit(node, parent)
  node.children.forEach((child) => walk(child, visit, node))
}

export interface TreeSummary {
  pages: number
  crawled: number
  failed: number
  skipped: number
  maxDepthReached: number
  averageRatio: number | null
}

export function summarize(root: PageNode): TreeSummary {
  const summary: TreeSummary = { pages: 0, crawled: 0, failed: 0, skipped: 0, maxDepthReached: 0, averageRatio: null }
  let ratioSum = 0
  walk(root, (node) => {
    summary.pages++
    summary.maxDepthReached = Math.max(summary.maxDepthReached, node.depth)
    if (node.status === 'Crawled') {
      summary.crawled++
      ratioSum += node.domainLinkRatio
    } else if (node.status === 'Failed') summary.failed++
    else if (node.status === 'Skipped') summary.skipped++
  })
  summary.averageRatio = summary.crawled === 0 ? null : ratioSum / summary.crawled
  return summary
}

/** Pages whose path matches the query, plus their ancestors so each match keeps its place in the tree. */
export function matchingWithAncestors(root: PageNode, query: string, origin: string): Set<string> {
  const needle = query.trim().toLowerCase()
  const parents = new Map<string, PageNode | null>()
  const visible = new Set<string>()
  walk(root, (node, parent) => {
    parents.set(node.pageId, parent)
    if (displayUrl(node.url, origin).toLowerCase().includes(needle)) {
      for (let current: PageNode | null = node; current && !visible.has(current.pageId); current = parents.get(current.pageId) ?? null) {
        visible.add(current.pageId)
      }
    }
  })
  return visible
}
