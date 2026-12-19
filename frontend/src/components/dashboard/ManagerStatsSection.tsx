import { useEffect, useState } from 'react';
import type {
  AppealsStatsDto,
  BranchDto,
  ManagerLawyerMetric,
  ManagerLawyerStatDto,
  ManagerStatsDto,
  MonthlyStatDto,
  StatsPeriod,
} from '../../types';
import {
  formatUpdatedTime,
  periodLabel,
  periodOptions,
  selectionValue,
} from './dashboardFormat';
import type { PeriodSelection } from './dashboardTypes';
import { LawyersTable } from './LawyersTable';
import { StatsCards } from './StatsCards';
import { PeriodScopeGroup, PeriodSelect } from './StatsPeriodControls';
import { StatsTrendChart, type StatsTrendProps } from './StatsTrendChart';

export function ManagerStatsSection({
  period,
  onPeriodChange,
  availablePeriods,
  selection,
  onSelectionChange,
  branches,
  branchId,
  onBranchChange,
  showBranchSelect = true,
  showLawyerTable = true,
  stats,
  prevStats = null,
  lawyers,
  lawyersError = '',
  lawyersLoading = false,
  lawyersMetric = 'all',
  onLawyersMetricChange,
  error,
  appealsStats = null,
  trend = null,
}: {
  period: StatsPeriod;
  onPeriodChange: (p: StatsPeriod) => void;
  availablePeriods: MonthlyStatDto[];
  selection: PeriodSelection | null;
  onSelectionChange: (s: PeriodSelection) => void;
  branches: BranchDto[];
  branchId: number | null;
  onBranchChange: (id: number | null) => void;
  showBranchSelect?: boolean;
  showLawyerTable?: boolean;
  stats: ManagerStatsDto | null;
  /** إحصائيات الفترة السابقة للدلتا — تُمرر من اللوحة (تُخفى الدلتا عند `null`). */
  prevStats?: ManagerStatsDto | null;
  lawyers: ManagerLawyerStatDto[];
  /** خطأ جلب جدول المحامين — يُعرض بدل «لا يوجد محامون». */
  lawyersError?: string;
  lawyersLoading?: boolean;
  lawyersMetric?: ManagerLawyerMetric;
  onLawyersMetricChange?: (metric: ManagerLawyerMetric) => void;
  error: string;
  /** بطاقة «الاستئنافات» — تُمرر `null` لإخفائها. */
  appealsStats?: AppealsStatsDto | null;
  /** الرسم الزمني (يُمرر للمدير/الرئيس فقط لأن نقطة `/stats/trend` لهم). */
  trend?: StatsTrendProps | null;
}) {
  const [updatedAt, setUpdatedAt] = useState<Date | null>(null);
  useEffect(() => {
    if (stats) setUpdatedAt(new Date());
  }, [stats]);

  // فشل التحميل الأول يحجب القسم؛ وفشل إعادة جلب بعد نجاح سابق يُبقي آخر أرقام
  // صحيحة مع تنبيه غير حاجب (قاعدة «لا إسقاط لآخر بيانات ناجحة»).
  if (error && !stats) return <div className="text-danger-600" role="alert">{error}</div>;
  if (!stats) return <div className="text-gray-500">جارِ التحميل...</div>;

  const options = periodOptions(availablePeriods, period);
  const selectedValue = selectionValue(selection);

  return (
    <>
      {error ? (
        <p
          role="status"
          className="mb-4 rounded-lg border border-warning-200 bg-warning-50 px-3 py-2 text-sm text-warning-800"
        >
          {error} — تُعرض آخر أرقام ناجحة.
        </p>
      ) : null}

      <div className="sticky top-0 z-10 bg-gray-100/95 backdrop-blur py-2 mb-4 min-w-0">
        <div className="flex flex-col lg:flex-row gap-3 lg:items-center lg:justify-between">
          <PeriodScopeGroup period={period} onPeriodChange={onPeriodChange} />

          <div className="flex flex-wrap items-center gap-x-3 gap-y-2 min-w-0">
            {updatedAt ? (
              <span className="text-xs text-gray-600 tabular-nums">
                حُدّث الآن {formatUpdatedTime(updatedAt)}
              </span>
            ) : null}
            <PeriodSelect
              options={options}
              selectedValue={selectedValue}
              onSelectionChange={onSelectionChange}
            />

            {showBranchSelect ? (
              <label className="flex items-center gap-2 text-sm text-gray-600">
                الفرع
                <select
                  name="branchId"
                  value={branchId ?? ''}
                  onChange={(e) => onBranchChange(e.target.value ? Number(e.target.value) : null)}
                  className="min-h-11 max-w-[14rem] rounded-xl border border-gray-200 bg-white px-3 text-sm focus-visible:ring-2 focus-visible:ring-brand-600"
                >
                  <option value="">كل الفروع</option>
                  {branches.map((b) => (
                    <option key={b.id} value={b.id}>
                      {b.name}
                    </option>
                  ))}
                </select>
              </label>
            ) : null}
          </div>
        </div>
      </div>

      <p className="text-sm text-gray-500 mb-4">
        عرض الفترة: <span className="font-medium text-gray-800">{periodLabel(stats)}</span>
      </p>

      {(stats.periodDateFallbackCount ?? 0) > 0 ? (
        <p className="text-xs text-warning-700 bg-warning-50 border border-warning-200 rounded-lg px-3 py-2 mb-4">
          تشمل هذه الفترة{' '}
          <span className="font-bold tabular-nums" dir="ltr">
            ({stats.periodDateFallbackCount})
          </span>{' '}
          ملفًا حُسبت بتاريخ إدخالها لغياب تاريخ قيدها أو تعذّر تحليله
        </p>
      ) : null}

      {(stats.periodDateFromReceiptCount ?? 0) > 0 ? (
        <p className="text-xs text-warning-700 bg-warning-50 border border-warning-200 rounded-lg px-3 py-2 mb-4">
          وتشمل أيضًا{' '}
          <span className="font-bold tabular-nums" dir="ltr">
            ({stats.periodDateFromReceiptCount})
          </span>{' '}
          ملفًا لجهات «منفذ عليها» أو «عرض وايداع» حُسبت بتاريخ إدخالها لغياب تاريخ ورود الإخطار
        </p>
      ) : null}

      <StatsCards
        stats={stats}
        prevStats={prevStats}
        showDrillLinks={false}
        appealsStats={appealsStats}
      />

      {trend ? (
        <div className="mt-4 sm:mt-5">
          <StatsTrendChart {...trend} />
        </div>
      ) : null}

      <div className="mt-4 sm:mt-5">
        <LawyersTable
          showTable={showLawyerTable}
          branchId={branchId}
          lawyers={lawyers}
          error={lawyersError}
          loading={lawyersLoading}
          metric={lawyersMetric}
          onMetricChange={onLawyersMetricChange}
        />
      </div>
    </>
  );
}
