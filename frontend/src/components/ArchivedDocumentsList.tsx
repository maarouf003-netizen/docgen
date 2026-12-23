import { useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useIsMobile } from '../hooks/useMediaQuery';
import { applicantName, displayFileNumber } from '../utils/documentDisplay';
import type { DocumentListItemDto, PagedResult } from '../types';
import RenewalModal from './RenewalModal';
import RestorationBadge from './RestorationBadge';
import { RestorationFilter } from './RestorationFilter';

/** إعدادات قوائم الصفحات الأرشيفية (محذوفة/مشطوبة/منفذة/محالة الى البداية)؛ كل اختلاف بين الصفحات يمر عبر هذه الخيارات. */
export interface ArchivedDocumentsListConfig {
  /** عنوان الصفحة. */
  title: string;
  /** نص حقل البحث. */
  searchPlaceholder: string;
  /** نص قائمة النتائج الفارغة. */
  emptyText: string;
  /** هل تُعرض وصلة العودة إلى «الملفات التنفيذية»؟ */
  showBackLink: boolean;
  /** نقطة جلب القائمة (مثل /documents/deleted). */
  fetchEndpoint: string;
  /** نقطة إعادة الملف للفهرس المحدد (مثل /documents/7/restore). مطلوبة عند تفعيل canRestore فقط. */
  restoreEndpoint?: (id: number) => string;
  /** تسمية زر الإعادة قبل التأكيد. مطلوبة عند تفعيل canRestore فقط. */
  restoreButtonLabel?: string;
  /** تسمية زر تأكيد الإعادة. مطلوبة عند تفعيل canRestore فقط. */
  confirmRestoreLabel?: string;
  /** تسمية الزر أثناء جارٍ الإعادة. مطلوبة عند تفعيل canRestore فقط. */
  restoringLabel?: string;
  /** رسالة النجاح بعد الإعادة؛ تستقبل الاسم المعروض. مطلوبة عند تفعيل canRestore فقط. */
  successMessage?: (name: string) => string;
  /** تسمية عمود التاريخ في الجدول. */
  dateColumnHeader: string;
  /** قيمة خلية التاريخ المنسّقة. */
  dateCell: (d: DocumentListItemDto) => string;
  /** عنصر أعلى يمين بطاقة الجوال (تاريخ الحذف أو شارة الحالة). */
  cardTopRight: (d: DocumentListItemDto) => ReactNode;
  /** عنصر إضافي أسفل بطاقة الجوال (مثل سطر تاريخ الشطب). */
  cardBottomExtra?: (d: DocumentListItemDto) => ReactNode;
  /** دالة اسم «المنفذ عليه» (fullName أو executedFullName). */
  displayName: (d: DocumentListItemDto) => string;
  /** هل يربط اسم الملف بصفحة الملف؟ */
  linkToDocument: boolean;
  /** هل يستطيع المستخدم الحالي الإعادة (المحامي صاحب الملف فقط)؟ */
  canRestore: boolean;
  /** قيد الصفوف: هل يُعرض زر الإعادة لهذا الصف؟ مُجرَّد من صفحة المشطوبة لمناب (sourceDelegationId بلا). */
  canRestoreRow?: (d: DocumentListItemDto) => boolean;
  /** هل تستلزم الإعادة إدخال بيان تجديد (رقم ملف جديد)؟ (الملفات المشطوبة فقط). */
  requiresRenewal?: boolean;
  /** هل يُعرض فلتر «مرمم» في هذه القائمة؟ (المنفذة/المشطوبة/المحال — لا المحذوفة). */
  restorationFilter?: boolean;
  /** هل تُعرض شارة «مرمم» في الصفوف؟ (المنفذة/المشطوبة/المحال — لا المحذوفة، وفق نطاق الخطة). */
  restorationBadge?: boolean;
  /** معاملات استعلام ثابتة تُضاف لكل طلبات القائمة (مثل contractTypeSelector=احتياطي). */
  extraQueryParams?: Record<string, string>;
  /** عنصر إضافي بجانب اسم الملف في الجدول/البطاقة (مثل نوع الحجز الاحتياطي). */
  rowMeta?: (d: DocumentListItemDto) => ReactNode;
  /** عنصر إضافي خاص بجدول المكتب (حالة/تاريخ) دون تكراره في بطاقة الجوال. */
  tableRowMeta?: (d: DocumentListItemDto) => ReactNode;
}

