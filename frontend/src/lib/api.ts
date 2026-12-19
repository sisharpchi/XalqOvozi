import { networkError } from '../i18n/uz'
import type { Receipt } from './types'

export const apiRoot = '/api/v1'
interface Problem { title?: string; errors?: Record<string, string[]> }

export class ApiError extends Error {
  readonly status: number

  constructor(status: number, problem?: Problem) {
    super(Object.values(problem?.errors || {}).flat()[0] || problem?.title || networkError)
    this.name = 'ApiError'
    this.status = status
  }
}

async function parse<T>(response: Response): Promise<T> {
  if (!response.ok) {
    const problem = await response.json().catch(() => undefined) as Problem | undefined
    throw new ApiError(response.status, problem)
  }
  return response.status === 204 ? undefined as T : response.json() as Promise<T>
}

export async function get<T>(path: string, signal?: AbortSignal): Promise<T> {
  return parse<T>(await fetch(apiRoot + path, { signal }))
}

async function csrf() {
  return (await get<{ token: string }>('/auth/csrf')).token
}

export async function write<T>(path: string, body?: unknown, method = 'POST'): Promise<T> {
  const token = await csrf()
  return parse<T>(await fetch(apiRoot + path, {
    method,
    headers: { 'X-CSRF-Token': token, ...(body ? { 'Content-Type': 'application/json' } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  }))
}

export async function upload(form: FormData, onProgress: (value: number) => void, signal: AbortSignal): Promise<Receipt> {
  const token = await csrf()
  signal.throwIfAborted()
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest()
    const abort = () => xhr.abort()
    signal.addEventListener('abort', abort, { once: true })
    xhr.open('POST', apiRoot + '/public/appeals')
    xhr.setRequestHeader('X-CSRF-Token', token)
    xhr.timeout = 300_000
    xhr.responseType = 'json'
    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable) onProgress(Math.floor(event.loaded / event.total * 100))
    }
    xhr.onload = () => xhr.status >= 200 && xhr.status < 300 && xhr.response?.referenceNumber
      ? resolve(xhr.response as Receipt) : reject(new ApiError(xhr.status, xhr.response as Problem))
    xhr.onerror = xhr.ontimeout = () => reject(new Error(networkError))
    xhr.onabort = () => reject(new DOMException('Upload cancelled', 'AbortError'))
    xhr.onloadend = () => signal.removeEventListener('abort', abort)
    xhr.send(form)
  })
}

export function errorText(error: unknown) {
  if (error instanceof ApiError) return error.message
  return networkError
}
