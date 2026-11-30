import { useEffect, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { api, getApiErrorMessage } from '../../api/client';
import { formatDate } from '../../utils/dates';
import type { CorrespondenceListItemDto } from '../../types';
import CreateCorrespondenceModal from './CreateCorrespondenceModal';
import CorrespondenceImportanceBadge from './CorrespondenceImportanceBadge';
import CorrespondenceSeenBadge from './CorrespondenceSeenBadge';
import { correspondenceTitle } from './correspondenceDisplay';

/**
 * بطاقة «المراسلات» في تفاصيل الملف: مراسلات هذا الملف حصرًا مع أهميتها.
 * للمندوب تُغذَّى من مسار البوابة (ما هو طرف فيه فقط)، ولغيره من المسار الرئيسي.
 * تخفى البطاقة كليًا عن من لا يملك صلاحية الاطلاع (403/404) — وإذا زُوّدت
 * بـ `onAccessDenied` استُدعي مع الإخفاء (لصفحات المراسلات المستقلة التي تعرض
 * تنبيهًا صريحًا مع رابط عودة بدل الفراغ).
 */
export default function DocumentCorrespondenceCard({
  documentId,
  documentTitle,
  canCreate,
  portal = false,
  onAccessDenied,
}: {
  documentId: number;
  documentTitle?: string;
  canCreate: boolean;
  portal?: boolean;
  onAccessDenied?: () => void;
}) {
  const detailBase = portal ? '/portal/correspondence' : '/correspondence';

  const [hidden, setHidden] = useState(false);
  const [createOpen, setCreateOpen] = useState(false);
  // أحدث `onAccessDenied` دون إعادة بناء `load` عند تغيّر مرجع الدالة.
  const onAccessDeniedRef = useRef(onAccessDenied);
  useEffect(() => {
    onAccessDeniedRef.current = onAccessDenied;
  }, [onAccessDenied]);

  const endpoint = portal ? `/portal/files/${documentId}/correspondence` : `/correspondence/document/${documentId}`;

  // `P6-01g/20`: مراسلات الملف بمفتاح يحمل المسار؛ 403/404 تُخفي البطاقة وتُبلّغ
  // الأب، وبقية الأخطاء تُعلن نصًا مع إبقاء آخر بيانات ناجحة (إن وُجدت).
  const listQuery = useQuery({
    queryKey: ['correspondence', 'document', endpoint],
    queryFn: async ({ signal }) => {
      try {
        const { data } = await api.get<CorrespondenceListItemDto[]>(endpoint, { signal });
        return Array.isArray(data) ? data : [];
      } catch (cause) {
        // تطبيع حالة الرفض (403/404) كي يقرأها أثر الإخفاء بلا الاعتماد على شكل الخطأ.
        const status = (cause as { response?: { status?: number } })?.response?.status;
        if (status === 403 || status === 404) {
          throw Object.assign(new Error('correspondence-forbidden'), { status });
        }
        throw cause;
      }
    },
  });
  const items = listQuery.data ?? [];
  const loading = listQuery.isLoading;
  const status = listQuery.isError
    ? (listQuery.error as { status?: number })?.status
    : undefined;
  const forbidden = status === 403 || status === 404;
  // 403/404 ليست خطأ عرض: البطاقة تُخفى ويُبلَّغ الأب بتنبيہ العودة، فلا يُعرض
  // تنبيه داخلي عام فوق صفحة تعرض تنبيه الصلاحية الصحيح.
  const error = listQuery.isError && !forbidden
    ? getApiErrorMessage(listQuery.error)
    : '';
  useEffect(() => {
    if (!forbidden) return;
    // تُخفى البطاقة دائمًا؛ ومع `onAccessDenied` يُبلَّغ الأب أيضًا
    // ليعرض تنبيهًا صريحًا مع رابط عودة (صفحات المراسلات المستقلة).
    setHidden(true);
    onAccessDeniedRef.current?.();
  }, [forbidden]);

  // 403/404 تُخفي البطاقة في **نفس** الإطار (لا وميض «لا مراسلات» قبل أثر الحالة).
  if (forbidden || hidden) return null;

  return (
    <section
      id="file-correspondence"
      aria-label="مراسلات الملف"
      className="bg-white rounded-xl border border-gray-200 shadow-sm px-5 py-4 scroll-mt-24"
    >
      <div className="flex items-center justify-between gap-3 flex-wrap mb-3">
        <h3 className="font-bold text-emerald-800">المراسلات</h3>
        {canCreate && (
          <button
            type="button"
            onClick={() => setCreateOpen(true)}
            className="bg-[#800000] hover:bg-[#9e0e0e] text-white rounded-lg px-4 py-2 text-sm min-h-11 focus:outline-none focus-visible:ring-2 focus-visible:ring-[#800000]"
          >
            تسطير مراسلة
          </button>
        )}
      </div>

      {error && (
        <p className="text-red-600 text-sm" role="alert">
          {error}
        </p>
      )}

      {loading ? (
        <p className="text-gray-500 text-sm">جارِ التحميل…</p>
      ) : items.length === 0 ? (
        <p className="text-gray-400 text-sm">
          لا توجد مراسلات على هذا الملف{canCreate ? ' — سطّر أول مراسلة' : ''}.
        </p>
      ) : (
        <ul className="divide-y divide-gray-100">
          {items.map((item) => (
            <li key={item.id}>
              <Link
                to={`${detailBase}/${item.id}`}
                className="flex items-center justify-between gap-3 flex-wrap py-3 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 rounded"
              >
                <div className="min-w-0 flex-1">
                  <div className="flex items-center gap-2 flex-wrap text-xs text-gray-500">
                    <span className="font-mono font-semibold text-emerald-800 tabular-nums" dir="ltr">
                      {item.correspondenceNumber}
                    </span>
                    <span aria-hidden="true">•</span>
                    <time dateTime={item.correspondenceDate} className="tabular-nums">
                      {formatDate(item.correspondenceDate)}
                    </time>
                  </div>
                  <span className="block text-sm font-medium text-gray-800 break-words mt-0.5">
                    {correspondenceTitle(item.fileContext)}
                  </span>
                  <span className="block text-xs text-gray-500 mt-0.5 truncate">
                    إلى: {item.targetName}
                  </span>
                </div>
                <div className="flex items-center gap-2 flex-wrap">
                  <CorrespondenceSeenBadge
                    viewStatus={item.viewStatus}
                    canMarkSeen={item.canMarkSeen}
                  />
                  <CorrespondenceImportanceBadge importance={item.importance} />
                </div>
              </Link>
            </li>
          ))}
        </ul>
      )}

      {createOpen && (
        <CreateCorrespondenceModal
          documentId={documentId}
          documentTitle={documentTitle}
          portal={portal}
          onClose={() => setCreateOpen(false)}
          onCreated={() => {
            void listQuery.refetch();
          }}
        />
      )}
    </section>
  );
}
