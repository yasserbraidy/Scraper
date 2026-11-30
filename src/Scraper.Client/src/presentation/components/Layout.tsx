import { NavLink, Outlet } from 'react-router-dom';
import { useAuth } from '../../application/auth';
import { Badge } from './common';

export function Layout() {
  const { user, logout } = useAuth();
  return (
    <div className="shell">
      <header className="topbar">
        <strong className="brand">Scraper Console</strong>
        <nav aria-label="Main">
          <NavLink to="/" end>
            Dashboard
          </NavLink>
          <NavLink to="/search">Search</NavLink>
          <NavLink to="/documents">Documents</NavLink>
        </nav>
        <div className="who">
          {user && (
            <>
              <span>{user.email}</span>
              <Badge tone={user.role === 'Admin' ? 'info' : 'neutral'}>{user.role}</Badge>
              <button type="button" onClick={() => void logout()}>
                Log out
              </button>
            </>
          )}
        </div>
      </header>
      <main className="content">
        <Outlet />
      </main>
    </div>
  );
}
