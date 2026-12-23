import { Fragment, lazy, Suspense } from 'react';
import { Navigate, Route, Routes, useLocation, useParams } from 'react-router-dom';
import { QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider } from './auth/AuthContext';
import { useAuth } from './auth/useAuth';
import { getHomeForRole } from './auth/roleHome';
import CurrentYearProvider from './components/CurrentYearProvider';
import ErrorBoundary from './components/ErrorBoundary';
import Layout from './components/Layout';
import InstallAppBanner from './components/InstallAppBanner';
import SessionExpiredGate from './components/SessionExpiredGate';
import LegacyRouteBanner from './components/LegacyRouteBanner';
import { queryClient } from './queryClient';

const Login = lazy(() => import('./pages/Login'));
const Dashboard = lazy(() => import('./pages/Dashboard'));
const AlertsPage = lazy(() => import('./pages/AlertsPage'));
const DocumentsList = lazy(() => import('./pages/DocumentsList'));
const AppealsList = lazy(() => import('./pages/AppealsList'));
const AppealDetail = lazy(() => import('./pages/AppealDetail'));
const DeletedDocuments = lazy(() => import('./pages/DeletedDocuments'));
const StruckOffDocuments = lazy(() => import('./pages/StruckOffDocuments'));
const StrikeOffRemindersPage = lazy(() => import('./pages/StrikeOffRemindersPage'));
const ExecutedDocuments = lazy(() => import('./pages/ExecutedDocuments'));
const PrecautionaryDocuments = lazy(() => import('./pages/PrecautionaryDocuments'));
const ReferredToStartDocuments = lazy(() => import('./pages/ReferredToStartDocuments'));
const Rotation = lazy(() => import('./pages/Rotation'));
const DocumentForm = lazy(() => import('./pages/DocumentForm'));
const DocumentView = lazy(() => import('./pages/DocumentView'));
const FileCorrespondence = lazy(() => import('./pages/FileCorrespondence'));
const BranchLawyers = lazy(() => import('./pages/BranchLawyers'));
const DelegationRequests = lazy(() => import('./pages/DelegationRequests'));
const UsersManagement = lazy(() => import('./pages/UsersManagement'));
const BranchesManagement = lazy(() => import('./pages/BranchesManagement'));
const EntityRegistryReviewManagement = lazy(() => import('./pages/EntityRegistryReviewManagement'));
const EntityRegistryReview = lazy(() => import('./pages/EntityRegistryReview'));
const EntityDelegates = lazy(() => import('./pages/EntityDelegates'));
const PortalFiles = lazy(() => import('./pages/PortalFiles'));
const PortalStats = lazy(() => import('./pages/PortalStats'));
const PortalFileDetail = lazy(() => import('./pages/PortalFileDetail'));
const PortalFileCorrespondence = lazy(() => import('./pages/PortalFileCorrespondence'));
const AuditLogs = lazy(() => import('./pages/AuditLogs'));
const ChangePassword = lazy(() => import('./pages/ChangePassword'));
const AccountPage = lazy(() => import('./pages/AccountPage'));
const StatsPage = lazy(() => import('./pages/StatsPage'));
const CalendarPage = lazy(() => import('./pages/CalendarPage'));
const SuggestionsPage = lazy(() => import('./pages/SuggestionsPage'));
const ReviewsList = lazy(() => import('./pages/ReviewsList'));
const ReviewDetail = lazy(() => import('./pages/ReviewDetail'));
const CorrespondencesList = lazy(() => import('./pages/CorrespondencesList'));
const CorrespondenceDetail = lazy(() => import('./pages/CorrespondenceDetail'));
const ForumPage = lazy(() => import('./pages/ForumPage'));
const ExecutionCircuitsPage = lazy(() => import('./pages/ExecutionCircuitsPage'));
const PendingRegistrationsPage = lazy(() => import('./pages/PendingRegistrationsPage'));
const CircuitStatsPage = lazy(() => import('./pages/CircuitStatsPage'));

function PageLoader() {
  return <div className="min-h-screen flex items-center justify-center text-gray-500">جارِ التحميل...</div>;
}

/**
 * إعادة التركيب عند تبديل الهوية: صفحات الكيان المفرد (`/x/:id`) تُعاد تهيئتها
 * بالكامل عند الانتقال بين معرف وآخر، فلا تتسرب حالة الكيان السابق (ومنها
 * المبالغ) إلى الجديد — لا عرضًا أثناء التحميل ولا كتابةً عبر استجابة متأخرة.
 * النمط القياسي الموصى به من React لهذه الفئة من العيوب (key يعيد الضبط).
 */
