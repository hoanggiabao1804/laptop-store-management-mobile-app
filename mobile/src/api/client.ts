export const apiUrl = process.env.EXPO_PUBLIC_API_URL?.replace(/\/+$/, '');

export type ApiError = Error & { status?: number; code?: string; fieldErrors?: Record<string, string[]>; details?: unknown };

let accessToken: string | null = null;
let refreshHandler: (() => Promise<string | null>) | null = null;

export function setAccessToken(token: string | null) {
  accessToken = token;
}
export function setRefreshHandler(handler: (() => Promise<string | null>) | null) {
  refreshHandler = handler;
}

export async function apiRequest<T>(
  path: string,
  options: RequestInit = {},
  allowRefresh = true,
): Promise<T> {
  if (!apiUrl) throw new Error('Chưa cấu hình EXPO_PUBLIC_API_URL trong mobile/.env.');

  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 15000);
  try {
    const headers = new Headers(options.headers);
    headers.set('Accept', 'application/json');
    if (options.body && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json');
    if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`);

    const response = await fetch(`${apiUrl}${path}`, { ...options, headers, signal: controller.signal });
    if (response.status === 204) return undefined as T;

    const text = await response.text();
    let data: unknown = null;
    if (text) {
      try { data = JSON.parse(text); } catch { data = null; }
    }

    if (response.status === 401 && refreshHandler && allowRefresh) {
      const refreshed = await refreshHandler();
      if (refreshed) return apiRequest<T>(path, options, false);
    }

    if (!response.ok) {
      const body = data as { code?: string; message?: string; detail?: string; title?: string; errors?: Record<string, string[]>; fieldErrors?: Record<string, string[]>; details?: unknown } | null;
      const error = new Error(body?.message || body?.detail || body?.title || `API trả về lỗi ${response.status}.`) as ApiError;
      error.status = response.status;
      error.code = body?.code;
      error.fieldErrors = body?.fieldErrors ?? body?.errors;
      error.details = body?.details;
      throw error;
    }
    return data as T;
  } catch (error) {
    if (error instanceof Error && error.name === 'AbortError') {
      throw new Error('Kết nối máy chủ hết thời gian chờ. Kiểm tra mạng và thử lại.');
    }
    throw error;
  } finally {
    clearTimeout(timeout);
  }
}

export async function getHealth(): Promise<{ status: string; service: string }> {
  if (!apiUrl) throw new Error('Chưa cấu hình EXPO_PUBLIC_API_URL trong mobile/.env.');
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 10000);
  try {
    const response = await fetch(`${apiUrl}/health`, { signal: controller.signal });
    if (!response.ok) throw new Error(`API trả về lỗi ${response.status}.`);
    const data: unknown = await response.json();
    if (!data || typeof data !== 'object' || !('status' in data) ||
        !('service' in data) || typeof data.status !== 'string' || typeof data.service !== 'string') {
      throw new Error('API trả về dữ liệu không hợp lệ.');
    }
    return { status: data.status, service: data.service };
  } finally {
    clearTimeout(timeout);
  }
}
