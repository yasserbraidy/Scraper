import { describe, expect, it } from 'vitest';
import { cleanup, render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach } from 'vitest';
import type { Ports } from '../../application/ports';
import { PortsProvider } from '../../application/PortsContext';
import { AuthProvider } from '../../application/auth';
import type { Session, UserRole } from '../../domain/models';
import { hasRole } from '../../domain/roles';
import { RequireRole } from './RequireRole';

afterEach(cleanup);

function portsFor(role: UserRole | null): Ports {
  const session: Session | null = role
    ? { accessToken: 't', expiresInSeconds: 900, user: { id: '1', email: 'u@x.y', role } }
    : null;
  return {
    auth: {
      login: () => Promise.reject(new Error('unused')),
      refresh: () => Promise.resolve(session),
      logout: () => Promise.resolve(),
      onSessionExpired: () => undefined,
    },
  } as unknown as Ports;
}

function renderGuard(role: UserRole | null, required: UserRole) {
  return render(
    <PortsProvider ports={portsFor(role)}>
      <QueryClientProvider client={new QueryClient()}>
        <AuthProvider>
          <MemoryRouter initialEntries={['/admin']}>
            <Routes>
              <Route path="/login" element={<p>login page</p>} />
              <Route
                path="/admin"
                element={
                  <RequireRole role={required}>
                    <p>secret</p>
                  </RequireRole>
                }
              />
            </Routes>
          </MemoryRouter>
        </AuthProvider>
      </QueryClientProvider>
    </PortsProvider>,
  );
}

describe('hasRole', () => {
  it('lets admins do everything and viewers only viewer things', () => {
    const admin = { id: '1', email: 'a', role: 'Admin' as const };
    const viewer = { id: '2', email: 'v', role: 'Viewer' as const };
    expect(hasRole(admin, 'Viewer')).toBe(true);
    expect(hasRole(admin, 'Admin')).toBe(true);
    expect(hasRole(viewer, 'Viewer')).toBe(true);
    expect(hasRole(viewer, 'Admin')).toBe(false);
    expect(hasRole(null, 'Viewer')).toBe(false);
  });
});

describe('RequireRole', () => {
  it('redirects anonymous users to the login page', async () => {
    renderGuard(null, 'Viewer');
    expect(await screen.findByText('login page')).toBeTruthy();
  });

  it('blocks a viewer from an admin route', async () => {
    renderGuard('Viewer', 'Admin');
    expect(await screen.findByRole('alert')).toBeTruthy();
    expect(screen.queryByText('secret')).toBeNull();
  });

  it('lets an admin through', async () => {
    renderGuard('Admin', 'Admin');
    expect(await screen.findByText('secret')).toBeTruthy();
  });
});
