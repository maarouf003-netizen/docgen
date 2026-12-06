import { useEffect, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, getApiErrorMessage, getDownloadErrorMessage } from '../api/client';
import SpinnerIcon from '../components/SpinnerIcon';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { downloadBlob } from '../utils/download';
import { todayLocalKey } from '../utils/dates';
import {
  EXECUTED_STATUS_EXECUTED,
  EXEC_STATUS_DEFERRED,
  EXEC_STATUS_REFERRED_TO_START,
  STATE_CIRCULATING,
  STATE_DRAFT,
} from '../utils/documentStatus';
import PortalBranchSelect from '../components/portal/PortalBranchSelect';
import PortalFileCard from '../components/portal/PortalFileCard';
import type {
  PortalFilesResponse,
  PortalScopeDto,
} from '../types';

const PAGE_SIZE = 20;

const STATUS_OPTIONS: ReadonlyArray<{ value: string; label: string }> = [
  { value: '', label: 'كل الحالات' },
  { value: STATE_CIRCULATING, label: STATE_CIRCULATING },
  { value: EXECUTED_STATUS_EXECUTED, label: EXECUTED_STATUS_EXECUTED },
  { value: EXEC_STATUS_DEFERRED, label: EXEC_STATUS_DEFERRED },
  { value: STATE_DRAFT, label: STATE_DRAFT },
  { value: EXEC_STATUS_REFERRED_TO_START, label: EXEC_STATUS_REFERRED_TO_START },
];

