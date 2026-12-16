import { NavLink, Outlet } from 'react-router-dom';
import { useAuth } from '../../application/auth';
import { Icon } from './common';
import { useTheme } from '../theme';
import { AssistantPanel } from './assistant/AssistantPanel';
import { AssistantProvider, useAssistant } from './assistant/context';

export function Layout() {
  return (
    <AssistantProvider>
      <Shell />
    </AssistantProvider>
  );
}

function Shell() {
  const { user, logout } = useAuth();
  const assistant = useAssistant();
  const { theme, toggle } = useTheme();
  const next = theme === 'dark' ? 'light' : 'dark';
  return (
    <div className={`shell${assistant.open ? ' with-assistant' : ''}`}>
      <aside className="sidebar">
        <div className="brand">
          <span className="brand-logo">
            <Icon name="bolt" />
          </span>
          <span>
            Scraper
            <small>Distributed crawler</small>
          </span>
        </div>
        <nav className="nav" aria-label="Main">
          <span className="nav-label">Workspace</span>
          <NavLink to="/" end>
            <Icon name="dashboard" />
            Dashboard
          </NavLink>
          <NavLink to="/activity">
            <Icon name="bolt" />
            Activity
          </NavLink>
          <NavLink to="/changes">
            <Icon name="retry" />
            Changes
          </NavLink>
          <NavLink to="/ai-cost">
            <Icon name="shield" />
            AI cost
          </NavLink>
          <NavLink to="/documents">
            <Icon name="docs" />
            Documents
          </NavLink>
          <NavLink to="/how-it-works">
            <Icon name="book" />
            How it works
          </NavLink>
          <span className="nav-label">Assistant</span>
          <button type="button" className={`nav-action${assistant.open ? ' on' : ''}`} aria-pressed={assistant.open} onClick={assistant.toggle}>
            <Icon name="spark" />
            Ask, search, graph
          </button>
        </nav>
        <button type="button" className="theme-toggle" onClick={toggle} aria-label={`Switch to ${next} mode`}>
          <Icon name={theme === 'dark' ? 'sun' : 'moon'} />
          {theme === 'dark' ? 'Light mode' : 'Dark mode'}
        </button>
        {user && (
          <div className="sidebar-foot">
            <span className="avatar">{user.email.charAt(0).toUpperCase()}</span>
            <span className="who-text">
              <strong title={user.email}>{user.email}</strong>
              <span>{user.role}</span>
            </span>
            <button type="button" className="icon-btn" title="Log out" aria-label="Log out" onClick={() => void logout()}>
              <Icon name="logout" />
            </button>
          </div>
        )}
      </aside>
      <main className="content">
        <Outlet />
        <footer className="sources">
          Job data crawled from{' '}
          <a href="https://weworkremotely.com" target="_blank" rel="noopener noreferrer">
            We Work Remotely
          </a>
          ,{' '}
          <a href="https://www.arbeitnow.com" target="_blank" rel="noopener noreferrer">
            Arbeitnow
          </a>{' '}
          and{' '}
          {/* Remote OK asks for a followed link back wherever its data is shown, so no nofollow here. */}
          <a href="https://remoteok.com" target="_blank" rel="noopener">
            Remote OK
          </a>
          . Postings remain the property of their publishers.
        </footer>
      </main>
      <AssistantPanel />
      {!assistant.open && (
        <button type="button" className="chat-fab primary" onClick={() => assistant.show()} aria-label="Open the AI assistant">
          <Icon name="spark" />
          Ask AI
        </button>
      )}
    </div>
  );
}