function KeyedById({ children }: { children: React.ReactNode }) {
  const { id } = useParams();
  return <Fragment key={id ?? 'new'}>{children}</Fragment>;
}

function RequireAuth({ children }: { children: React.ReactNode }) {
  const { user, loading, authError, retryAuth } = useAuth();
  const location = useLocation();

  if (loading) return <div className="min-h-screen flex items-center justify-center text-gray-500">جارِ التحميل...</div>;
  // فشل مؤقت في فحص الجلسة ليس خروجًا: لافتة صريحة + إعادة محاولة بدل إعادة توجيه
  // تُوهم المستخدم بانتهاء جلسته وتُضيّع الصفحة الحالية.
  if (authError) return <AuthStartupError message={authError} onRetry={retryAuth} />;
  if (!user) return <Navigate to="/login" replace state={{ from: location }} />;
  return <>{children}</>;
}

function AuthStartupError({ message, onRetry }: { message: string; onRetry: () => void }) {
  return (
    <div className="min-h-screen flex items-center justify-center bg-slate-100 p-4">
      <div role="alert" className="w-full max-w-md min-w-0 rounded-2xl border border-danger-200 bg-white p-6 shadow-lg">
        <h1 className="text-lg font-bold text-gray-900 text-balance">تعذّر التحقق من الجلسة</h1>
        <p className="mt-2 text-sm leading-6 text-gray-700 break-words">{message}</p>
        <p className="mt-2 text-xs text-gray-500">
          لم تُسجَّل خروجك — هذه مشكلة اتصال مؤقتة. أعد المحاولة للمتابعة.
        </p>
        <button
          type="button"
          onClick={onRetry}
          className="mt-5 w-full min-h-11 rounded-lg bg-brand-800 px-4 text-sm font-medium text-white hover:bg-brand-700 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-600 focus-visible:ring-offset-2 touch-manipulation"
        >
          إعادة المحاولة
        </button>
      </div>
    </div>
  );
}

function RequireRole({
  allowed,
  children,
}: {
  allowed: (
    role: string | undefined,
    hasFullAccess: boolean,
    isHead: boolean,
    isSubHead?: boolean,
    isHeadOrSubHead?: boolean,
  ) => boolean;
  children: React.ReactNode;
}) {
  const { user, hasFullAccess, isHead, isSubHead, isHeadOrSubHead, loading } = useAuth();
  const location = useLocation();

  if (loading) return <div className="min-h-screen flex items-center justify-center text-gray-500">جارِ التحميل...</div>;
  if (!user || !allowed(user.role, hasFullAccess, isHead, isSubHead, isHeadOrSubHead))
    return <Navigate to={getHomeForRole(user?.role)} replace state={{ from: location }} />;
  return <>{children}</>;
}

/**
 * المسارات التشغيلية الداخلية: مسموحة للأدوار الداخلية صراحةً (قائمة
 * سماح مغلقة الفشل)، ومحجوبة عن مندوب الجهة الذي بوابته القرائية فقط —
 * الرفض يرتد به إلى وطنه عبر `getHomeForRole` (بوابته لا اللوحة).
 * `/change-password` يبقى خارجها (حق شخصي لكل الأدوار بما فيها المندوب).
 */
const allowInternal = (role: string | undefined) =>
  role === 'lawyer' || role === 'head' || role === 'subhead' || role === 'manager' || role === 'admin';

/**
 * مسار الجذر حسب الدور: مندوب الجهة لا يملك لوحة تحكم إطلاقًا فيُحوَّل
 * إلى بوابته القرائية قبل تحميل `Dashboard` (فلا تنطلق استعلاماتها
 * المرفوضة بـ403 ولا تظهر شاشتها) — بقية الأدوار ترى اللوحة.
 * يغطي هذا الزيارة المباشرة لـ`/` وارتدادات `RequireRole` معًا.
 */
function RootRoute() {
  const { user, loading } = useAuth();
  if (loading) return <PageLoader />;
  const home = getHomeForRole(user?.role);
  if (home !== '/') return <Navigate to={home} replace />;
  return <Dashboard />;
}

