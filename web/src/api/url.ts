/** "scheme:" at the start; a colon followed by digits is a port ("localhost:8080"), not a scheme. */
const EXPLICIT_SCHEME = /^[a-z][a-z0-9+.-]*:(?!\d)/i

/** Turns typed input into the URL to crawl: no scheme means https; other schemes than http(s) are rejected. */
export function toCrawlUrl(input: string): string | null {
  const trimmed = input.trim()
  if (!trimmed) return null
  const candidate = EXPLICIT_SCHEME.test(trimmed) ? trimmed : `https://${trimmed.replace(/^\/+/, '')}`
  try {
    const url = new URL(candidate)
    return (url.protocol === 'http:' || url.protocol === 'https:') && url.hostname ? url.href : null
  } catch {
    return null
  }
}
