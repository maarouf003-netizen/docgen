import { useEffect, useState } from 'react';
import type {
  AppealsStatsDto,
  ManagerStatsDto,
  MonthlyStatDto,
  StatsPeriod,
} from '../../types';
import {
  formatUpdatedTime,
  periodOptions,
  selectionValue,
} from './dashboardFormat';
import type { PeriodSelection } from './dashboardTypes';
import { StatsCards } from './StatsCards';
import { PeriodScopeGroup, PeriodSelect } from './StatsPeriodControls';
import { StatsTrendChart, type StatsTrendProps } from './StatsTrendChart';

/**
 * قسم الإحصائيات للمحامي (بروابط تعمّق واستئنافات) ولرئيس القسم/الشعبة
 * (بلا روابط تعمّق، والاستئنافات تظهر إن أعادها الخادم) — يستخدم بطاقات
 * «إحصائية نهاية الفترة» و«حركة الملفات» الجديدة. الرسم الزمني يُمرر للرؤساء
 * فقط (نقطة `/stats/trend` متاحة للمدير/الرئيس وليس للمحامي).
 */
export function LawyerStatsSection({
  period,
  onPeriodChange,
  availablePeriods,
  selection,
  onSelectionChange,
  stats,
  prevStats,
  appealsStats,
  error,
  showDrillLinks = true,
  sectionLabel = 'إحصائيات المحامي',
  sectionId = 'lawyer-stats',
  trend = null,
}: {
  period: StatsPeriod;
  onPeriodChange: (p: StatsPeriod) => void;
  availablePeriods: MonthlyStatDto[];
  selection: PeriodSelection | null;
  onSelectionChange: (s: PeriodSelection) => void;
  stats: ManagerStatsDto | null;
  prevStats: ManagerStatsDto | null;
  appealsStats: AppealsStatsDto | null;
  error: string;
  showDrillLinks?: boolean;
  sectionLabel?: string;
  sectionId?: string;
  trend?: StatsTrendProps | null;
}) {
  const [noteOpen, setNoteOpen] = useState(false);
  const [updatedAt, setUpdatedAt] = useState<Date | null>(null);

  useEffect(() => {
    if (stats) setUpdatedAt(new Date());
  }, [stats]);

  // فشل التحميل الأول (بلا أرقام) يحجب القسم؛ وفشل إعادة جلب بعد نجاح سابق يُبقي
  // آخر أرقام صحيحة ويُنبَّه عنه بشريط غير حاجب (لا إسقاط بيانات ولا صفر كاذب).
  if (error && !stats) return <div className="text-danger-600" role="alert">{error}</div>;
  if (!stats) return <div className="text-gray-500">جارِ التحميل...</div>;

  const options = periodOptions(availablePeriods, period);
  const selectedValue = selectionValue(selection);

  const fallbackCount = stats.periodDateFallbackCount ?? 0;
  const receiptCount = stats.periodDateFromReceiptCount ?? 0;

  return (
    <section aria-label={sectionLabel} id={sectionId} className="scroll-mt-4 min-w-0">
      {error ? (
        <p
          role="status"
          className="mb-4 rounded-lg border border-warning-200 bg-warning-50 px-3 py-2 text-sm text-warning-800"
        >
          {error} — تُعرض آخر أرقام ناجحة.
        </p>
      ) : null}
      <div className="sticky top-0 z-10 bg-gray-100/95 backdrop-blur py-2 mb-4 min-w-0">
        <div className="flex flex-col sm:flex-row gap-3 sm:items-center sm:justify-between">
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
          </div>
        </div>
      </div>

      {fallbackCount > 0 || receiptCount > 0 ? (
        <div className="mb-4">
          <button
            type="button"
            onClick={() => setNoteOpen((v) => !v)}
            aria-expanded={noteOpen}
            className="min-h-11 text-xs text-warning-800 bg-warning-50 border border-warning-200 rounded-lg px-3 hover:bg-warning-100 focus-visible:ring-2 focus-visible:ring-warning-500 font-medium"
          >
            {noteOpen ? 'إخفاء ملاحظة مصدر التواريخ' : 'ملاحظة حول مصدر تواريخ الفترة…'}
          </button>
          {noteOpen ? (
            <div className="mt-2 space-y-2 text-xs text-warning-700 bg-warning-50 border border-warning-200 rounded-lg px-3 py-2">
              {fallbackCount > 0 ? (
                <p>
                  تشمل هذه الفترة{' '}
                  <span className="font-bold tabular-nums" dir="ltr">
                    ({fallbackCount})
                  </span>{' '}
                  ملفًا حُسبت بتاريخ إدخالها لغياب تاريخ قيدها أو تعذّر تحليله
                </p>
              ) : null}
              {receiptCount > 0 ? (
                <p>
                  وتشمل أيضًا{' '}
                  <span className="font-bold tabular-nums" dir="ltr">
                    ({receiptCount})
                  </span>{' '}
                  ملفًا لجهات «منفذ عليها» أو «عرض وايداع» حُسبت بتاريخ إدخالها لغياب تاريخ ورود الإخطار
                </p>
              ) : null}
            </div>
          ) : null}
        </div>
      ) : null}

      <StatsCards
        stats={stats}
        prevStats={prevStats}
        showDrillLinks={showDrillLinks}
        appealsStats={appealsStats}
      />

      {trend ? (
        <div className="mt-4 sm:mt-5">
          <StatsTrendChart {...trend} />
        </div>
      ) : null}
    </section>
  );
}
