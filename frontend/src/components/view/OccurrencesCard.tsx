import type { AppealDto, DocumentInterventionDto, DocumentResponse } from '../../types';
import { formatDate } from '../../utils/dates';
import { appealStatusBadge } from '../../utils/appealStatus';
import { FieldCell } from './FieldCell';
import { SectionCard } from './SectionCard';
import { buildOccurrenceLines, occurrenceLine } from './viewFormat';

/**
 * بطاقة «وقوعات الملف» مجزأة إلى أربعة أجزاء:
 * 1) «الشطوبات»: شطب الملف وتجديده فقط، مع تاريخ الشطب التراثي عند غياب الوقوعات.
 * 2) «تغييرات الحالة»: وقوعات إجراءات الحالة (تريث/تسوية/تنفيذ جبري/تراجع).
 * 3) «التغييرات التي وقعت على الجهة العامة»: سرد وقوعات «تغيير جهة» الآلية
 *    بسردها النصي الحر (مرآة القسم الخاص في نافذة الوقوعات).
 * 4) «الاستئنافات»: كل استئناف وقع على الملف بسطر «استئناف قرار رئيس التنفيذ…»
 *    وبجانبه شارة حالته (منظور حمراء / محسوم خضراء / مشطوب رمادية)، والضغط عليه يفتح
 *    نافذة كافة تفاصيل الاستئناف بما فيها قرار الحسم.
 */
