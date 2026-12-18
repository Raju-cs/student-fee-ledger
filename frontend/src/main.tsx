import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { CssBaseline } from '@mui/material';
import { BranchProvider } from './BranchContext';
import Layout from './Layout';
import StudentsPage from './pages/StudentsPage';
import AdmissionPage from './pages/AdmissionPage';
import StudentDetailPage from './pages/StudentDetailPage';
import CollectionsPage from './pages/CollectionsPage';
import SetupPage from './pages/SetupPage';

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <CssBaseline />
    <BranchProvider>
      <BrowserRouter>
        <Routes>
          <Route element={<Layout />}>
            <Route path="/" element={<Navigate to="/students" replace />} />
            <Route path="/students" element={<StudentsPage />} />
            <Route path="/students/:id" element={<StudentDetailPage />} />
            <Route path="/admission" element={<AdmissionPage />} />
            <Route path="/collections" element={<CollectionsPage />} />
            <Route path="/setup" element={<SetupPage />} />
            <Route path="*" element={<p>Page not found.</p>} />
          </Route>
        </Routes>
      </BrowserRouter>
    </BranchProvider>
  </StrictMode>,
);
