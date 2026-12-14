import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, test, vi } from 'vitest'
import { CopyButton } from './CopyButton.tsx'

afterEach(() => vi.unstubAllGlobals())

test('copies the text and confirms', async () => {
  const writeText = vi.fn().mockResolvedValue(undefined)
  vi.stubGlobal('navigator', { clipboard: { writeText } })
  render(<CopyButton text="abc-123" label="Copy job ID" />)

  fireEvent.click(screen.getByRole('button', { name: 'Copy job ID' }))

  expect(await screen.findByText('Copied')).toBeInTheDocument()
  expect(writeText).toHaveBeenCalledWith('abc-123')
})

test('reports when the clipboard is unavailable', async () => {
  vi.stubGlobal('navigator', {})
  render(<CopyButton text="abc-123" label="Copy job ID" />)

  fireEvent.click(screen.getByRole('button', { name: 'Copy job ID' }))

  expect(await screen.findByText('Copy failed')).toBeInTheDocument()
})
