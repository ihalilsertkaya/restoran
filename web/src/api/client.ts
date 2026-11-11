/** Sunucunun döndürdüğü Türkçe hata mesajını taşır; ekranda direkt gösterilir. */
export class ApiError extends Error {
  readonly status: number

  constructor(message: string, status: number) {
    super(message)
    this.status = status
  }
}

/** Oturum düştüğünde (401) giriş ekranına dönmek için dinlenen olay. */
export const UNAUTHORIZED_EVENT = 'restoran:unauthorized'

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  const isForm = body instanceof FormData
  const response = await fetch(`/api${url}`, {
    method,
    headers: body === undefined || isForm ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
  })

  if (response.status === 401 && !url.startsWith('/auth/')) {
    window.dispatchEvent(new Event(UNAUTHORIZED_EVENT))
    throw new ApiError('Oturum kapandı, tekrar giriş yapın.', 401)
  }
  if (!response.ok) throw new ApiError(await readErrorMessage(response), response.status)
  if (response.status === 204) return undefined as T
  return response.json() as Promise<T>
}

async function readErrorMessage(response: Response): Promise<string> {
  if (response.status === 403 && !response.headers.get('content-type')?.includes('json'))
    return 'Bu işlem için yetkiniz yok.'
  try {
    const problem = await response.json()
    if (problem.detail) return problem.detail
    if (problem.errors) return Object.values<string[]>(problem.errors).flat().join(' ')
    if (problem.title) return problem.title
  } catch {
    // Gövde JSON değil; aşağıdaki genel mesaj kullanılır.
  }
  return `Sunucu hatası (${response.status})`
}

export const api = {
  get: <T>(url: string) => request<T>('GET', url),
  post: <T>(url: string, body?: unknown) => request<T>('POST', url, body ?? {}),
  put: <T = void>(url: string, body: unknown) => request<T>('PUT', url, body),
  patch: <T>(url: string, body: unknown) => request<T>('PATCH', url, body),
  delete: <T = void>(url: string) => request<T>('DELETE', url),
  upload: <T>(url: string, form: FormData) => request<T>('POST', url, form),
}
