import { describe, expect, it, vi } from 'vitest';
import { ApiError, HttpClient } from './httpClient';

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const session = {
  accessToken: 'new-token',
  expiresInSeconds: 900,
  user: { id: '1', email: 'a@b.c', role: 'Admin' },
};

describe('HttpClient', () => {
  it('unwraps the envelope payload', async () => {
    const fetchImpl = vi.fn().mockResolvedValue(json(200, { status: true, payload: { hello: 'world' } }));
    const http = new HttpClient('/api/v1', fetchImpl as unknown as typeof fetch);
    await expect(http.get('/x', { q: 'a b', skip: undefined })).resolves.toEqual({ hello: 'world' });
    expect(fetchImpl.mock.calls[0][0]).toBe('/api/v1/x?q=a+b');
  });

  it('throws ApiError with message, status and code on failure envelopes', async () => {
    const fetchImpl = vi
      .fn()
      .mockResolvedValue(json(422, { status: false, message: 'Bad input', code: 'Validation.Failed', errors: { q: ['required'] } }));
    const http = new HttpClient('/api/v1', fetchImpl as unknown as typeof fetch);
    const error = await http.get('/x').catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ message: 'Bad input', status: 422, code: 'Validation.Failed', errors: { q: ['required'] } });
  });

  it('shares one refresh among concurrent 401s, then retries each request once with the new token', async () => {
    let refreshCalls = 0;
    const fetchImpl = vi.fn(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/auth/refresh')) {
        refreshCalls++;
        await new Promise((r) => setTimeout(r, 10));
        return json(200, { status: true, payload: session });
      }
      const auth = (init?.headers as Record<string, string> | undefined)?.Authorization;
      return auth === 'Bearer new-token'
        ? json(200, { status: true, payload: url })
        : json(401, { status: false, message: 'expired' });
    });
    const http = new HttpClient('/api/v1', fetchImpl as unknown as typeof fetch);
    http.setAccessToken('old-token');

    const results = await Promise.all([http.get('/a'), http.get('/b'), http.get('/c')]);

    expect(results).toEqual(['/api/v1/a', '/api/v1/b', '/api/v1/c']);
    expect(refreshCalls).toBe(1);
  });

  it('signals session expiry when the refresh fails', async () => {
    const fetchImpl = vi.fn(async (url: string) =>
      url.endsWith('/auth/refresh') ? json(401, { status: false, message: 'no cookie' }) : json(401, { status: false, message: 'expired' }),
    );
    const http = new HttpClient('/api/v1', fetchImpl as unknown as typeof fetch);
    const expired = vi.fn();
    http.onSessionExpired(expired);

    await expect(http.get('/a')).rejects.toBeInstanceOf(ApiError);
    expect(expired).toHaveBeenCalledOnce();
  });
});
