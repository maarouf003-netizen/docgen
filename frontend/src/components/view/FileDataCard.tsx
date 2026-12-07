import { useCallback, useEffect, useRef, useState } from 'react';
import type { DocumentResponse } from '../../types';
import { formatDate } from '../../utils/dates';
import { isExecutedLike, isIntervener, isRestoration } from '../../utils/documentDisplay';
import { useFocusTrap } from '../../hooks/useFocusTrap';
import { FieldCell } from './FieldCell';
import { RowTriple } from './RowTriple';
import { SectionCard } from './SectionCard';
import { formatFileNumber, formatPaidAmounts } from './viewFormat';

/** حدّ «النص الطويل» التقريبي لموضوع التدخل — فوقه يُقتطع ويُفتح كاملًا في منبثقة. */
const SUBJECT_CLAMP_THRESHOLD = 120;

/**
 * نافذة «موضوع التدخل» الكامل: تُركَّب فقط عند الفتح، فتُثبَّت حلقة حصر التركيز على عنصر
 * موجود فعليًا. تنقل التركيز إلى زر الإغلاق عند الفتح وتُعيده للعنصر السابق عند الإغلاق،
 * وتُغلق بـ Escape أو بالنقر على الخلفية أو بأزرار الإغلاق.
 */
function InterventionSubjectDialog({ text, onClose }: { text: string; onClose: () => void }) {
  const dialogRef = useFocusTrap<HTMLDivElement>();
  const closeRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const previouslyFocused = document.activeElement as HTMLElement | null;
    closeRef.current?.focus();
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('keydown', onKey);
      previouslyFocused?.focus?.();
    };
  }, [onClose]);

  return (
    <div
      className="fixed inset-0 bg-black/50 z-50 flex items-end sm:items-center justify-center sm:p-4"
      dir="rtl"
      role="dialog"
      aria-modal="true"
      aria-label="موضوع التدخل — النص الكامل"
      onClick={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
    >
      <div
        ref={dialogRef}
        tabIndex={-1}
        className="bg-white w-full sm:max-w-2xl max-h-[90vh] rounded-t-2xl sm:rounded-xl shadow-xl flex flex-col overscroll-contain focus:outline-none"
      >
        <div className="flex items-start justify-between gap-3 px-4 sm:px-5 py-3 border-b border-gray-200 shrink-0">
          <h3 className="text-lg font-bold text-gray-800">موضوع التدخل</h3>
          <button
            ref={closeRef}
            type="button"
            onClick={onClose}
            className="text-gray-400 hover:text-gray-600 text-2xl leading-none px-2 min-h-11 min-w-11 rounded-lg focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
            aria-label="إغلاق"
          >
            ×
          </button>
        </div>
        <div className="px-4 sm:px-5 py-4 overflow-y-auto">
          <p className="text-sm text-gray-800 whitespace-pre-line break-words">{text}</p>
        </div>
        <div className="px-4 sm:px-5 py-3 border-t border-gray-200 flex justify-end shrink-0">
          <button
            type="button"
            onClick={onClose}
            className="w-full sm:w-auto border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 min-h-11"
          >
            إغلاق
          </button>
        </div>
      </div>
    </div>
  );
}

/**
 * حقل «موضوع التدخل»: نص حر متعدد الأسطر يمتد على كامل البطاقة (لا عمود ضيق)، ويُقتطع
 * لثلاثة أسطر عند الطول مع زر «عرض كامل» يفتح النص كاملًا في منبثقة. زر «عرض كامل» يظهر
 * فقط عندما يكون النص فعليًا طويلًا.
 */
function InterventionSubjectField({ value }: { value?: string | null }) {
  const [open, setOpen] = useState(false);
  const text = (value ?? '').trim();
  const needsExpand = text.length > SUBJECT_CLAMP_THRESHOLD || text.split('\n').length > 3;
  const close = useCallback(() => setOpen(false), []);

  return (
    <div className="rounded-lg bg-gray-50 px-3 py-2 min-w-0">
      <span className="block text-xs text-gray-500 mb-0.5">موضوع التدخل</span>
      {/* لا نضع `block` مع `line-clamp-3`: كليهما يضبط `display`، و`block` يلغي `-webkit-box`
          فيفشل الاقتطاع (تحقق تجريبي في متصفح). لذا `block` للنص القصير فقط. */}
      <span
        className={`text-sm text-gray-800 break-words whitespace-pre-line ${
          needsExpand ? 'line-clamp-3' : 'block'
        }`}
      >
        {text || '—'}
      </span>
      {needsExpand && (
        <button
          type="button"
          onClick={() => setOpen(true)}
          className="mt-1.5 inline-flex items-center min-h-11 text-xs font-medium text-emerald-700 hover:underline focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 rounded"
        >
          عرض كامل
        </button>
      )}
      {open && <InterventionSubjectDialog text={text} onClose={close} />}
    </div>
  );
}

