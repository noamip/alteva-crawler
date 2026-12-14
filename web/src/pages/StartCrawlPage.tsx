import { useMutation } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { ApiError, type FieldErrors } from '../api/client.ts'
import { jobsApi } from '../api/jobs.ts'
import { toCrawlUrl } from '../api/url.ts'
import { ErrorMessage } from '../components/QueryState.tsx'

const MAX_DEPTH = 5

function validate(url: string, maxDepth: string): FieldErrors {
  const errors: FieldErrors = {}
  if (!url.trim()) errors.url = ['URL is required.']
  else if (!toCrawlUrl(url)) errors.url = ['Enter a web address such as example.com or https://example.com (http and https only).']
  if (maxDepth !== '') {
    const depth = Number(maxDepth)
    if (!Number.isInteger(depth) || depth < 0 || depth > MAX_DEPTH)
      errors.maxDepth = [`Max depth must be a whole number from 0 to ${MAX_DEPTH}.`]
  }
  return errors
}

export const StartCrawlPage = () => {
  const navigate = useNavigate()
  const [url, setUrl] = useState('')
  const [maxDepth, setMaxDepth] = useState('')
  const [errors, setErrors] = useState<FieldErrors>({})

  const create = useMutation({
    mutationFn: () => jobsApi.create(toCrawlUrl(url)!, maxDepth === '' ? undefined : Number(maxDepth)),
    onSuccess: ({ jobId }) => navigate(`/jobs/${jobId}`),
    onError: (error) => {
      if (error instanceof ApiError) setErrors(error.fieldErrors)
    },
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const clientErrors = validate(url, maxDepth)
    setErrors(clientErrors)
    if (Object.keys(clientErrors).length === 0) create.mutate()
  }

  const serverError = create.isError && Object.keys(errors).length === 0 ? create.error : null

  return (
    <section className="card">
      <h1>Start a crawl</h1>
      <form onSubmit={submit} noValidate className="form">
        <label>
          Website URL <span className="muted">(https:// is added if you leave it out)</span>
          <input
            type="text"
            inputMode="url"
            autoCapitalize="off"
            spellCheck={false}
            value={url}
            onChange={(e) => setUrl(e.target.value)}
            placeholder="example.com"
            aria-invalid={!!errors.url}
            aria-describedby={errors.url ? 'url-error' : undefined}
            autoFocus
          />
          {errors.url && (
            <span id="url-error" className="field-error">
              {errors.url[0]}
            </span>
          )}
        </label>
        <label>
          Max depth <span className="muted">(optional, default 2)</span>
          <input
            type="number"
            min={0}
            max={MAX_DEPTH}
            value={maxDepth}
            onChange={(e) => setMaxDepth(e.target.value)}
            placeholder="2"
            aria-invalid={!!errors.maxDepth}
            aria-describedby={errors.maxDepth ? 'depth-error' : undefined}
          />
          {errors.maxDepth && (
            <span id="depth-error" className="field-error">
              {errors.maxDepth[0]}
            </span>
          )}
        </label>
        {serverError && <ErrorMessage error={serverError} />}
        <button type="submit" className="primary" disabled={create.isPending}>
          {create.isPending ? 'Starting…' : 'Start Crawl'}
        </button>
      </form>
    </section>
  )
}
