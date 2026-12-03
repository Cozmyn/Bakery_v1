// TypeScript's generic casts do not validate network payloads at runtime.
export async function decodeApiResponse<T>(path: string, response: Response): Promise<T | undefined> {
  if(response.status === 204) return undefined
  const text = await response.text()
  if(!text) return undefined
  const contentType = (response.headers.get('content-type') || '').toLowerCase()
  if(contentType.includes('text/html') || /^\s*<(?:!doctype\s+html|html)(?:\s|>)/i.test(text))
    throw new Error(`Unexpected HTML response for API ${path}; check API URL and reverse proxy routing.`)
  if(contentType.includes('application/json') || contentType.includes('+json'))
    return JSON.parse(text) as T
  return text as unknown as T
}

export function requireApiArray<T>(path: string, value: unknown): T[] {
  if(!Array.isArray(value))
    throw new Error(`Expected a JSON array from API ${path}; received an invalid response.`)
  return value as T[]
}