/** بطاقة «بيانات الملف» الموحّدة: دائرة التنفيذ، الفرع/المحامي حسب الصلاحية، رقم الملف وأرقام الأساس، وحقول كل صفة. */
export function FileDataCard({
  doc,
  isLawyer,
  showBranch,
  showLawyer,
  canViewChanges,
  onOpenBaseNumbers,
  onOpenAssignments,
  onOpenChanges,
}: {
  doc: DocumentResponse;
  isLawyer: boolean;
  showBranch: boolean;
  showLawyer: boolean;
  /** سجل التعديلات أداة مراجعة داخلية: صاحب الملف ورئيس القسم والإدارة فقط. */
  canViewChanges: boolean;
  onOpenBaseNumbers: () => void;
  onOpenAssignments: () => void;
  onOpenChanges: () => void;
}) {
  const isExecuted = isExecutedLike(doc.generalEntitySide);
  const fileNumber = formatFileNumber(doc);
  const paidAmounts = isExecuted ? formatPaidAmounts(doc) : '';
  // الرقم القديم من وقوعّة الإحالة (إن وُجدت) — يُعرض بجانب الحالي بعد النقل.
  const lastReferral = (doc.occurrences ?? [])
    .filter((o) => o.occurrenceType === 'circuit-referred')
    .sort((a, b) => b.id - a.id)[0];

  const interactiveTile =
    'w-full flex items-center justify-between gap-3 text-right rounded-lg border border-gray-200 bg-gray-50 hover:bg-emerald-50 hover:border-emerald-200 px-3 py-2 min-h-11';

  return (
    <SectionCard title="بيانات الملف">
      <div className="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-3 gap-2.5 items-start">
        <FieldCell label="دائرة التنفيذ المختصة" value={doc.court} />
        {showBranch && <FieldCell label="فرع الملف" value={doc.branchName} />}
        {doc.needsRegistration && (
          <span className="self-center rounded-full bg-amber-50 border border-amber-200 text-amber-800 px-2 py-1 text-xs whitespace-nowrap">
            بانتظار إعادة القيد
          </span>
        )}
      </div>
      {lastReferral && (
        <p className="mt-1.5 text-xs text-gray-500 tabular-nums break-words">
          الرقم السابق قبل النقل: {lastReferral.fileNumber ?? '—'} {lastReferral.fileType ?? ''}{' '}
          {lastReferral.year ?? ''}
          {lastReferral.fromCircuitName || lastReferral.toCircuitName
            ? ` (من ${lastReferral.fromCircuitName ?? '—'} إلى ${lastReferral.toCircuitName ?? '—'})`
            : ''}
        </p>
      )}

      {showLawyer ? (
        <div className="mt-2.5">
          <button
            type="button"
            onClick={onOpenAssignments}
            aria-label="عرض سجل التعاقب على الملف"
            className={interactiveTile}
          >
            <span className="min-w-0">
              <span className="block text-xs text-gray-500">المحامي المختص</span>
              <span className="block font-medium text-emerald-800 text-sm truncate">
                {doc.lawyer || '—'}
              </span>
            </span>
            <span className="text-gray-400 text-sm shrink-0" aria-hidden="true">←</span>
          </button>
        </div>
      ) : (
        isLawyer &&
        doc.referredFromLawyer &&
        doc.referredAt && (
          <div className="mt-2.5 bg-amber-50 border border-amber-200 rounded-lg px-3 py-2">
            <span className="text-amber-800 text-xs block font-medium">إحالة الملف</span>
            <span className="text-amber-900 text-sm">
              أُحيل لك هذا الملف من {doc.referredFromLawyer} بتاريخ {formatDate(doc.referredAt)}
            </span>
          </div>
        )
      )}

      <div className="mt-2.5">
        <button
          type="button"
          onClick={onOpenBaseNumbers}
          aria-label="عرض أرقام الأساس للسنوات السابقة"
          className={interactiveTile}
        >
          <span className="min-w-0">
            <span className="block text-xs text-gray-500">
              رقم الملف ونوعه لعام {doc.displayFileYear ?? doc.fileYear}
            </span>
            <span
              className={`block text-sm truncate ${
                doc.needsRotation ? 'text-red-600 font-medium' : 'text-gray-800'
              }`}
            >
              {fileNumber || '—'}
            </span>
          </span>
          <span className="text-gray-400 text-sm shrink-0" aria-hidden="true">←</span>
        </button>
      </div>

      {canViewChanges && (
        <div className="mt-2.5">
          <button
            type="button"
            onClick={onOpenChanges}
            aria-label="عرض سجل التعديلات على مستوى الحقول"
            className={interactiveTile}
          >
            <span className="min-w-0">
              <span className="block text-xs text-gray-500">سجل التعديلات</span>
              <span className="block text-sm truncate text-emerald-800 font-medium">
                تتبع تغيّرات الحقول (قبل/بعد)
              </span>
            </span>
            <span className="text-gray-400 text-sm shrink-0" aria-hidden="true">←</span>
          </button>
        </div>
      )}

      {isIntervener(doc.generalEntitySide) ? (
        <>
          <div className="mt-2.5 grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-3 gap-2.5 items-start">
            <FieldCell label="تاريخ التدخل" value={formatDate(doc.interventionDate)} showEmpty />
            <FieldCell label="رقم كتاب الجهة العامة" value={doc.publicEntityLetterNumber} showEmpty />
            <FieldCell label="تاريخ كتاب الجهة العامة" value={formatDate(doc.publicEntityLetterDate)} showEmpty />
          </div>
          <div className="mt-2.5">
            <InterventionSubjectField value={doc.interventionSubject} />
          </div>
        </>
      ) : isExecuted ? (
        <div className="mt-2.5 grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-3 gap-2.5 items-start">
          <FieldCell label="رقم ورود الاخطار التنفيذي" value={doc.fileReceiptNumber} />
          <FieldCell label="تاريخ ورود الاخطار التنفيذي" value={formatDate(doc.fileReceiptDate)} />
          <FieldCell label="كيفية تنفيذ الملف" value={doc.executedDescription} showEmpty />
          {paidAmounts && (
            <FieldCell
              label={
                doc.generalEntitySide === 'deposit'
                  ? 'المبلغ المودع'
                  : 'المبلغ الذي دفعته الجهة العامة'
              }
              value={paidAmounts}
              showEmpty
              emphasized
            />
          )}
        </div>
      ) : (
        <>
          <div className="mt-2.5">
            <RowTriple
              firstLabel="رقم كتاب الجهة العامة"
              firstValue={doc.fileIncoming}
              secondLabel="تاريخ كتاب الجهة العامة"
              secondValue={doc.fileIncomingDate}
              thirdLabel="رقم ورود الملف"
              thirdValue={doc.fileArrivalNumber}
            />
          </div>
          <div className="mt-2.5 grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-3 gap-2.5 items-start">
            <FieldCell label="تاريخ ورود الملف" value={doc.fileArrivalDate} />
            <FieldCell label="رقم تحت رفع" value={doc.underFilingNumber} />
            <FieldCell label="تاريخ قيد الملف" value={doc.fileRegistrationDate} />
            <FieldCell label="تاريخ القاء حجز المنظومة" value={doc.seizureDate} />
          </div>
        </>
      )}

      {/* حقول «الملف المرمم»: صفة «الجهة العامة طالبة ترميم» فقط — بجانب بيانات
          الملف الحالية (الرقم/النوع/السنة) مع إظهار «—» عند الفراغ. */}
      {isRestoration(doc.generalEntitySide) && (
        <div className="mt-2.5 grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-3 gap-2.5 items-start">
          <FieldCell label="رقم الملف المرمم" value={doc.restoredFileNumber} showEmpty />
          <FieldCell label="نوع الملف المرمم" value={doc.restoredFileType} showEmpty />
          <FieldCell label="سنة الملف المرمم" value={doc.restoredFileYear} showEmpty />
        </div>
      )}

      {!isLawyer && (
        <div className="mt-2.5">
          <FieldCell label="منشئ المستند" value={doc.createdByName} />
        </div>
      )}
    </SectionCard>
  );
}