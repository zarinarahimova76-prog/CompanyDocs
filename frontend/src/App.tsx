import { lazy } from 'react'
import { createBrowserRouter, RouterProvider } from 'react-router-dom'
import { ProtectedRoute, RequireAccess } from '@/auth/ProtectedRoute'
import { can } from '@/auth/permissions'
import { AppShell } from '@/components/layout/AppShell'
import { LoginPage } from '@/pages/LoginPage'

// Страницы грузятся по требованию: первая загрузка (экран входа) остаётся лёгкой.
const AcceptInvitationPage = lazy(() => import('@/pages/AcceptInvitationPage').then((m) => ({ default: m.AcceptInvitationPage })))
const AuditPage = lazy(() => import('@/pages/AuditPage').then((m) => ({ default: m.AuditPage })))
const ComposePage = lazy(() => import('@/pages/ComposePage').then((m) => ({ default: m.ComposePage })))
const DashboardPage = lazy(() => import('@/pages/DashboardPage').then((m) => ({ default: m.DashboardPage })))
const DocumentPage = lazy(() => import('@/pages/DocumentPage').then((m) => ({ default: m.DocumentPage })))
const DocumentsListPage = lazy(() => import('@/pages/DocumentsListPage').then((m) => ({ default: m.DocumentsListPage })))
const EmployeePage = lazy(() => import('@/pages/EmployeePage').then((m) => ({ default: m.EmployeePage })))
const EmployeesPage = lazy(() => import('@/pages/EmployeesPage').then((m) => ({ default: m.EmployeesPage })))
const NotFoundPage = lazy(() => import('@/pages/NotFoundPage').then((m) => ({ default: m.NotFoundPage })))
const ProfilePage = lazy(() => import('@/pages/ProfilePage').then((m) => ({ default: m.ProfilePage })))
const StructurePage = lazy(() => import('@/pages/StructurePage').then((m) => ({ default: m.StructurePage })))

const docs = (el: React.ReactNode) => <RequireAccess allow={can.useDocuments}>{el}</RequireAccess>

const router = createBrowserRouter([
  { path: '/login', element: <LoginPage /> },
  { path: '/accept-invitation', element: <AcceptInvitationPage /> },
  {
    element: <ProtectedRoute />,
    children: [{
      element: <AppShell />,
      children: [
        { index: true, element: <DashboardPage /> },
        { path: 'documents/received', element: docs(<DocumentsListPage mode="received" />) },
        { path: 'documents/sent', element: docs(<DocumentsListPage mode="sent" />) },
        { path: 'documents/new', element: <ComposePage /> },
        { path: 'documents/:id', element: docs(<DocumentPage />) },
        { path: 'employees', element: <EmployeesPage /> },
        { path: 'employees/:id', element: <EmployeePage /> },
        { path: 'structure', element: <StructurePage /> },
        { path: 'audit', element: <AuditPage /> },
        { path: 'profile', element: <ProfilePage /> },
        { path: '*', element: <NotFoundPage /> },
      ],
    }],
  },
])

export default function App() {
  return <RouterProvider router={router} />
}
