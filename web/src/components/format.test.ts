import { expect, test } from 'vitest'
import { describeTimeline, formatDuration } from './format.ts'

test.each([
  [0, '0s'],
  [1_400, '1s'],
  [59_000, '59s'],
  [65_000, '1m 05s'],
  [3_725_000, '1h 02m'],
  [-500, '0s'],
])('formatDuration(%i) = %s', (ms, expected) => {
  expect(formatDuration(ms)).toBe(expected)
})

const at = (seconds: number) => new Date(Date.UTC(2026, 0, 1, 10, 0, seconds)).toISOString()
const TIME = /^Created \d{2}:\d{2}:\d{2}/

test('describes a finished job', () => {
  const line = describeTimeline({ status: 'Completed', createdAt: at(0), startedAt: at(1), completedAt: at(13) })
  expect(line).toMatch(TIME)
  expect(line).toMatch(/ · started \+1s · took 12s$/)
})

test('describes a running and a pending job', () => {
  const running = describeTimeline(
    { status: 'Running', createdAt: at(0), startedAt: at(2), completedAt: null },
    Date.parse(at(7)),
  )
  expect(running).toMatch(/ · started \+2s · running 5s$/)

  const pending = describeTimeline({ status: 'Pending', createdAt: at(0), startedAt: null, completedAt: null })
  expect(pending).toMatch(/ · waiting to start$/)
})

test('describes a job that finished without starting (canceled while pending)', () => {
  const line = describeTimeline({ status: 'Canceled', createdAt: at(0), startedAt: null, completedAt: at(3) })
  expect(line).toMatch(TIME)
  expect(line).toMatch(/ · not started$/)
})