/** صفحة «الملفات التنفيذية» — البوابة القرائية لمندوب الجهة العامة (بلا إحصاءات). */
export default function PortalFiles() {
  // `P6-01g/8` — نطاق البوابة وقائمة الملفات عبر TanStack Query. مفتاح النطاق
  // مشترك مع `PortalStats` فيُخدَم من المخزَّن عند التنقل بين الصفحتين.
  const scopeQuery = useQuery({
    queryKey: ['portal', 'my-scope'],
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PortalScopeDto>('/portal/my-scope', { signal });
      return data;
    },
  });
  const scope = scopeQuery.data;

  const [query, setQuery] = useState('');
  const [status, setStatus] = useState('');
  // فلتر «مرمم» (صفة الجهة العامة) — القيمة المعتمدة الوحيدة.
  const [side, setSide] = useState('');
  const [entryId, setEntryId] = useState('');
  const [page, setPage] = useState(1);
  const [exporting, setExporting] = useState(false);
  const [exportMsg, setExportMsg] = useState('');

  // إلغاء الطلب السابق عند كل تغيير (لا استجابة قديمة تكتب فوق الأحدث) +
  // تأخير البحث النصي 300ms (طلب واحد لكل كتابة لا لكل حرف).
  const debouncedQuery = useDebouncedValue(query, 300);

  const showBranchSelect = scope?.scopeType === 'group' && (scope?.entries?.length ?? 0) > 1;

  // تغيّر النطاق يُبطل الترقيم: عودة للصفحة الأولى (setPage بلا أثر عند التطابق فلا حلقة).
  const scopeKey = scope == null ? null : `${scope.scopeType}:${scope.groupId}:${scope.entries?.length ?? 0}`;
  useEffect(() => {
    setPage(1);
  }, [scopeKey]);

  // مفتاح القائمة يحمل كل الفلاتر المؤجَّلة، و`keepPreviousData` يُبقي الصفوف
  // الأخيرة أثناء الفلترة/الترقيم (لا وميض ولا صفوف صفحة سابقة تُنسب للجديدة).
  const listQuery = useQuery({
    queryKey: ['portal', 'files', debouncedQuery.trim(), status, side, entryId, page],
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PortalFilesResponse>('/portal/files', {
        signal,
        params: {
          q: debouncedQuery.trim() || undefined,
          status: status || undefined,
          generalEntitySide: side || undefined,
          entryId: entryId ? Number(entryId) : undefined,
          page,
          perPage: PAGE_SIZE,
        },
      });
      return data;
    },
    placeholderData: keepPreviousData,
  });
  const list = listQuery.data;
  // `isFetching` يعادل سلوك `isLoading` في الخطّاف السابق: أزرار الترقيم
  // معطّلة والفراغ مخفي طوال الطلب، مع بقاء الصفوف السابقة معروضة.
  const loading = listQuery.isFetching;
  const error = listQuery.isError ? getApiErrorMessage(listQuery.error) : '';
  const scopeError = scopeQuery.isError ? getApiErrorMessage(scopeQuery.error) : '';

  const exportExcel = () => {
    setExportMsg('');
    setExporting(true);
    // عبر مثيل axios المشترك: يضيف CSRF تلقائيًا ويعيد التوجيه عند انتهاء الجلسة.
    api
      .get('/portal/export', {
        params: {
          // المؤجَّل لا الخام (M1): المصدَّر يطابق القائمة المعروضة حرفيًا —
          // وإلا صدّر المستخدم خلال نافذة الـ300ms مجموعةً غير ما يرى.
          q: debouncedQuery.trim() || undefined,
          status: status || undefined,
          generalEntitySide: side || undefined,
          entryId: entryId ? Number(entryId) : undefined,
        },
        responseType: 'blob',
      })
      .then((res) => {
        downloadBlob(res.data as Blob, `الملفات التنفيذية ${todayLocalKey()}.xlsx`);
      })
      // أخطاء التنزيل `Blob` فيُستخرج نصها (كـ429 الحارس) بدل رسالة عامة.
      .catch(async (err: unknown) => setExportMsg(await getDownloadErrorMessage(err)))
      .finally(() => setExporting(false));
  };

  const entries = list?.items ?? [];
  const totalCount = list?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));

  return (
    <div className="max-w-6xl mx-auto">
      <h2 className="text-2xl font-bold text-gray-800 mb-2 text-balance">الملفات التنفيذية</h2>
      {scope && (
        <p className="text-sm text-gray-500 mb-4">
          نطاقك:{' '}
          <span className="font-medium text-gray-700">{scope.canonicalName || 'غير مضبوط بعد'}</span>
          {' · '}
          {scope.entries?.length ?? 0} قيدًا نشطًا
        </p>
      )}

      <div className="bg-white rounded-xl shadow p-4 mb-4 flex flex-wrap items-center gap-3">
        <div className="grow min-w-[200px]">
          <label htmlFor="portal-search" className="sr-only">بحث في الملفات التنفيذية</label>
          <input
            id="portal-search"
            type="search"
            value={query}
            onChange={(e) => { setQuery(e.target.value); setPage(1); }}
            placeholder="بحث في الملفات…"
            autoComplete="off"
            name="q"
            className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
          />
        </div>
        <div>
          <label htmlFor="portal-status" className="sr-only">فلتر الحالة</label>
          <select
            id="portal-status"
            name="status"
            value={status}
            onChange={(e) => { setStatus(e.target.value); setPage(1); }}
            className="min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
          >
            {STATUS_OPTIONS.map((o) => (
              <option key={o.value} value={o.value}>{o.label}</option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="portal-side" className="sr-only">فلترة مرمم</label>
          <select
            id="portal-side"
            name="side"
            value={side === 'restoration' ? 'مرمم' : ''}
            onChange={(e) => { setSide(e.target.value === 'مرمم' ? 'restoration' : ''); setPage(1); }}
            className="min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
          >
            <option value="">كل الملفات</option>
            <option value="مرمم">مرمم</option>
          </select>
        </div>
        {showBranchSelect && (
          <PortalBranchSelect
            entries={scope?.entries ?? []}
            value={entryId}
            onChange={(next) => { setEntryId(next); setPage(1); }}
            id="portal-files-branch"
            label="فلتر الفرع"
          />
        )}
        <button
          type="button"
          onClick={exportExcel}
          disabled={exporting || loading}
          className="border border-sky-200 text-sky-800 hover:bg-sky-50 disabled:opacity-40 rounded-lg px-4 py-2 text-sm min-h-11 focus:outline-none focus-visible:ring-2 focus-visible:ring-sky-500 inline-flex items-center gap-2"
        >
          {exporting ? (
            <>
              <SpinnerIcon />
              جارِ التصدير…
            </>
          ) : (
            'تصدير إكسل'
          )}
        </button>
      </div>

      {exporting && (
        <p role="status" className="text-xs text-gray-500 mb-3">
          التصدير الكبير قد يستغرق دقائق — لا تغلق الصفحة
        </p>
      )}

      {exportMsg && <p role="alert" className="text-red-600 text-sm mb-3">{exportMsg}</p>}
      {error && <div role="alert" className="text-red-600 mb-4">{error}</div>}
      {scopeError && <div role="alert" className="text-red-600 mb-4">{scopeError}</div>}

      <div className="bg-white rounded-xl shadow overflow-hidden">
        {/* قائمة قرائية: كل صف رابط للتفاصيل فقط، لا أزرار تعديل إطلاقًا.
            الفراغ يختبئ عند أي خطأ (قائمة أو نطاق) — «لا توجد ملفات في نطاق
            جهتك» زعم غير صحيح بعد فشل الجلب أو فشل تحميل النطاق نفسه. */}
        {!loading && !error && !scopeError && entries.length === 0 && (
          <div className="px-4 py-8 text-center text-gray-600">لا توجد ملفات مطابقة في نطاق جهتك</div>
        )}
        <ul className="divide-y divide-gray-100">
          {entries.map((f) => (
            <PortalFileCard key={f.id} file={f} canonicalName={scope?.canonicalName} />
          ))}
        </ul>

        {totalCount > PAGE_SIZE && (
          <nav aria-label="تصفح الملفات" className="flex items-center justify-between gap-2 px-4 py-3 border-t border-gray-100 text-sm">
            <button
              type="button"
              onClick={() => setPage((p) => Math.max(1, p - 1))}
              disabled={page <= 1 || loading}
              className="border border-gray-300 rounded-lg px-3 py-2 min-h-11 disabled:opacity-40 hover:bg-gray-50 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
            >
              السابق
            </button>
            <span className="text-gray-500 tabular-nums">{page} من {totalPages} — {totalCount} ملفًا</span>
            <button
              type="button"
              onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
              disabled={page >= totalPages || loading}
              className="border border-gray-300 rounded-lg px-3 py-2 min-h-11 disabled:opacity-40 hover:bg-gray-50 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
            >
              التالي
            </button>
          </nav>
        )}
      </div>

      <p className="mt-4 text-xs text-gray-400">
        هذه بوابة اطلاع قانونيات الجهات العامة: لا يمكنك تعديل الملفات أو حالتها أو توليد مستندات منها.
        الاستثناء الوحيد: مراسلاتك كطرف عبر صفحة المراسلات.
      </p>
    </div>
  );
}
