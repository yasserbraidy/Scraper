import { Navigate, Route, Routes } from 'react-router-dom';
import { Layout } from './components/Layout';
import { OpenAssistant } from './components/assistant/context';
import { RequireRole } from './components/RequireRole';
import { AiCostPage } from './pages/AiCostPage';
import { ActivityPage } from './pages/ActivityPage';
import { ChangesPage } from './pages/ChangesPage';
import { DashboardPage } from './pages/DashboardPage';
import { DocumentPage } from './pages/DocumentPage';
import { DocumentsPage } from './pages/DocumentsPage';
import { CrawlPage } from './pages/CrawlPage';
import { HowItWorksPage } from './pages/HowItWorksPage';
import { LoginPage } from './pages/LoginPage';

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
        <Route path="search" element={<OpenAssistant tab="search" />} />
        <Route path="ask" element={<OpenAssistant tab="ask" />} />
        <Route path="graph" element={<OpenAssistant tab="graph" />} />
        <Route path="how-it-works" element={<HowItWorksPage />} />
        <Route path="ai-cost" element={<AiCostPage />} />
        <Route path="documents" element={<DocumentsPage />} />
        <Route path="documents/:id" element={<DocumentPage />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}