export default function ArchivedDocumentsList({ config }: { config: ArchivedDocumentsListConfig }) {
  const isMobile = useIsMobile();
  const [query, setQuery] = useState('');
  // فلتر «مرمم» (صفة الجهة العامة) — يظهر للصفحات المفعلة فقط عبر `config.restorationFilter`.
  const [side, setSide] = useState('');
  const [page, setPage] = useState(1);
  const [message, setMessage] = useState('');
  const [confirmId, setConfirmId] = useState<number | null>(null);
  const [renewalDoc, setRenewalDoc] = useState<DocumentListItemDto | null>(null);
  const queryClient = useQueryClient();
  const extraQueryParamsKey = new URLSearchParams(config.extraQueryParams ?? {}).toString();

  const beginRestore = (d: DocumentListItemDto) => {
    // طفرة واحدة في الوقت نفسه: لا نفتح تأكيدًا جديدًا أثناء POST جارٍ.
    if (restoreMutation.isPending) return;
    setConfirmId(d.id);
  };

  const beginRenew = (d: DocumentListItemDto) => {
    if (restoreMutation.isPending) return;
    setRenewalDoc(d);
  };

  const listQuery = useQuery({
    queryKey: ['archived-documents', config.fetchEndpoint, query, side, page, extraQueryParamsKey],
    queryFn: async ({ signal }) => {
      const params = new URLSearchParams(config.extraQueryParams ?? {});
      if (query) params.set('q', query);
      if (side) params.set('generalEntitySide', side);
      params.set('page', String(page));
      params.set('perPage', '20');
      const response = await api.get<PagedResult<DocumentListItemDto>>(
        `${config.fetchEndpoint}?${params.toString()}`,
        { signal },
      );
      return response.data;
    },
    placeholderData: keepPreviousData,
  });

  const data = listQuery.data;
  const loading = listQuery.isLoading;
  const listError = listQuery.error ? getApiErrorMessage(listQuery.error) : '';

  const restoreMutation = useMutation({
    mutationFn: async (d: DocumentListItemDto) => {
      if (!config.restoreEndpoint) throw new Error('restore endpoint is not configured');
      await api.post(config.restoreEndpoint(d.id));
      return d;
    },
    onSuccess: async (d) => {
      setMessage(config.successMessage?.(config.displayName(d) || String(d.id)) ?? '');
      // لا تغلق تأكيد صف آخر إن كان المستخدم انتقل إليه.
      setConfirmId((current) => (current === d.id ? null : current));
      await queryClient.invalidateQueries({
        queryKey: ['archived-documents', config.fetchEndpoint],
      });
    },
  });

  const actionError = restoreMutation.error ? getApiErrorMessage(restoreMutation.error) : '';

  const handleRenewed = (d: DocumentListItemDto) => {
    setMessage(config.successMessage?.(config.displayName(d) || String(d.id)) ?? '');
    void queryClient.invalidateQueries({
      queryKey: ['archived-documents', config.fetchEndpoint],
    });
  };

  const restoreButton = (d: DocumentListItemDto) =>
    config.requiresRenewal ? (
      <button
        type="button"
        onClick={() => beginRenew(d)}
        className="border border-brand-700 text-brand-800 hover:bg-brand-50 rounded-lg px-3 py-1.5 text-sm font-medium min-h-11"
      >
        {config.restoreButtonLabel}
      </button>
    ) : confirmId === d.id ? (
      <div className="flex gap-2 flex-wrap">
        <button
          type="button"
          onClick={() => restoreMutation.mutate(d)}
          disabled={restoreMutation.isPending}
          className="bg-brand-800 hover:bg-brand-700 disabled:opacity-50 text-white rounded-lg px-3 py-1.5 text-sm font-medium min-h-11"
        >
          {restoreMutation.isPending && restoreMutation.variables?.id === d.id
            ? config.restoringLabel
            : config.confirmRestoreLabel}
        </button>
        <button
          type="button"
          onClick={() => setConfirmId(null)}
          disabled={restoreMutation.isPending}
          className="border border-gray-300 rounded-lg px-3 py-1.5 text-sm text-gray-700 min-h-11"
        >
          إلغاء
        </button>
      </div>
    ) : (
      <button
        type="button"
        onClick={() => beginRestore(d)}
        className="border border-brand-700 text-brand-800 hover:bg-brand-50 rounded-lg px-3 py-1.5 text-sm font-medium min-h-11"
      >
        {config.restoreButtonLabel}
      </button>
    );

  const nameOnCard = (d: DocumentListItemDto) =>
    config.linkToDocument ? (
      <Link
        to={`/documents/${d.id}`}
        className="text-brand-800 font-bold text-lg hover:underline min-h-11"
      >
        {config.displayName(d) || displayFileNumber(d) || `مستند ${d.id}`}
      </Link>
    ) : (
      <div className="text-brand-800 font-bold text-lg">{config.displayName(d) || displayFileNumber(d) || `مستند ${d.id}`}</div>
    );

  const nameOnTable = (d: DocumentListItemDto) =>
    config.linkToDocument ? (
      <Link
        to={`/documents/${d.id}`}
        className="hover:text-brand-700 hover:underline inline-flex items-center min-h-11"
      >
        {config.displayName(d) || displayFileNumber(d) || `مستند ${d.id}`}
      </Link>
    ) : (
      config.displayName(d) || displayFileNumber(d) || `مستند ${d.id}`
    );

  return (
    <div className="max-w-6xl mx-auto">
      <div className="flex items-center justify-between mb-6 flex-wrap gap-3">
        <h2 className="text-2xl font-bold text-gray-800">{config.title}</h2>
        {config.showBackLink && (
          <Link
            to="/documents"
            className="bg-white hover:bg-gray-50 text-gray-700 border border-gray-300 rounded-lg px-4 py-2 text-sm font-medium min-h-11 inline-flex items-center"
          >
            ← الملفات التنفيذية
          </Link>
        )}
      </div>

      <div className="bg-white rounded-xl shadow p-4 mb-6 flex flex-col sm:flex-row gap-3">
        <input
          value={query}
          onChange={(e) => { setQuery(e.target.value); setPage(1); }}
          placeholder={config.searchPlaceholder}
          aria-label={`بحث في ${config.title}`}
          className="flex-1 min-w-64 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-brand-500 min-h-11"
        />
        {config.restorationFilter && (
          <RestorationFilter
            id="archived-side"
            side={side}
            onChange={(v) => { setSide(v); setPage(1); }}
          />
        )}
      </div>

      {(listError || actionError) && <div role="alert" className="bg-danger-50 border border-danger-200 text-danger-700 rounded-lg px-4 py-3 text-sm mb-4">{listError || actionError}</div>}
      {message && <div className="text-gray-700 bg-gray-50 border border-gray-200 rounded-lg px-4 py-2 mb-4">{message}</div>}

      {loading && <div className="text-gray-500">جارِ البحث...</div>}
      {listQuery.isFetching && !loading && (
        <div role="status" className="text-xs text-gray-500 mb-2">جارِ تحديث القائمة...</div>
      )}

      {data && (
        <>
          {isMobile ? (
            <div className="flex flex-col gap-4">
              {data.items.map((d) => (
                <article key={d.id} className="bg-white rounded-xl shadow p-4">
                  <div className="flex items-start justify-between gap-2 mb-2">
                    <div className="flex flex-wrap items-center gap-1.5 min-w-0">
                      {nameOnCard(d)}
                      {config.restorationBadge && <RestorationBadge side={d.generalEntitySide} />}
                      {config.rowMeta?.(d)}
                    </div>
                    {config.cardTopRight(d)}
                  </div>
                  <div className="text-sm text-gray-600">
                    {applicantName(d) || '—'} · {d.branchName || '—'} · {d.court || '—'}
                  </div>
                  <div className="text-sm font-medium text-gray-800 mt-1">
                    رقم الملف: {displayFileNumber(d) || '—'}
                  </div>
                  {config.cardBottomExtra?.(d)}
                  {config.canRestore && (config.canRestoreRow?.(d) ?? true) && (
                    <div className="mt-3 pt-3 border-t border-gray-100">{restoreButton(d)}</div>
                  )}
                </article>
              ))}
              {data.items.length === 0 && (
                <div className="bg-white rounded-xl shadow p-8 text-center text-gray-400">
                  {config.emptyText}
                </div>
              )}
            </div>
          ) : (
            <div className="bg-white rounded-xl shadow overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="bg-gray-50 text-gray-600">
                  <tr className="text-right">
                    <th className="px-4 py-3">{config.dateColumnHeader}</th>
                    <th className="px-4 py-3">المنفذ عليه</th>
                    <th className="px-4 py-3">طالب التنفيذ</th>
                    <th className="px-4 py-3">الفرع</th>
                    <th className="px-4 py-3">دائرة التنفيذ</th>
                    <th className="px-4 py-3">رقم الملف</th>
                    <th className="px-4 py-3">إجراء</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {data.items.map((d) => (
                    <tr key={d.id} className="hover:bg-gray-50">
                      <td className="px-4 py-3 whitespace-nowrap text-gray-600">{config.dateCell(d)}</td>
                      <td className="px-4 py-3 font-medium text-gray-800">
                        <span className="inline-flex flex-wrap items-center gap-1.5">
                          {nameOnTable(d)}
                          {config.restorationBadge && <RestorationBadge side={d.generalEntitySide} />}
                          {config.rowMeta?.(d)}
                          {config.tableRowMeta?.(d)}
                        </span>
                      </td>
                      <td className="px-4 py-3">{applicantName(d) || '—'}</td>
                      <td className="px-4 py-3">{d.branchName || '—'}</td>
                      <td className="px-4 py-3">{d.court || '—'}</td>
                      <td className="px-4 py-3">{displayFileNumber(d)}</td>
                      <td className="px-4 py-3">{config.canRestore && (config.canRestoreRow?.(d) ?? true) ? restoreButton(d) : '—'}</td>
                    </tr>
                  ))}
                  {data.items.length === 0 && (
                    <tr>
                      <td colSpan={7} className="px-4 py-8 text-center text-gray-400">
                        {config.emptyText}
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          )}

          <div className="flex items-center justify-between mt-4 text-sm text-gray-600 flex-wrap gap-2">
            <span>
              صفحة {data.page} من {data.totalPages || 1} ({data.totalCount} نتيجة)
            </span>
            <div className="flex gap-2">
              <button
                disabled={page <= 1}
                onClick={() => setPage(page - 1)}
                className="px-3 py-1.5 border border-gray-300 rounded-lg disabled:opacity-40 hover:bg-gray-50 min-h-11"
              >
                السابق
              </button>
              <button
                disabled={page >= data.totalPages}
                onClick={() => setPage(page + 1)}
                className="px-3 py-1.5 border border-gray-300 rounded-lg disabled:opacity-40 hover:bg-gray-50 min-h-11"
              >
                التالي
              </button>
            </div>
          </div>
        </>
      )}

      {renewalDoc && config.requiresRenewal && config.restoreEndpoint && (
        <RenewalModal
          doc={renewalDoc}
          name={config.displayName(renewalDoc) || displayFileNumber(renewalDoc) || `مستند ${renewalDoc.id}`}
          endpoint={config.restoreEndpoint(renewalDoc.id)}
          confirmLabel={config.confirmRestoreLabel ?? 'تأكيد الإعادة'}
          busyLabel={config.restoringLabel ?? 'جارِ الإعادة...'}
          onClose={() => setRenewalDoc(null)}
          onChanged={() => handleRenewed(renewalDoc)}
        />
      )}
    </div>
  );
}
