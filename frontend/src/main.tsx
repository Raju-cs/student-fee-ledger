import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { createBrowserRouter, RouterProvider } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { CssBaseline, ThemeProvider, createTheme } from '@mui/material';
import { BranchProvider } from './hooks/useBranch';
import AppLayout from './layouts/AppLayout';
import DashboardPage from './pages/DashboardPage';
import StudentsPage from './pages/StudentsPage';
import AdmissionPage from './pages/AdmissionPage';
import StudentDetailPage from './pages/StudentDetailPage';
import ReceiptPage from './pages/ReceiptPage';
import CollectionsPage from './pages/CollectionsPage';
import SetupPage from './pages/SetupPage';
import NotFoundPage from './pages/NotFoundPage';
import { ApiError } from './services/api';

const theme = createTheme({
  palette: {
    primary: { main: '#1f4e79' },
    background: { default: '#f5f7fa' },
  },
  shape: { borderRadius: 8 },
  typography: { fontFamily: 'system-ui, -apple-system, "Segoe UI", Roboto, sans-serif', button: { textTransform: 'none', fontWeight: 600 } },
  components: {
    MuiButton: { defaultProps: { disableElevation: true } },
    MuiTableCell: { styleOverrides: { head: { fontWeight: 600 } } },
  },
});

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      // Don't retry client errors (404 etc.); retry transient failures once.
      retry: (count, error) => !(error instanceof ApiError && error.status >= 400 && error.status < 500) && count < 1,
      refetchOnWindowFocus: true,
    },
  },
});

const router = createBrowserRouter([
  {
    element: <AppLayout />,
    children: [
      { path: '/', element: <DashboardPage /> },
      { path: '/students', element: <StudentsPage /> },
      { path: '/students/:studentId', element: <StudentDetailPage /> },
      { path: '/admission', element: <AdmissionPage /> },
      { path: '/receipts/:paymentId', element: <ReceiptPage /> },
      { path: '/collections', element: <CollectionsPage /> },
      { path: '/setup', element: <SetupPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
]);

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <QueryClientProvider client={queryClient}>
        <BranchProvider>
          <RouterProvider router={router} />
        </BranchProvider>
      </QueryClientProvider>
    </ThemeProvider>
  </StrictMode>,
);
