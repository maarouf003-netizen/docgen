import { useIsMobile } from '../../hooks/useMediaQuery';
import type { ManagerLawyerMetric, ManagerLawyerStatDto } from '../../types';
import { MANAGER_LAWYER_METRICS, formatNumber, managerLawyerMetricLabel } from './dashboardFormat';

/**
 * جدول «إحصائيات محامي الفرع» (خطة §2.5/§5.1): قائمة منسدلة للمقياس
 * (`all|circulating|draft|deferred|executed|appeals`)، عمود واحد لكل خيار
 * مختار (بلا أعمدة شهرية)، ويتحول إلى بطاقات على الجوال.
 */
export function LawyersTable({
  showTable,
  branchId,
  lawyers,
  error = '',
  loading = false,
  metric = 'all',
  onMetricChange,
  noBranchMessage = 'اختر فرعًا لعرض إحصائيات محامي الفرع',
}: {
  showTable: boolean;
  branchId: number | null;
  lawyers: ManagerLawyerStatDto[];
  /** خطأ جلب الجدول — يُعرض بدل العبارة المضللة «لا يوجد محامون». */
  error?: string;
  /** جلب جارٍ بلا صفوف محفوظة — لا تُعرض «لا يوجد محامون» كاذبة. */
  loading?: boolean;
  metric?: ManagerLawyerMetric;
  onMetricChange?: (metric: ManagerLawyerMetric) => void;
  /** رسالة غياب الفرع — للرئيس بلا فرع رسالة مختلفة (لا يملك منتقي فرع). */
  noBranchMessage?: string;
}) {
  const isMobile = useIsMobile();
  const metricLabel = managerLawyerMetricLabel(metric);
  // مجموع ملفات جدول المحامين المحسوبة بتاريخ إدخالها (وسم المصدر) — يُعرض معلنًا.
  // النقاط تُملأ لخيار `all` فقط؛ لبقية المقاييس المجموع صفر.
  const lawyerFallbackTotal = showTable
    ? lawyers.reduce(
        (sum, l) => sum + (l.points ?? []).reduce((s, p) => s + (p.fromCreatedAtCount ?? 0), 0),
        0,
      )
    : 0;

  if (showTable && branchId) {
    // فشل بلا صفوف محفوظة يحجب الجدول؛ وفشل إعادة جلب بصفوف موجودة يُبقيها ويعرض
    // تنبيهًا غير حاجب (لا إسقاط لآخر جدول ناجح بسبب فشل شبكة).
    if (error && lawyers.length === 0) {
      return (
        <p role="alert" className="text-sm text-danger-700 mb-6">
          {error}
        </p>
      );
    }
    return (
      <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5 min-w-0">
        <div className="flex flex-col sm:flex-row sm:items-center gap-3 sm:justify-between mb-4">
          <h3 className="font-bold text-gray-800 text-balance">إحصائيات محامي الفرع</h3>
          {onMetricChange ? (
            <label className="flex items-center gap-2 text-sm text-gray-600">
              المقياس
              <select
                name="lawyerMetric"
                value={metric}
                onChange={(e) => onMetricChange(e.target.value as ManagerLawyerMetric)}
                className="min-h-11 rounded-xl border border-gray-200 bg-white px-3 text-sm focus-visible:ring-2 focus-visible:ring-brand-600"
              >
                {MANAGER_LAWYER_METRICS.map((m) => (
                  <option key={m.key} value={m.key}>
                    {m.label}
                  </option>
                ))}
              </select>
            </label>
          ) : null}
        </div>
        {error ? (
          <p role="status" className="text-xs text-warning-800 bg-warning-50 border border-warning-200 rounded-lg px-2 py-1 mb-2">
            {error} — تُعرض آخر قائمة ناجحة.
          </p>
        ) : null}
        {loading && lawyers.length === 0 ? (
          <p className="text-gray-500 text-sm motion-safe:animate-pulse">جارِ تحميل الجدول…</p>
        ) : lawyers.length === 0 ? (
          <p className="text-gray-600 text-sm">لا يوجد محامون في هذا الفرع</p>
        ) : isMobile ? (
          <ul aria-label="إحصائيات المحامي (بطاقات)" className="space-y-2">
            {lawyers.map((l) => (
              <li
                key={l.lawyerId}
                className="flex items-center justify-between gap-3 rounded-xl border border-gray-100 bg-gray-50/70 px-3 py-2.5 min-w-0"
              >
                <div className="min-w-0">
                  <p className="font-medium text-gray-800 break-words">{l.lawyerName}</p>
                  <p className="text-[11px] text-gray-500">{metricLabel}</p>
                </div>
                <span className="shrink-0 text-lg font-bold text-gray-900 tabular-nums" dir="ltr">
                  {formatNumber(Number(l.totalCount ?? 0))}
                </span>
              </li>
            ))}
          </ul>
        ) : (
          <div className="overflow-x-auto">
            <table className="min-w-full text-sm">
              <thead>
                <tr className="text-gray-500 border-b border-gray-100">
                  <th className="text-right font-medium py-2.5 px-3">المحامي</th>
                  <th className="text-right font-medium py-2.5 px-3">{metricLabel}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {lawyers.map((l) => (
                  <tr key={l.lawyerId}>
                    <td className="py-2.5 px-3 font-medium text-gray-800 break-words">{l.lawyerName}</td>
                    <td className="py-2.5 px-3 text-gray-900 tabular-nums" dir="ltr">
                      {formatNumber(Number(l.totalCount ?? 0))}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {lawyerFallbackTotal > 0 ? (
          <p className="text-xs text-warning-700 mt-3">
            منها <span className="font-bold tabular-nums" dir="ltr">({formatNumber(lawyerFallbackTotal)})</span> محسوبة
            بتاريخ الإدخال لغياب تاريخ قيدها أو تعذّر تحليله
          </p>
        ) : null}
      </div>
    );
  }

  if (showTable) {
    return <p className="text-sm text-gray-600 mb-6">{noBranchMessage}</p>;
  }

  return null;
}
