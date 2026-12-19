import { formatNumber } from './dashboardFormat';

/**
 * شارة «تقديري» لجودة البيانات (خطة §2.6): تظهر عند `approximatePeriod`
 * وتعرض دائمًا `approximateStateCount` (لو كان > 0) بلا إخفاء ولا صفر كاذب.
 */
export function ApproximateBadge({
  approximatePeriod,
  approximateStateCount = 0,
}: {
  approximatePeriod: boolean;
  approximateStateCount?: number | null;
}) {
  if (!approximatePeriod) return null;
  const count = Number(approximateStateCount ?? 0);
  return (
    <div className="inline-flex flex-wrap items-center gap-2 min-w-0" role="note" aria-label="جودة البيانات">
      <span className="inline-flex items-center rounded-full border border-warning-300 bg-warning-50 px-2.5 py-0.5 text-xs font-semibold text-warning-800">
        تقديري
      </span>
      <span className="text-xs text-warning-800 break-words">
        {count > 0 ? (
          <>
            عدد الملفات المحسوبة تقديريًا:{' '}
            <span className="font-bold tabular-nums" dir="ltr">
              {formatNumber(count)}
            </span>
          </>
        ) : (
          'تشمل الفترة بيانات تقديرية (قبل تاريخ التفعيل)'
        )}
      </span>
    </div>
  );
}
