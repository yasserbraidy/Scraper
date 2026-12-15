import { Navigate, Route, Routes } from 'react-router-dom';
import { Layout } from './components/Layout';
import { RequireRole } from './components/RequireRole';
import { AiCostPage } from './pages/AiCostPage';
import { AskPage } from './pages/AskPage';
import { GraphPage } from './pages/GraphPage';
import { ActivityPage } from './pages/ActivityPage';
import { ChangesPage } from './pages/ChangesPage';
import { DashboardPage } from './pages/DashboardPage';
import { DocumentPage } from './pages/DocumentPage';
import { DocumentsPage } from './pages/DocumentsPage';
import { CrawlPage } from './pages/CrawlPage';
import { LoginPage } from './pages/LoginPage';
import { SearchPage } from './pages/SearchPage';

export function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route
        element={
          <RequireRole role="Viewer">
            <Layout />
          </RequireRole>
        }
      >
        <Route index element={<DashboardPage />} />
        <Route path="crawls/:id" element={<CrawlPage />} />
        <Route path="jobs" element={<Navigate to="/" replace />} />
        <Route path="activity" element={<ActivityPage />} />
        <Route path="changes" element={<ChangesPage />} />
        <Route path="search" element={<SearchPage />} />
        <Route path="ask" element={<AskPage />} />
        <Route path="graph" element={<GraphPage />} />
        <Route path="ai-cost" element={<AiCostPage />} />
        <Route path="documents" element={<DocumentsPage />} />
        <Route path="documents/:id" element={<DocumentPage />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}
