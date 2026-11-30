import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import type { User } from '../domain/models';
import { usePorts } from './PortsContext';

interface AuthState {
  user: User | null;
  /** False until the first attempt to restore a session from the refresh cookie finished. */
  ready: boolean;
  login(email: string, password: string): Promise<void>;
  logout(): Promise<void>;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const { auth } = usePorts();
  const queryClient = useQueryClient();
  const [user, setUser] = useState<User | null>(null);
  const [ready, setReady] = useState(false);

  useEffect(() => {
    let active = true;
    auth.onSessionExpired(() => {
      setUser(null);
      queryClient.clear();
    });
    auth
      .refresh()
      .then((session) => active && setUser(session?.user ?? null))
      .catch(() => active && setUser(null))
      .finally(() => active && setReady(true));
    return () => {
      active = false;
    };
  }, [auth, queryClient]);

  const login = useCallback(
    async (email: string, password: string) => {
      const session = await auth.login(email, password);
      setUser(session.user);
    },
    [auth],
  );

  const logout = useCallback(async () => {
    try {
      await auth.logout();
    } finally {
      setUser(null);
      queryClient.clear();
    }
  }, [auth, queryClient]);

  const value = useMemo(() => ({ user, ready, login, logout }), [user, ready, login, logout]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside <AuthProvider>');
  return ctx;
}
