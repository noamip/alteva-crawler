import type { ReactNode } from 'react'

export const Loading = ({ label = 'Loading…' }: { label?: string }) => {
  return (
    <p className="muted" role="status">
      {label}
    </p>
  )
}

export const ErrorMessage = ({ error, action }: { error: unknown; action?: ReactNode }) => {
  const message = error instanceof Error ? error.message : 'Something went wrong.'
  return (
    <div className="error" role="alert">
      <span>{message}</span>
      {action}
    </div>
  )
}
