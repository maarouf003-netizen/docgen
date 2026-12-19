import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { normalizeDocumentResponse } from '../utils/apiNormalization';
import { fullName, identityFileNumber } from '../components/view/viewFormat';
import DocumentCorrespondenceCard from '../components/correspondence/DocumentCorrespondenceCard';
import type { DocumentResponse } from '../types';

/**
 * صفحة مراسلات الملف المستقلة (بوابة المندوب): تُفتح من زر «مراسلات» في ترويسة
 * `PortalFileDetail` بدل التمرير للبطاقة المضمّنة (المحذوفة). تُعيد استعمال
 * `DocumentCorrespondenceCard` مع `portal` نقلًا لا نسخًا، ومع `onAccessDenied`
 * لعرض تنبيه صريح مع رابط عودة بدل الفراغ عند غياب صلاحية المراسلات.
 */
export default function PortalFileCorrespondence() {
  const { id } = useParams();
  const [accessDenied, setAccessDenied] = useState(false);

  // `P6-01g/9` — ملف البوابة عبر `useQuery` بمفتاح الهوية `['portal','file', id]`:
  // تبديل الملف يفتح مخزَّنًا آخر فلا يُعرض بيانات ملف سابق تحت عنوان الجديد.
  const docQuery = useQuery({
    queryKey: ['portal', 'file', id],
    enabled: Boolean(id),
    queryFn: async ({ signal }) => {
      const { data } = await api.get<DocumentResponse>(`/portal/files/${id}`, { signal });
      return normalizeDocumentResponse(data);
    },
  });
  const doc = docQuery.data ?? null;
  const docError = docQuery.isError ? getApiErrorMessage(docQuery.error) : '';

  // تبديل الملف على المسار نفسه يعيد استعمال الصفحة: يُصفَّر تنبيه الملف
  // السابق حتى لا يظهر كاذبًا (وعنوان التسطير يُشتق من الملف الجديد حصرًا).
  useEffect(() => {
    setAccessDenied(false);
  }, [id]);

  // فشل التحميل الأول (بلا بيانات) يمنع العرض؛ وفشل إعادة جلب بعد نجاح سابق
  // يُبقي آخر نسخة ناجحة ويكتفي بالتنبيه غير الحاجب أدناه.
  if (docError && !doc) {
    return (
      <div className="max-w-3xl mx-auto" role="alert">
        <p className="text-danger-600 mb-4">{docError}</p>
        <div className="flex gap-3 flex-wrap">
          <button
            type="button"
            onClick={() => { void docQuery.refetch(); }}
            className="min-h-11 px-4 rounded-lg border border-danger-300 hover:bg-danger-50 text-danger-800 font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-danger-500"
          >
            إعادة المحاولة
          </button>
          <Link
            to={`/portal/files/${id}`}
            className="min-h-11 inline-flex items-center px-4 rounded-lg border border-gray-300 hover:bg-gray-50 text-gray-700 font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500"
          >
            عودة إلى الملف
          </Link>
        </div>
      </div>
    );
  }

  if (!doc) {
    return <div className="max-w-3xl mx-auto text-gray-500 text-sm">جارِ التحميل…</div>;
  }

  // عنوان نافذة التسطير: عبارة البطاقة الأصلية حرفيًا (modalTitle في PortalFileDetail).
  const documentTitle =
    fullName({ name: doc.borrowerName, father: doc.borrowerFather, family: doc.borrowerFamily }) ||
    doc.documentType ||
    `مستند #${doc.id}`;

  return (
    <div className="max-w-3xl mx-auto">
      <div className="flex items-center justify-between gap-3 flex-wrap mb-2">
        <h1 className="text-xl md:text-2xl font-bold text-gray-800">مراسلات الملف</h1>
        {!accessDenied && (
          <Link
            to={`/portal/files/${id}`}
            className="min-h-11 inline-flex items-center px-4 rounded-lg border border-gray-300 hover:bg-gray-50 text-gray-700 text-sm font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500"
          >
            عودة إلى الملف
          </Link>
        )}
      </div>
      {docError && (
        <div
          role="alert"
          className="mb-4 rounded-xl border border-warning-200 bg-warning-50 px-4 py-3 text-sm text-warning-900"
        >
          {docError} — تُعرض آخر نسخة ناجحة من الملف.
        </div>
      )}
      {/* سياق الملف (هوية + عنوان التسطير) — فلا تُفتح الصفحة عمياءً من رابط مباشر. */}
      <p className="mb-5 text-sm text-gray-500">
        {[documentTitle, identityFileNumber(doc)].filter(Boolean).join(' — ')}
      </p>
      {accessDenied ? (
        <div
          role="alert"
          className="bg-white rounded-xl border border-gray-200 shadow-sm px-5 py-4 flex items-center justify-between gap-3 flex-wrap"
        >
          <p className="text-sm text-gray-700">لا صلاحية لعرض مراسلات هذا الملف.</p>
          <Link
            to={`/portal/files/${id}`}
            className="min-h-11 inline-flex items-center px-4 rounded-lg border border-gray-300 hover:bg-gray-50 text-gray-700 text-sm font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500"
          >
            عودة إلى الملف
          </Link>
        </div>
      ) : (
        id !== undefined && (
          <DocumentCorrespondenceCard
            documentId={Number(id)}
            documentTitle={documentTitle}
            canCreate={true}
            portal={true}
            onAccessDenied={() => setAccessDenied(true)}
          />
        )
      )}
      <p className="mt-4 text-xs text-gray-500">عرض قرائي عبر بوابة الجهة العامة.</p>
    </div>
  );
}
