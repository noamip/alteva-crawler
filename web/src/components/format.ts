export const formatDate = (value: string | null) => (value ? new Date(value).toLocaleString() : '—')

export const formatRatio = (ratio: number) => `${(ratio * 100).toFixed(1)}%`
