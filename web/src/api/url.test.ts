import { expect, test } from 'vitest'
import { toCrawlUrl } from './url.ts'

test.each([
  ['example.com', 'https://example.com/'],
  ['http://example.com/a', 'http://example.com/a'],
  ['//example.com', 'https://example.com/'],
  ['localhost:8080/x', 'https://localhost:8080/x'],
  ['mailto:a@b.c', null],
  ['javascript:alert(1)', null],
  ['ftp://example.com', null],
])('toCrawlUrl(%s) = %s', (input, expected) => {
  expect(toCrawlUrl(input)).toBe(expected)
})
