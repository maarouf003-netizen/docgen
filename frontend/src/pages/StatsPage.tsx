import { useEffect, useMemo, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { isHeadOrSubHeadRole } from '../auth/roles';
import { LawyerStatsSection } from '../components/dashboard/LawyerStatsSection';
import { ManagerStatsSection } from '../components/dashboard/ManagerStatsSection';
import { LawyersTable } from '../components/dashboard/LawyersTable';
import { mostRecentSelection, previousSelection } from '../components/dashboard/dashboardFormat';
import type { PeriodSelection } from '../components/dashboard/dashboardTypes';
import type {
  BranchDto,
  ManagerLawyerMetric,
  ManagerLawyerStatDto,
  ManagerStatsDto,
  MonthPointDto,
  MonthlyStatDto,
  StatsPeriod,
  StatsTrendMetric,
} from '../types';

/** هويات ثابتة للقوائم قبل وصول البيانات (تُبقي تبعيات التأثير/الذاكرة مستقرة). */
const EMPTY_PERIODS: MonthlyStatDto[] = [];
const EMPTY_BRANCHES: BranchDto[] = [];

/**
 * صفحة الإحصائيات (`/stats`) حسب الدور:
 * - المحامي: إحصائياته الشخصية (`/stats/me`) بروابط التعمّق.
 * - رئيس القسم/الشعبة: إحصائيات نطاقه (`/stats/manager` — النطاق إجباري خلفيًا:
 *   القسم لدوائره، والشعبة لدوائرها — قرار §2.27)
 *   بلا روابط تعمّق، مع جدول محامي النطاق (وبطاقة الاستئنافات تظهر إن أعادها الخادم).
 * - المدير/مشرف النظام: إحصائيات عامة (`/stats/manager` مع مرشح فرع اختياري)
 *   عبر `ManagerStatsSection` — تُفتح من بطاقة «الإحصائيات» في اللوحة
 *   (مثل المحامي ورئيس القسم، لا عرض مباشر في اللوحة).
 */
export default function StatsPage() {
  const { user } = useAuth();
  const userReady = Boolean(user);
  const isHeadOrSubHead = isHeadOrSubHeadRole(user?.role);
  const isManager = user?.role === 'manager' || user?.role === 'admin';
  const isSubHead = user?.role === 'subhead';
  const [period, setPeriod] = useState<StatsPeriod>('yearly');
  const [selection, setSelection] = useState<PeriodSelection | null>(null);
  const [branchId, setBranchId] = useState<number | null>(null);
  const [lawyersMetric, setLawyersMetric] = useState<ManagerLawyerMetric>('all');
  const [trendMetric, setTrendMetric] = useState<StatsTrendMetric>('registered');
  // رئيس بلا فرع (ورئيس شعبة برمز بلا شعبة): حالة محرّمة تُرفض عند الدخول أصلًا — فإن وُجدت (دفاع عمقي)
  // لا تُطلق طلباته ويُخفى القسم، فتبقى رسالة تعيين الفرع الوحيدة في الجدول أدناه.
  const headMissingBranch =
    isHeadOrSubHead && ((user?.branchId ?? null) == null || (isSubHead && (user?.sectionId ?? null) == null));

  // `P6-01g/14` — كل استعلام بمفتاح يحمل مرشّحه الفعلي: فرع المدير فقط (رئيس
  // القسم/الشعبة نطاقه إجباري خلفيًا بلا وسيط)، والفترة/السنة/الشهر/الربع.
  const effectiveBranchId = isManager ? branchId : null;
  const branchesQuery = useQuery({
    queryKey: ['branches'],
    enabled: userReady && isManager,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<BranchDto[]>('/branches', { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const branches = branchesQuery.data ?? EMPTY_BRANCHES;

  const availableQuery = useQuery({
    queryKey: ['stats', 'periods', effectiveBranchId],
    enabled: userReady && !headMissingBranch,
    // تبديل فرع المدير لا يفرّغ الفترات/الاختيار أثناء الجلب (لا «لا توجد فترات» كاذبة
    // ولا طلب بلا سنة): تُبقى قائمة الفرع السابق حتى تصل الجديدة.
    placeholderData: keepPreviousData,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<MonthlyStatDto[]>('/stats/periods', {
        signal,
        params: effectiveBranchId ? { branchId: effectiveBranchId } : undefined,
      });
      return Array.isArray(data) ? data : [];
    },
  });
  const available = availableQuery.data ?? EMPTY_PERIODS;

  // رئيس القسم/الشعبة يُحصر بنطاقه خلفيًا — لا وسيط `branchId` إطلاقًا.
  // المدير/المشرف: مرشح فرع اختياري (`branchId`) — بلا فرع تعني كل الفروع.
  // رئيس بلا فرع: لا إحصائيات له أصلًا — لا تُطلق طلباته، ويُخفى القسم
  // فتبقى رسالة تعيين الفرع الوحيدة في الجدول أدناه (بلا تكديس رسائل).
  const statsEndpoint = isHeadOrSubHead || isManager ? '/stats/manager' : '/stats/me';
  const noBranchMessage = 'لا يوجد فرع مرتبط بحسابك — تواصل مع المشرف لتعيين فرعك';
  const statsKey = [
    'stats',
    statsEndpoint,
    period,
    selection?.year ?? null,
    selection?.month ?? null,
    selection?.quarter ?? null,
    effectiveBranchId,
  ] as const;
  const statsQuery = useQuery({
    queryKey: statsKey,
    enabled: userReady && !headMissingBranch,
    // إبقاء أرقام الفترة السابقة أثناء جلب فترة جديدة (سلوك الخطّاف السابق نفسه).
    placeholderData: keepPreviousData,
    queryFn: async ({ signal }) => {
      const params: Record<string, unknown> = { period };
      if (selection) {
        params.year = selection.year;
        if (selection.month != null) params.month = selection.month;
        if (selection.quarter != null) params.quarter = selection.quarter;
      }
      if (effectiveBranchId) params.branchId = effectiveBranchId;
      const { data } = await api.get<ManagerStatsDto>(statsEndpoint, { params, signal });
      return data;
    },
  });

  const prevSelection = useMemo(() => previousSelection(selection, period), [selection, period]);
  const prevStatsQuery = useQuery({
    queryKey: [
      'stats',
      statsEndpoint,
      'previous',
      period,
      prevSelection?.year ?? null,
      prevSelection?.month ?? null,
      prevSelection?.quarter ?? null,
      effectiveBranchId,
    ],
    enabled: userReady && !headMissingBranch && prevSelection != null,
    // مؤشرات الدلتا تبقى معروضة أثناء تبديل الفترة بدل اختفائها.
    placeholderData: keepPreviousData,
    queryFn: async ({ signal }) => {
      if (!prevSelection) return null;
      const params: Record<string, unknown> = { period, year: prevSelection.year };
      if (prevSelection.month != null) params.month = prevSelection.month;
      if (prevSelection.quarter != null) params.quarter = prevSelection.quarter;
      if (effectiveBranchId) params.branchId = effectiveBranchId;
      const { data } = await api.get<ManagerStatsDto>(statsEndpoint, { params, signal });
      return data;
    },
  });

  // جدول محامي النطاق لرئيس القسم/الشعبة (نطاقه من الرمز — بلا وسائط)،
  // وللمدير/المشرف حسب الفرع المختار (بلا فرع: لا جلب — رسالة «اختر فرعًا»).
  const managerLawyersEnabled =
    userReady && !headMissingBranch && ((isHeadOrSubHead) || (isManager && branchId != null));
  const lawyersQuery = useQuery({
    queryKey: [
      'stats',
      'manager',
      'lawyers',
      period,
      selection?.year ?? null,
      selection?.month ?? null,
      selection?.quarter ?? null,
      effectiveBranchId,
      lawyersMetric,
    ],
    enabled: managerLawyersEnabled,
    queryFn: async ({ signal }) => {
      const params: Record<string, unknown> = { period, metric: lawyersMetric };
      if (selection) {
        params.year = selection.year;
        if (selection.month != null) params.month = selection.month;
        if (selection.quarter != null) params.quarter = selection.quarter;
      }
      if (effectiveBranchId) params.branchId = effectiveBranchId;
      const { data } = await api.get<ManagerLawyerStatDto[]>('/stats/manager/lawyers', {
        params,
        signal,
      });
      return Array.isArray(data) ? data : [];
    },
  });

  // الرسم الزمني: متاح للمدير/المشرف/رئيس القسم/رئيس الشعبة (نطاقه خلفيًا)،
  // ولا يُطلق للمحامي أصلًا لأن `/stats/trend` محصور بالإدارة/الرؤساء.
  const trendEnabled = userReady && !headMissingBranch && (isManager || isHeadOrSubHead);
  const trendYear = selection?.year ?? null;
  const trendQuery = useQuery({
    queryKey: ['stats', 'trend', trendMetric, trendYear, effectiveBranchId],
    enabled: trendEnabled && selection != null,
    queryFn: async ({ signal }) => {
      const params: Record<string, unknown> = { metric: trendMetric, year: trendYear };
      if (effectiveBranchId) params.branchId = effectiveBranchId;
      const { data } = await api.get<MonthPointDto[]>('/stats/trend', { params, signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const trendProps = trendEnabled
    ? {
        metric: trendMetric,
        onMetricChange: setTrendMetric,
        points: trendQuery.data ?? null,
        error: trendQuery.isError ? getApiErrorMessage(trendQuery.error) : '',
        loading: trendQuery.isPending,
        year: trendYear,
      }
    : null;

  const lawyers = lawyersQuery.data ?? [];
  const statsError = statsQuery.isError ? getApiErrorMessage(statsQuery.error) : '';
  const lawyersError = lawyersQuery.isError ? getApiErrorMessage(lawyersQuery.error) : '';
  const lawyersLoading = lawyersQuery.isPending;

  useEffect(() => {
    setSelection(mostRecentSelection(available, period));
  }, [available, period]);

  return (
    <div className="max-w-7xl mx-auto">
      <h2 className="text-xl sm:text-2xl font-bold text-gray-900 mb-6 text-balance">الإحصائيات</h2>
      {availableQuery.isError && (
        <p role="status" className="mb-4 rounded-lg border border-warning-200 bg-warning-50 px-3 py-2 text-sm text-warning-800">
          تعذّر تحميل قائمة الفترات — تُعرض الفترة الافتراضية فقط.
        </p>
      )}
      {isManager && branchesQuery.isError && (
        <p role="status" className="mb-4 rounded-lg border border-warning-200 bg-warning-50 px-3 py-2 text-sm text-warning-800">
          تعذّر تحميل قائمة الفروع — تُعرض الإحصاءات بلا مرشّح فرع.
        </p>
      )}
      {isManager ? (
        <ManagerStatsSection
          period={period}
          onPeriodChange={setPeriod}
          availablePeriods={available}
          selection={selection}
          onSelectionChange={setSelection}
          branches={branches}
          branchId={branchId}
          onBranchChange={setBranchId}
          stats={statsQuery.data ?? null}
          prevStats={prevStatsQuery.data ?? null}
          lawyers={lawyers}
          lawyersError={lawyersError}
          lawyersLoading={lawyersLoading}
          lawyersMetric={lawyersMetric}
          onLawyersMetricChange={setLawyersMetric}
          error={statsError}
          appealsStats={statsQuery.data?.appeals ?? null}
          trend={trendProps}
        />
      ) : (
        <>
          {headMissingBranch ? null : (
            <LawyerStatsSection
              period={period}
              onPeriodChange={setPeriod}
              availablePeriods={available}
              selection={selection}
              onSelectionChange={setSelection}
              stats={statsQuery.data ?? null}
              prevStats={prevStatsQuery.data ?? null}
              appealsStats={statsQuery.data?.appeals ?? null}
              error={statsError}
              showDrillLinks={!isHeadOrSubHead}
              sectionLabel={isHeadOrSubHead ? (isSubHead ? 'إحصائيات الشعبة' : 'إحصائيات القسم') : 'إحصائيات المحامي'}
              sectionId={isHeadOrSubHead ? 'branch-stats' : 'lawyer-stats'}
              trend={isHeadOrSubHead ? trendProps : null}
            />
          )}
          {isHeadOrSubHead ? (
            <div className="mt-3 sm:mt-4">
              <LawyersTable
                showTable
                branchId={headMissingBranch ? null : (user?.branchId ?? null)}
                lawyers={lawyers}
                error={lawyersError}
                loading={lawyersLoading}
                metric={lawyersMetric}
                onMetricChange={setLawyersMetric}
                noBranchMessage={noBranchMessage}
              />
            </div>
          ) : null}
        </>
      )}
    </div>
  );
}
