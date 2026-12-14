import { z } from 'zod'
import { apiFetch } from './client.ts'

export const jobStatuses = ['Pending', 'Running', 'Completed', 'Failed', 'Canceled'] as const
export const jobStatusSchema = z.enum(jobStatuses)
export type JobStatus = z.infer<typeof jobStatusSchema>

export const pageStatusSchema = z.enum(['Queued', 'Crawled', 'Skipped', 'Failed'])
export type PageStatus = z.infer<typeof pageStatusSchema>

export const isTerminal = (status: JobStatus) => status === 'Completed' || status === 'Failed' || status === 'Canceled'

const timestamp = z.string()
const optionalTimestamp = timestamp.nullable()

export const jobSchema = z.object({
  jobId: z.string(),
  url: z.string(),
  status: jobStatusSchema,
  maxDepth: z.number(),
  maxPages: z.number(),
  createdAt: timestamp,
  startedAt: optionalTimestamp,
  completedAt: optionalTimestamp,
  failureReason: z.string().nullable(),
  pageLimitReached: z.boolean(),
  pages: z.object({
    total: z.number(),
    queued: z.number(),
    crawled: z.number(),
    skipped: z.number(),
    failed: z.number(),
  }),
})
export type Job = z.infer<typeof jobSchema>

export const jobSummarySchema = z.object({
  jobId: z.string(),
  url: z.string(),
  status: jobStatusSchema,
  createdAt: timestamp,
  startedAt: optionalTimestamp,
  completedAt: optionalTimestamp,
  pageCount: z.number(),
})
export type JobSummary = z.infer<typeof jobSummarySchema>

const historySchema = z.object({
  items: z.array(jobSummarySchema),
  page: z.number(),
  pageSize: z.number(),
  totalCount: z.number(),
})
export type History = z.infer<typeof historySchema>

export interface PageNode {
  pageId: string
  url: string
  finalUrl: string | null
  depth: number
  status: PageStatus
  httpStatusCode: number | null
  linkCount: number
  internalLinkCount: number
  domainLinkRatio: number
  error: string | null
  children: PageNode[]
}

export const pageNodeSchema: z.ZodType<PageNode> = z.lazy(() =>
  z.object({
    pageId: z.string(),
    url: z.string(),
    finalUrl: z.string().nullable(),
    depth: z.number(),
    status: pageStatusSchema,
    httpStatusCode: z.number().nullable(),
    linkCount: z.number(),
    internalLinkCount: z.number(),
    domainLinkRatio: z.number(),
    error: z.string().nullable(),
    children: z.array(pageNodeSchema),
  }),
)

const pageLinksSchema = z.array(z.object({ url: z.string(), isInternal: z.boolean() }))
export type PageLinks = z.infer<typeof pageLinksSchema>

export const jobsApi = {
  create: (url: string, maxDepth?: number) =>
    apiFetch('/jobs', z.object({ jobId: z.string() }), {
      method: 'POST',
      body: JSON.stringify({ url, maxDepth }),
    }),
  get: (jobId: string) => apiFetch(`/jobs/${jobId}`, jobSchema),
  tree: (jobId: string) => apiFetch(`/jobs/${jobId}/tree`, pageNodeSchema),
  pageLinks: (jobId: string, pageId: string) => apiFetch(`/jobs/${jobId}/pages/${pageId}/links`, pageLinksSchema),
  history: (page: number, pageSize: number) => apiFetch(`/jobs?page=${page}&pageSize=${pageSize}`, historySchema),
  cancel: (jobId: string) => apiFetch(`/jobs/${jobId}/cancel`, z.unknown(), { method: 'POST' }),
}
