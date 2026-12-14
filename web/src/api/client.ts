import type { z } from 'zod'

/** Field errors from an ASP.NET Core validation problem (`errors: { field: [messages] }`). */
export type FieldErrors = Record<string, string[]>

export class ApiError extends Error {
  readonly status: number
  readonly body: unknown

  constructor(status: number, body: unknown) {
    super(problemTitle(body) ?? `Request failed with status ${status}`)
    this.status = status
    this.body = body
  }

  get fieldErrors(): FieldErrors {
    const errors = (this.body as { errors?: unknown } | undefined)?.errors
    return errors && typeof errors === 'object' ? (errors as FieldErrors) : {}
  }
}

function problemTitle(body: unknown): string | undefined {
  const problem = body as { detail?: unknown; title?: unknown } | undefined
  const text = problem?.detail ?? problem?.title
  return typeof text === 'string' ? text : undefined
}

/** Fetches JSON from the API and validates it with a zod schema. */
export async function apiFetch<T>(path: string, schema: z.ZodType<T>, init?: RequestInit): Promise<T> {
  const res = await fetch(`/api${path}`, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...init?.headers },
  })
  const body: unknown = res.status === 204 ? undefined : await res.json().catch(() => undefined)
  if (!res.ok) throw new ApiError(res.status, body)
  return schema.parse(body)
}
