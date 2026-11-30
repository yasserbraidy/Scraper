import type { ReactNode } from 'react';
import { Navigate, useLocation } from 'react-router-dom';
import { useAuth } from '../../application/auth';
import { hasRole } from '../../domain/roles';
import type { UserRole } from '../../domain/models';
import { Loading } from './common';

/** Route guard: signed-in users with at least the given role. Admins satisfy every viewer route. */
export function RequireRole({ role, children }: { role: UserRole; children: ReactNode }) {
  const { user, ready } = useAuth();
  const location = useLocation();

  if (!ready) return <Loading label="Restoring session…" />;
  if (!user) return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  if (!hasRole(user, role)) {
    return (
      <div className="alert alert-error" role="alert">
        You do not have permission to view this page (requires {role}).
      </div>
    );
  }
  return <>{children}</>;
}
