import React from 'react';
import { Routes, Route, Navigate, useLocation } from 'react-router-dom';
import { landingPath } from './lib/access';
import { AuthProvider, useAuth } from './context/AuthContext';
import { LoginPage } from './pages/LoginPage';
import { ChangePasswordPage } from './pages/ChangePasswordPage';
import { DashboardPage } from './pages/DashboardPage';
import { OfferingDetailPage } from './pages/OfferingDetailPage';
import { FacultyPanelPage } from './pages/FacultyPanelPage';
import { DepartmentPanelPage } from './pages/DepartmentPanelPage';
import { BolognaImportPage } from './pages/BolognaImportPage';
import { BolognaTermSetupPage } from './pages/BolognaTermSetupPage';
import { AuditLogsPage } from './pages/AuditLogsPage';
import { ExamWizardPage } from './pages/ExamWizardPage';
import { ExamAnalysisPage } from './pages/ExamAnalysisPage';
import { TermEvaluationPage } from './pages/TermEvaluationPage';
import { ReportPage } from './pages/ReportPage';
import { ContinuousImprovementPage } from './pages/ContinuousImprovementPage';

type RouteRequirement = 'faculty' | 'management';

const FullScreenMessage: React.FC<{ text: string }> = ({ text }) => (
  <div className="min-h-screen bg-[#F8F9FA] flex items-center justify-center text-sm text-gray-500">
    {text}
  </div>
);

const ProtectedRoute: React.FC<{
  children: React.ReactNode;
  require?: RouteRequirement;
  allowDuringPasswordChange?: boolean;
}> = ({ children, require, allowDuringPasswordChange = false }) => {
  const { isAuthenticated, user, isLoading, profileLoading, isFacultyManagement, hasManagementAccess } =
    useAuth();
  const location = useLocation();

  if (isLoading) {
    return <FullScreenMessage text="Oturum doğrulanıyor..." />;
  }

  if (!isAuthenticated || !user) {
    return <Navigate to="/login" state={{ from: location }} replace />;
  }

  if (user.mustChangePassword && !allowDuringPasswordChange) {
    return <Navigate to="/change-password" replace />;
  }

  if (require) {
    if (profileLoading) {
      return <FullScreenMessage text="Yetkiler yükleniyor..." />;
    }
    const allowed = require === 'faculty' ? isFacultyManagement : hasManagementAccess;
    if (!allowed) {
      return <Navigate to="/dashboard" replace />;
    }
  }

  return <>{children}</>;
};

const RootRedirect: React.FC = () => {
  const { isAuthenticated, user, isLoading, profile, profileLoading } = useAuth();

  if (isLoading || (isAuthenticated && !user?.mustChangePassword && profileLoading && !profile)) {
    return <FullScreenMessage text="Yükleniyor..." />;
  }

  if (!isAuthenticated || !user) {
    return <Navigate to="/login" replace />;
  }

  return <Navigate to={user.mustChangePassword ? '/change-password' : landingPath(profile)} replace />;
};

export default function App() {
  return (
    <AuthProvider>
      <Routes>
        <Route path="/" element={<RootRedirect />} />
        <Route path="/login" element={<LoginPage />} />
        <Route
          path="/change-password"
          element={
            <ProtectedRoute allowDuringPasswordChange>
              <ChangePasswordPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/dashboard"
          element={
            <ProtectedRoute>
              <DashboardPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/offerings/:offeringId"
          element={
            <ProtectedRoute>
              <OfferingDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/offerings/:offeringId/exams/:examId/wizard"
          element={
            <ProtectedRoute>
              <ExamWizardPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/offerings/:offeringId/exams/:examId/analysis"
          element={
            <ProtectedRoute>
              <ExamAnalysisPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/offerings/:offeringId/term-evaluation"
          element={
            <ProtectedRoute>
              <TermEvaluationPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/offerings/:offeringId/improvement"
          element={
            <ProtectedRoute>
              <ContinuousImprovementPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/reports/:kind/:id"
          element={
            <ProtectedRoute>
              <ReportPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/faculty"
          element={
            <ProtectedRoute require="faculty">
              <FacultyPanelPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/department"
          element={
            <ProtectedRoute require="management">
              <DepartmentPanelPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/department/bologna-term-setup"
          element={
            <ProtectedRoute require="management">
              <BolognaTermSetupPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/department/bologna-imports/:batchId"
          element={
            <ProtectedRoute require="management">
              <BolognaImportPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/audit-logs"
          element={
            <ProtectedRoute require="management">
              <AuditLogsPage />
            </ProtectedRoute>
          }
        />
        <Route path="*" element={<RootRedirect />} />
      </Routes>
    </AuthProvider>
  );
}
