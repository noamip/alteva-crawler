import { useEffect, useState } from 'react'

type CopyState = 'idle' | 'copied' | 'failed'

const LABELS: Record<CopyState, string> = { idle: 'Copy', copied: 'Copied', failed: 'Copy failed' }

export const CopyButton = ({ text, label }: { text: string; label: string }) => {
  const [state, setState] = useState<CopyState>('idle')

  useEffect(() => {
    if (state === 'idle') return
    const timer = setTimeout(() => setState('idle'), 1500)
    return () => clearTimeout(timer)
  }, [state])

  const copy = async () => {
    try {
      // Throws when the Clipboard API is unavailable (e.g. plain http on a non-localhost host).
      await navigator.clipboard.writeText(text)
      setState('copied')
    } catch {
      setState('failed')
    }
  }

  return (
    <button type="button" className="copy-button" onClick={copy} title={label} aria-label={state === 'idle' ? label : LABELS[state]}>
      {LABELS[state]}
    </button>
  )
}
