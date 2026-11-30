import type { User, UserRole } from './models';

export function isAdmin(user: User | null | undefined): boolean {
  return user?.role === 'Admin';
}

/** Admins can do everything viewers can; viewers only get viewer access. */
export function hasRole(user: User | null | undefined, required: UserRole): boolean {
  if (!user) return false;
  return required === 'Viewer' ? true : user.role === 'Admin';
}