export default function App() {
  // إعادة ضبط حدّ الخطأ الجذري مع كل تنقل: خطأ صفحة واحدة لا يحبس التطبيق
  // على شاشة الخطأ عند الانتقال إلى مسار آخر (زر الرجوع/رابط خارجي/توجيه).
  const location = useLocation();
  return (
    <ErrorBoundary variant="screen" resetKeys={[location.pathname, location.search]}>
      <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <CurrentYearProvider>
        <Suspense fallback={<PageLoader />}>
          <Routes>
          <Route path="/login" element={<Login />} />
          <Route
            element={
              <RequireAuth>
                <Layout />
              </RequireAuth>
            }
          >
            <Route path="/" element={<RootRoute />} />
            <Route
              path="/documents"
              element={
                <RequireRole allowed={allowInternal}>
                  <DocumentsList />
                </RequireRole>
              }
            />
            <Route
              path="/reviews"
              element={
                <RequireRole allowed={allowInternal}>
                  <ReviewsList />
                </RequireRole>
              }
            />
            <Route
              path="/reviews/:id"
              element={
                <RequireRole allowed={allowInternal}>
                  <KeyedById><ReviewDetail /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/correspondence"
              element={
                <RequireRole allowed={allowInternal}>
                  <CorrespondencesList />
                </RequireRole>
              }
            />
            <Route
              path="/correspondence/:id"
              element={
                <RequireRole allowed={allowInternal}>
                  <KeyedById><CorrespondenceDetail /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/forum"
              element={
                <RequireRole allowed={allowInternal}>
                  <ForumPage />
                </RequireRole>
              }
            />
          <Route
            path="/appeals"
            element={
              <RequireRole allowed={allowInternal}>
                <AppealsList />
              </RequireRole>
            }
          />
            <Route
              path="/appeals/:id"
              element={
                <RequireRole allowed={allowInternal}>
                  <KeyedById><AppealDetail /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/documents/deleted"
              element={
                <RequireRole allowed={allowInternal}>
                  <DeletedDocuments />
                </RequireRole>
              }
            />
            <Route
              path="/documents/struck-off"
              element={
                <RequireRole allowed={allowInternal}>
                  <StruckOffDocuments />
                </RequireRole>
              }
            />
            <Route
              path="/documents/strike-off-reminders"
              element={
                <RequireRole allowed={(role) => role === 'lawyer'}>
                  <StrikeOffRemindersPage />
                </RequireRole>
              }
            />
            <Route
              path="/documents/executed"
              element={
                <RequireRole allowed={allowInternal}>
                  <ExecutedDocuments />
                </RequireRole>
              }
            />
            <Route
              path="/documents/precautionary"
              element={
                <RequireRole allowed={allowInternal}>
                  <PrecautionaryDocuments />
                </RequireRole>
              }
            />
            <Route
              path="/documents/referred-to-start"
              element={
                <RequireRole allowed={allowInternal}>
                  <ReferredToStartDocuments />
                </RequireRole>
              }
            />
            <Route
              path="/documents/rotate"
              element={
                <RequireRole allowed={(role) => role === 'lawyer'}>
                  <Rotation />
                </RequireRole>
              }
            />
            <Route
              path="/documents/new"
              element={
                <RequireRole allowed={allowInternal}>
                  <DocumentForm />
                </RequireRole>
              }
            />
            <Route
              path="/documents/:id"
              element={
                <RequireRole allowed={allowInternal}>
                  <KeyedById><DocumentView /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/documents/:id/edit"
              element={
                <RequireRole allowed={allowInternal}>
                  <KeyedById><DocumentForm /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/documents/:id/correspondence"
              element={
                <RequireRole allowed={allowInternal}>
                  <KeyedById><FileCorrespondence /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/branch-lawyers"
              element={
                <RequireRole allowed={(role, _full, _head, _sub, both) => Boolean(both) || role === 'admin'}>
                  <BranchLawyers />
                </RequireRole>
              }
            />
            <Route
              path="/delegations/requests"
              element={
                <RequireRole allowed={(_role, _full, _head, _sub, both) => Boolean(both)}>
                  <DelegationRequests />
                </RequireRole>
              }
            />
            <Route
              path="/execution-circuits"
              element={
                <RequireRole allowed={(_role, _full, _head, _sub, both) => Boolean(both)}>
                  <ExecutionCircuitsPage />
                </RequireRole>
              }
            />
            <Route
              path="/alerts"
              element={
                <RequireRole allowed={allowInternal}>
                  <AlertsPage />
                </RequireRole>
              }
            />
            <Route
              path="/pending-registrations"
              element={
                <RequireRole allowed={(role) => role === 'lawyer'}>
                  <PendingRegistrationsPage />
                </RequireRole>
              }
            />
            <Route
              path="/circuit-stats"
              element={
                <RequireRole allowed={(_role, hasFullAccess, _head, _sub, both) => hasFullAccess || Boolean(both)}>
                  <CircuitStatsPage />
                </RequireRole>
              }
            />
            <Route
              path="/users/manage"
              element={
                <RequireRole allowed={(role) => role === 'admin' || role === 'manager'}>
                  <UsersManagement />
                </RequireRole>
              }
            />
            <Route
              path="/branches/manage"
              element={
                <RequireRole allowed={(role) => role === 'admin' || role === 'manager'}>
                  <BranchesManagement />
                </RequireRole>
              }
            />
            <Route
              path="/entities/registry"
              element={
                <RequireRole allowed={(_role, hasFullAccess) => hasFullAccess}>
                  <LegacyRouteBanner
                    to="/entities/review-management?tab=add"
                    message="هذا الرابط القديم لسجل الجهات لم يعد معتمدًا — انتقل إلى «إدارة سجل الجهات»"
                  />
                </RequireRole>
              }
            />
            <Route
              path="/entities/review-management"
              element={
                <RequireRole allowed={(_role, hasFullAccess) => hasFullAccess}>
                  <EntityRegistryReviewManagement />
                </RequireRole>
              }
            />
            <Route
              path="/entities/review"
              element={
                <RequireRole allowed={(_role, hasFullAccess, _head, _sub, both) => hasFullAccess || Boolean(both)}>
                  <EntityRegistryReview />
                </RequireRole>
              }
            />
            <Route
              path="/portal"
              element={
                <RequireRole allowed={(role) => role === 'entitymanager'}>
                  <Navigate to="/portal/stats" replace />
                </RequireRole>
              }
            />
            <Route
              path="/portal/stats"
              element={
                <RequireRole allowed={(role) => role === 'entitymanager'}>
                  <PortalStats />
                </RequireRole>
              }
            />
            <Route
              path="/portal/files"
              element={
                <RequireRole allowed={(role) => role === 'entitymanager'}>
                  <PortalFiles />
                </RequireRole>
              }
            />
            <Route
              path="/portal/files/:id"
              element={
                <RequireRole allowed={(role) => role === 'entitymanager'}>
                  <KeyedById><PortalFileDetail /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/portal/files/:id/correspondence"
              element={
                <RequireRole allowed={(role) => role === 'entitymanager'}>
                  <KeyedById><PortalFileCorrespondence /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/portal/correspondence"
              element={
                <RequireRole allowed={(role) => role === 'entitymanager'}>
                  <CorrespondencesList portal />
                </RequireRole>
              }
            />
            <Route
              path="/portal/correspondence/:id"
              element={
                <RequireRole allowed={(role) => role === 'entitymanager'}>
                  <KeyedById><CorrespondenceDetail portal /></KeyedById>
                </RequireRole>
              }
            />
            <Route
              path="/delegates"
              element={
                <RequireRole allowed={(_role, hasFullAccess, _head, _sub, both) => hasFullAccess || Boolean(both)}>
                  <EntityDelegates />
                </RequireRole>
              }
            />
            <Route
              path="/audit-logs"
              element={
                <RequireRole allowed={(_role, hasFullAccess, isHead, isSubHead) => hasFullAccess || isHead || isSubHead === true /* النطاق الدائري للشعبة (§2.23) مطبَّق خلفيًا عبر ownerSectionId — F6 */}>
                  <AuditLogs />
                </RequireRole>
              }
            />
            <Route
              path="/entity-change-log"
              element={
                <RequireRole allowed={(_role, hasFullAccess) => hasFullAccess}>
                  <LegacyRouteBanner
                    to="/entities/review-management?tab=log"
                    message="هذا الرابط القديم لسجل تغييرات الجهات لم يعد معتمدًا — انتقل إلى «سجل تغييرات الجهات»"
                  />
                </RequireRole>
              }
            />
            <Route path="/change-password" element={<ChangePassword />} />
            <Route
              path="/account"
              element={
                <RequireRole allowed={allowInternal}>
                  <AccountPage />
                </RequireRole>
              }
            />
            <Route
              path="/stats"
              element={
                <RequireRole allowed={allowInternal}>
                  <StatsPage />
                </RequireRole>
              }
            />
            <Route
              path="/calendar"
              element={
                <RequireRole allowed={(role) => role === 'lawyer'}>
                  <CalendarPage />
                </RequireRole>
              }
            />
            <Route
              path="/suggestions"
              element={
                <RequireRole allowed={(role) => role === 'admin' || role === 'manager'}>
                  <SuggestionsPage />
                </RequireRole>
              }
            />
          </Route>
          <Route path="*" element={<Navigate to="/" replace />} />
          </Routes>
        </Suspense>
        <InstallAppBanner />
        <SessionExpiredGate />
        </CurrentYearProvider>
      </AuthProvider>
      </QueryClientProvider>
    </ErrorBoundary>
  );
}
