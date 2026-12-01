import { useState, type FormEvent } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../../application/auth';
import { ErrorBox, Icon } from '../components/common';

export function LoginPage() {
  const { user, ready, login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const from = (location.state as { from?: string } | null)?.from ?? '/';
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);

  if (ready && user) return <Navigate to={from} replace />;

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await login(email, password);
      navigate(from, { replace: true });
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="login">
      <div className="login-hero">
        <div className="brand">
          <span className="brand-logo">
            <Icon name="bolt" />
          </span>
          Scraper
        </div>
        <h2>Crawl, clean and search the web at scale.</h2>
        <p>A distributed, fault-tolerant crawler with live monitoring, versioned documents and full-text search.</p>
        <ul className="hero-points">
          <li>
            <Icon name="worker" /> Scalable stateless workers
          </li>
          <li>
            <Icon name="retry" /> Automatic retries and a dead-letter queue
          </li>
          <li>
            <Icon name="shield" /> Role-based access for admins and viewers
          </li>
        </ul>
      </div>
      <div className="login-form-wrap">
        <form className="login-card" onSubmit={(e) => void submit(e)}>
          <h1>Welcome back</h1>
          <p className="muted">Sign in to your console.</p>
          <label>
            Email
            <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="username" placeholder="you@company.com" required />
          </label>
          <label>
            Password
            <input
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              autoComplete="current-password"
              placeholder="••••••••"
              required
            />
          </label>
          {error ? <ErrorBox error={error} /> : null}
          <button type="submit" className="primary" disabled={busy}>
            {busy ? 'Signing in…' : 'Sign in'}
          </button>
        </form>
      </div>
    </div>
  );
}
