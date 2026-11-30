import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { BrowserRouter } from 'react-router-dom';
import { PortsProvider } from './application/PortsContext';
import { AuthProvider } from './application/auth';
import { createPorts } from './infrastructure/api/repositories';
import { App } from './presentation/App';
import './presentation/styles.css';

const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: 1, refetchOnWindowFocus: false } },
});
const ports = createPorts();

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <PortsProvider ports={ports}>
      <QueryClientProvider client={queryClient}>
        <AuthProvider>
          <BrowserRouter>
            <App />
          </BrowserRouter>
        </AuthProvider>
      </QueryClientProvider>
    </PortsProvider>
  </StrictMode>,
);