export function OccurrencesCard({
  doc,
  appeals = [],
  appealsLoadFailed = false,
  appealsLoading = false,
  onOpen,
  onOpenAppeal,
  onOpenIntervention,
}: {
  doc: DocumentResponse;
  appeals?: AppealDto[];
  /** فشل جلب الاستئنافات: يمنع ادعاء «لا توجد استئنافات» تحت شريط الخطأ. */
  appealsLoadFailed?: boolean;
  /** جلب الاستئنافات جارٍ: يمنع ادعاء الفراغ قبل وصول الرد. */
  appealsLoading?: boolean;
  onOpen: () => void;
  onOpenAppeal: (appeal: AppealDto) => void;
  onOpenIntervention?: (intervention: DocumentInterventionDto) => void;
}) {
  const occurrences = doc.occurrences ?? [];
  const interventionOccurrences = occurrences.filter((o) => o.occurrenceType === 'intervention');
  const nonEntityOccurrences = occurrences.filter(
    (o) => o.occurrenceType !== 'entity-change' && o.occurrenceType !== 'intervention',
  );
  const struckRenewalOccurrences = nonEntityOccurrences.filter(
    (o) => o.occurrenceType === 'struck-off' || o.occurrenceType === 'renewal',
  );
  const statusChangeOccurrences = nonEntityOccurrences.filter(
    (o) => !struckRenewalOccurrences.includes(o),
  );
  const entityChangeOccurrences = occurrences.filter((o) => o.occurrenceType === 'entity-change');
  const struckRenewalLines = buildOccurrenceLines(struckRenewalOccurrences);
  const statusChangeLines = buildOccurrenceLines(statusChangeOccurrences);
  const entityChangeLines = buildOccurrenceLines(entityChangeOccurrences);
  const legacyStruckOffDate = occurrences.length === 0 ? doc.struckOffDate : undefined;
  const hasStruckPart = struckRenewalOccurrences.length > 0 || Boolean(legacyStruckOffDate);
  const hasStatusPart = statusChangeOccurrences.length > 0;

  if (
    !hasStruckPart &&
    !hasStatusPart &&
    interventionOccurrences.length === 0 &&
    entityChangeOccurrences.length === 0 &&
    appeals.length === 0
  )
    return null;

  return (
    <SectionCard title="وقوعات الملف">
      <div className="space-y-4">
        {/* الجزء الأول: الشطوبات (الشطب والتجديد فقط) */}
        <section aria-label="الشطوبات" className="space-y-2">
          <h4 className="text-sm font-bold text-gray-600">الشطوبات</h4>
          {struckRenewalOccurrences.length > 0 ? (
            <ul className="text-gray-800 text-sm space-y-1.5">
              {struckRenewalLines.map((line, i) => (
                <li key={i}>{line}</li>
              ))}
            </ul>
          ) : legacyStruckOffDate ? (
            <FieldCell label="تاريخ الشطب" value={formatDate(legacyStruckOffDate)} showEmpty />
          ) : (
            <p className="text-gray-500 text-sm">لا توجد شطوبات.</p>
          )}
        </section>

        {/* الجزء الثاني: تغييرات الحالة */}
        {hasStatusPart && (
          <section aria-label="تغييرات الحالة" className="space-y-2">
            <h4 className="text-sm font-bold text-gray-600">تغييرات الحالة</h4>
            <ul className="text-gray-800 text-sm space-y-1.5">
              {statusChangeLines.map((line, i) => (
                <li key={i}>{line}</li>
              ))}
            </ul>
          </section>
        )}

        {/* الجزء الثالث: طلبات التدخل (بنفسجي + نافذة التفاصيل عند النقر) */}
        {interventionOccurrences.length > 0 && (
          <section aria-label="طلبات التدخل" className="space-y-2">
            <h4 className="text-sm font-bold text-purple-700">طلبات التدخل</h4>
            <ul className="space-y-1.5">
              {interventionOccurrences.map((occurrence) => {
                const intervention = (doc.interventions ?? []).find(
                  (i) => i.id === occurrence.interventionId,
                );
                return (
                  <li key={occurrence.id}>
                    <button
                      type="button"
                      onClick={() => intervention && onOpenIntervention?.(intervention)}
                      disabled={!intervention || !onOpenIntervention}
                      aria-label={`عرض تفاصيل طلب التدخل: ${occurrenceLine(occurrence)}`}
                      className="w-full text-right text-sm text-purple-700 hover:text-purple-900 hover:underline min-h-11 rounded focus:outline-none focus-visible:ring-2 focus-visible:ring-purple-500 disabled:cursor-default disabled:no-underline"
                    >
                      {occurrenceLine(occurrence)}
                    </button>
                  </li>
                );
              })}
            </ul>
          </section>
        )}

        {/* الجزء الرابع: التغييرات التي وقعت على الجهة العامة (مرآة النافذة) */}        {entityChangeOccurrences.length > 0 && (
          <section aria-label="التغييرات التي وقعت على الجهة العامة" className="space-y-2">
            <h4 className="text-sm font-bold text-gray-600">التغييرات التي وقعت على الجهة العامة</h4>
            <ul className="text-gray-800 text-sm space-y-1.5">
              {entityChangeLines.map((line, i) => (
                <li key={i}>{line}</li>
              ))}
            </ul>
          </section>
        )}

        {/* الجزء الخامس: الاستئنافات */}
        <section aria-label="الاستئنافات" className="space-y-2">
          <h4 className="text-sm font-bold text-gray-600">الاستئنافات</h4>
          {appeals.length > 0 ? (
            <ul className="space-y-2">
              {appeals.map((appeal) => {
                const badge = appealStatusBadge(appeal.status);
                const date = formatDate(appeal.appealedDecisionDate, 'غير محدد');
                return (
                  <li key={appeal.id}>
                    <button
                      type="button"
                      onClick={() => onOpenAppeal(appeal)}
                      aria-label={`عرض تفاصيل استئناف قرار رئيس التنفيذ المؤرخ في ${date}`}
                      className="w-full flex items-center justify-between gap-3 rounded-lg border border-gray-200 hover:bg-gray-50 px-3 py-2 min-h-11 text-right focus:outline-none focus:ring-2 focus:ring-emerald-500"
                    >
                      <span className="text-gray-800 text-sm min-w-0">
                        استئناف قرار رئيس التنفيذ في ({appeal.court ?? '—'}) المؤرخ في {date}
                      </span>
                      <span className={`shrink-0 rounded-full px-2.5 py-1 text-xs ${badge.cls}`}>
                        {badge.text}
                      </span>
                    </button>
                  </li>
                );
              })}
            </ul>
          ) : appealsLoading ? (
            <p className="text-gray-500 text-sm motion-safe:animate-pulse">جارِ تحميل الاستئنافات…</p>
          ) : appealsLoadFailed ? (
            <p className="text-amber-800 text-sm">تعذر تحميل الاستئنافات — أعد المحاولة من أعلى القسم.</p>
          ) : (
            <p className="text-gray-500 text-sm">لا توجد استئنافات.</p>
          )}
        </section>

        {occurrences.length > 0 && (
          <button
            type="button"
            onClick={onOpen}
            aria-label="عرض تفاصيل وقوعات الملف"
            className="block w-full rounded text-right min-h-11 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
          >
            <span className="text-emerald-800 text-xs font-medium hover:underline">
              عرض التفاصيل ({occurrences.length})
            </span>
          </button>
        )}
      </div>
    </SectionCard>
  );
}
