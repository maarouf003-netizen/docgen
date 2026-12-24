import { useState, type ReactNode } from 'react';

interface NaturalPersonIdentityDetailsProps {
  /** بادئة فريدة لمعرّف اللوحة وربط `aria-controls`. */
  idPrefix: string;
  /** يُفتح تلقائيًا عند وجود بيانات محفوظة (وضع التعديل/الملف القديم). */
  hasStoredDetails: boolean;
  children: ReactNode;
}

/**
 * زر «أدخل باقي تفاصيل الهوية» للشخص الطبيعي: يخفي اسم الأم ومكان وتاريخ الولادة
 * ومكان ورقم القيد والرقم الوطني حتى الضغط عليه، ولا يحذف القيم من حالة النموذج.
 * لإعادة الضبط عند إعادة تعيين النموذج/تحميل ملف آخر يُعطى المكوّن `key` من الأب.
 */
export function NaturalPersonIdentityDetails({
  idPrefix,
  hasStoredDetails,
  children,
}: NaturalPersonIdentityDetailsProps) {
  const [expanded, setExpanded] = useState(hasStoredDetails);
  const panelId = `${idPrefix}-identity-details`;
  const buttonId = `${idPrefix}-identity-details-toggle`;

  return (
    <div className="mt-3">
      <button
        id={buttonId}
        type="button"
        aria-expanded={expanded}
        aria-controls={expanded ? panelId : undefined}
        onClick={() => setExpanded((open) => !open)}
        className="inline-flex items-center gap-1.5 min-h-11 rounded-lg border border-brand-200 bg-brand-50 px-3 py-2 text-xs font-bold text-brand-800 hover:bg-brand-100 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500"
      >
        <svg
          viewBox="0 0 24 24"
          className={`w-4 h-4 shrink-0 transition-transform duration-200 motion-reduce:transition-none ${expanded ? 'rotate-180' : ''}`}
          fill="none"
          stroke="currentColor"
          strokeWidth="2"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
        >
          <path d="m6 9 6 6 6-6" />
        </svg>
        {expanded ? 'إخفاء تفاصيل الهوية' : 'أدخل باقي تفاصيل الهوية'}
      </button>
      {expanded && (
        <div
          id={panelId}
          role="region"
          aria-labelledby={buttonId}
          className="mt-2 rounded-xl border border-gray-200 bg-gray-50/70 p-3 sm:p-4"
        >
          {children}
        </div>
      )}
    </div>
  );
}
