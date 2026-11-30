import type { Session } from '../../domain/models';

export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly code: string | null = null,
    readonly errors: Record<string, string[]> | null = null,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

interface Envelope<T> {
  status: boolean;
  message?: string | null;
  payload?: T;
  errors?: Record<string, string[]> | null;
  code?: string | null;
}

export interface RequestOptions {
  query?: Record<string, string | number | undefined | null>;
  body?: unknown;
  /** Attach the access token and refresh+retry on 401. Default true. */
  auth?: boolean;
}

/** Unwraps the `{status,message,payload}` envelope or throws an ApiError. */
export async function unwrap<T>(response: Response): Promise<T> {
  let body: Envelope<T> | null = null;
  try {
    body = (await response.json()) as Envelope<T>;
  } catch {
    body = null;
  }
  if (!response.ok || (body && body.status === false)) {
    throw new ApiError(
      body?.message || `Request failed (${response.status})`,
      response.status,
      body?.code ?? null,
      body?.errors ?? null,
    );
  }
  return body?.payload as T;
}

export class HttpClient {
  private accessToken: string | null = null;
  private refreshInFlight: Promise<Session | null> | null = null;
  private expiredHandler: (() => void) | null = null;

  constructor(
    private readonly baseUrl: string,
    private readonly fetchImpl: typeof fetch = (...args) => fetch(...args),
  ) {}

  setAccessToken(token: string | null): void {
    this.accessToken = token;
  }

  onSessionExpired(handler: () => void): void {
    this.expiredHandler = handler;
  }

  /**
   * Single-flight refresh: concurrent 401s share one /auth/refresh call (refresh tokens rotate, so a second
   * parallel call would present an already-revoked token).
   */
  refreshSession(): Promise<Session | null> {
    this.refreshInFlight ??= this.doRefresh().finally(() => {
      this.refreshInFlight = null;
    });
    return this.refreshInFlight;
  }

  private async doRefresh(): Promise<Session | null> {
    const response = await this.fetchImpl(this.url('/auth/refresh'), {
      method: 'POST',
      credentials: 'include',
    });
    if (!response.ok) {
      this.accessToken = null;
      return null;
    }
    const session = await unwrap<Session>(response);
    this.accessToken = session.accessToken;
    return session;
  }

  async request<T>(method: string, path: string, options: RequestOptions = {}): Promise<T> {
    const auth = options.auth ?? true;
    const send = () => this.send(method, path, options, auth);

    let response = await send();
    if (response.status === 401 && auth) {
      const session = await this.refreshSession();
      if (!session) {
        this.expiredHandler?.();
        return unwrap<T>(response);
      }
      response = await send();
    }
    return unwrap<T>(response);
  }

  get<T>(path: string, query?: RequestOptions['query']): Promise<T> {
    return this.request<T>('GET', path, { query });
  }

  post<T>(path: string, body?: unknown, auth = true): Promise<T> {
    return this.request<T>('POST', path, { body, auth });
  }

  private send(method: string, path: string, options: RequestOptions, auth: boolean): Promise<Response> {
    const headers: Record<string, string> = { Accept: 'application/json' };
    if (options.body !== undefined) headers['Content-Type'] = 'application/json';
    if (auth && this.accessToken) headers.Authorization = `Bearer ${this.accessToken}`;
    return this.fetchImpl(this.url(path, options.query), {
      method,
      headers,
      credentials: 'include',
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
    });
  }

  private url(path: string, query?: RequestOptions['query']): string {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(query ?? {})) {
      if (value !== undefined && value !== null && value !== '') params.set(key, String(value));
    }
    const qs = params.toString();
    return `${this.baseUrl}${path}${qs ? `?${qs}` : ''}`;
  }
}
