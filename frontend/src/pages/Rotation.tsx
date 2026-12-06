import { useEffect, useMemo, useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { getNumberReuseWarning, type NumberReuseWarning } from '../api/numberWarning';
import NumberReuseWarningModal from '../components/NumberReuseWarningModal';
import { useAuth } from '../auth/useAuth';
import { useIsMobile } from '../hooks/useMediaQuery';
import { useCurrentYear } from '../hooks/useCurrentYear';
import { fileNumberLabel, tripleName } from '../utils/documentDisplay';
import RestorationBadge from '../components/RestorationBadge';
import type { PagedResult, RotationDocumentDto } from '../types';

const fullName = (r: RotationDocumentDto) =>
  r.displayName || tripleName(r.borrowerName, r.borrowerFather, r.borrowerFamily);
// الرقم الفعّال مرجعًا مع سنته المرافقة — رقم بلا سنة غامض قانونيًا (§4.7).
const displayFileNumber = (r: RotationDocumentDto) => {
  const labeled = fileNumberLabel(r.effectiveFileNumber ?? r.fileNumber, r.fileType);
  return r.effectiveFileYear ? `${labeled} لعام ${r.effectiveFileYear}` : labeled;
};

const PER_PAGE = 20;

export default function Rotation() {
  const { user } = useAuth();
  const isMobile = useIsMobile();
  const [page, setPage] = useState(1);
  // فلتر «مرمم» (صفة الجهة العامة) — القيمة المعتمدة الوحيدة.
  const [side, setSide] = useState('');
  const [values, setValues] = useState<Record<number, string>>({});
  const [initial, setInitial] = useState<Record<number, string>>({});
  const [message, setMessage] = useState('');
  const [warning, setWarning] = useState<NumberReuseWarning | null>(null);
  const queryClient = useQueryClient();

  // سنة التدوير المعتمدة من الخادم (سنة «قرار السنة») — لا من عداد المتصفح.
  const year = useCurrentYear().currentYear;
  const canRotate = user?.role === 'lawyer';

  // `P6-01g/13` — الصفحة في المفتاح، و`keepPreviousData` يُبقي الصفوف أثناء التنقّل،
  // و`signal` يُلغي الطلب السابق. فشل إعادة الجلب لا يُسقط آخر صفحة ناجحة.
  const rotationQuery = useQuery({
    queryKey: ['documents', 'rotate', side, page],
    enabled: Boolean(canRotate),
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PagedResult<RotationDocumentDto>>('/documents/rotate', {
        params: { page, perPage: PER_PAGE, ...(side ? { generalEntitySide: side } : {}) },
        signal,
      });
      return data;
    },
    placeholderData: keepPreviousData,
  });

  const data = rotationQuery.data;
  const rows = useMemo(() => data?.items ?? [], [data]);
  const loadError = rotationQuery.isError ? getApiErrorMessage(rotationQuery.error) : '';
  const loading = rotationQuery.isPending;

  // إعادة تهيئة الحقول عند تغيّر هوية الصفحة (رقمها أو مجموعة ملفاتها) فقط —
  // لا عند إعادة جلب خلفية بنفس المحتوى (تحديث الشبكة/إعادة التركيب) كي لا تمحى
  // أرقام كتبها المستخدم قبل الحفظ.
  const idsKey = (data?.items ?? []).map((row) => row.documentId).join('|');
  const resetEditableValues = (items: RotationDocumentDto[]) => {
    const v: Record<number, string> = {};
    items.forEach((row) => {
      // v2: الحقل إدخال لرقم السنة الحالية الجديد — لا يُعبّأ بالرقم السابق.
      v[row.documentId] = '';
    });
    setValues(v);
    setInitial(v);
  };
  useEffect(() => {
    if (!data) return;
    resetEditableValues(data.items ?? []);
    // الهوية وحدها: رقم الصفحة + مجموعة المعرّفات (لا كائن الاستجابة كاملًا).
    // eslint-disable-next-line react-hooks/exhaustive-deps -- إعادة الضبط مقصورة على الهوية
  }, [data?.page, idsKey]);

  const changedEntries = useMemo(
    () =>
      rows
        .filter((row) => (values[row.documentId] ?? '').trim() !== (initial[row.documentId] ?? ''))
        .map((row) => ({
          documentId: row.documentId,
          baseNumber: (values[row.documentId] ?? '').trim() || null,
        })),
    [rows, values, initial],
  );

  const [saveError, setSaveError] = useState('');
  const saveMutation = useMutation({
    mutationFn: async (warningToken?: string) => {
      await api.put('/documents/rotate', {
        entries: changedEntries,
        ...(warningToken ? { warningToken } : {}),
      });
    },
    onSuccess: () => {
      setWarning(null);
      setMessage('تم حفظ أرقام الأساس بنجاح');
      // الحفظ أفرغ ما كُتب: تُعاد الحقول فارغة بلا انتظار تغيّر هوية الصفحة.
      resetEditableValues(rows);
      void queryClient.invalidateQueries({ queryKey: ['documents', 'rotate'] });
    },
    onError: (err) => {
      // تحذير إعادة استخدام الرقم له نافذة تأكيد خاصة، وما عداه رسالة خطأ نصية.
      const reuse = getNumberReuseWarning(err);
      if (reuse) setWarning(reuse);
      else setSaveError(getApiErrorMessage(err));
    },
  });
  const saving = saveMutation.isPending;

  const handleSave = (warningToken?: string) => {
    setSaveError('');
    setMessage('');
    if (saveMutation.isPending) return;
    saveMutation.mutate(warningToken);
  };

  if (!canRotate) {
    return (
      <div className="max-w-6xl mx-auto">
        <h2 className="text-2xl font-bold text-gray-800 mb-6">تدوير أرقام الأساس</h2>
        <div className="bg-white rounded-xl shadow p-8 text-center text-gray-500">
          لا تملك صلاحية تنفيذ هذا الإجراء
        </div>
      </div>
    );
  }

  return (
    <div className="max-w-6xl mx-auto">
      <div className="flex items-center justify-between mb-2 flex-wrap gap-3">
        <h2 className="text-2xl font-bold text-gray-800">تدوير أرقام الأساس</h2>
        <span className="text-sm font-medium text-emerald-900 bg-emerald-50 border border-emerald-200 rounded-lg px-3 py-1.5">
          سنة التدوير: {year}
        </span>
      </div>
      <p className="text-sm text-gray-600 mb-6">
        يعرض هذا الجدول الملفات المؤهلة للتدوير فقط: ملفات من سنوات سابقة لم تُدوَّر بعد لهذه
        السنة.
      </p>

      <div className="mb-4">
        <label htmlFor="rotation-side" className="sr-only">فلترة مرمم</label>
        <select
          id="rotation-side"
          name="side"
          value={side === 'restoration' ? 'مرمم' : ''}
          onChange={(e) => { setSide(e.target.value === 'مرمم' ? 'restoration' : ''); setPage(1); }}
          className="min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
        >
          <option value="">كل الملفات</option>
          <option value="مرمم">مرمم</option>
        </select>
      </div>

      {(saveError || loadError) && (
        <div
          role="alert"
          className="text-red-700 bg-red-50 border border-red-200 rounded-lg px-4 py-2 mb-4 flex items-center justify-between gap-3 flex-wrap"
        >
          <span>{saveError || loadError}</span>
          {loadError && !saveError && (
            <button
              type="button"
              onClick={() => { void rotationQuery.refetch(); }}
              className="min-h-11 px-4 rounded-lg border border-red-300 hover:bg-red-100 text-red-900 text-sm font-medium"
            >
              إعادة المحاولة
            </button>
          )}
        </div>
      )}
      {message && (
        <div className="text-emerald-700 bg-emerald-50 border border-emerald-200 rounded-lg px-4 py-2 mb-4">
          {message}
        </div>
      )}

      {loading && <div className="text-gray-500">جارِ التحميل...</div>}

      {!loading && data && (data.totalCount ?? 0) === 0 && !saveError && !loadError && (
        <div className="bg-white rounded-xl shadow p-8 text-center text-gray-500">
          لا توجد ملفات مؤهلة للتدوير
        </div>
      )}

      {rows.length > 0 && (
        <>
          {isMobile ? (
            <div className="flex flex-col gap-4">
              {rows.map((row) => (
                <article key={row.documentId} className="bg-white rounded-xl shadow p-4">
                  <div className="flex flex-wrap items-center gap-1.5 text-emerald-800 font-bold text-lg mb-1">
                    {fullName(row) || displayFileNumber(row) || row.court || `مستند ${row.documentId}`}
                    <RestorationBadge side={row.generalEntitySide} />
                  </div>
                  <div className="text-sm text-gray-600">
                    الدائرة: {row.court || '—'}
                  </div>
                  <div className="text-sm font-medium text-gray-800 mt-1">
                    رقم الملف: {displayFileNumber(row) || '—'} · نوعه: {row.fileType || '—'}
                  </div>
                  <div className="text-sm text-gray-600 mt-1">
                    الرقم السابق: {row.baseNumber || row.effectiveFileNumber || '—'}
                  </div>
                  <label className="block mt-3">
                    <span className="block text-sm text-gray-600 mb-1">رقم أساس {year} الجديد</span>
                    <input
                      value={values[row.documentId] ?? ''}
                      onChange={(e) =>
                        setValues((prev) => ({ ...prev, [row.documentId]: e.target.value }))
                      }
                      maxLength={50}
                      aria-label={`رقم أساس ${fullName(row) || row.documentId}`}
                      placeholder="رقم الأساس الجديد"
                      className="w-full border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-emerald-500 min-h-11"
                    />
                  </label>
                </article>
              ))}
            </div>
          ) : (
            <div className="bg-white rounded-xl shadow overflow-hidden">
              <table className="w-full text-sm">
                <thead className="bg-gray-50 text-emerald-900 font-bold">
                  <tr className="text-right">
                    <th className="px-4 py-3 w-[14%]">الدائرة</th>
                    <th className="px-4 py-3 w-[26%]">الاسم الثلاثي</th>
                    <th className="px-4 py-3 w-[16%]">رقم الملف</th>
                    <th className="px-4 py-3 w-[14%]">نوعه</th>
                    <th className="px-4 py-3 w-[30%]">رقم أساس {year}</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {rows.map((row) => (
                    <tr key={row.documentId} className="hover:bg-gray-50">
                      <td className="px-4 py-3">{row.court || '—'}</td>
                      <td className="px-4 py-3 font-medium text-gray-800">
                        <span className="inline-flex flex-wrap items-center gap-1.5">
                          {fullName(row) || displayFileNumber(row) || row.court || `مستند ${row.documentId}`}
                          <RestorationBadge side={row.generalEntitySide} />
                        </span>
                      </td>
                      <td className="px-4 py-3">{displayFileNumber(row)}</td>
                      <td className="px-4 py-3">{row.fileType || '—'}</td>
                      <td className="px-4 py-3">
                        <input
                          value={values[row.documentId] ?? ''}
                          onChange={(e) =>
                            setValues((prev) => ({ ...prev, [row.documentId]: e.target.value }))
                          }
                          maxLength={50}
                          aria-label={`رقم أساس ${fullName(row) || row.documentId}`}
                          placeholder="رقم الأساس الجديد"
                          className="w-full max-w-56 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-emerald-500 min-h-11"
                        />
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          <div className="flex items-center justify-between mt-4 text-sm text-gray-600 flex-wrap gap-2">
            <span>
              صفحة {data?.page ?? 1} من {data?.totalPages || 1} ({data?.totalCount ?? 0} نتيجة)
            </span>
            <div className="flex gap-2">
              <button
                type="button"
                // فشل الجلب يُعطّل التنقّل حتى لا ينتقل من صفحة معروضة إلى أخرى
                // بلا بياناتها (تخطّي صفحة بعد فشلها).
                disabled={page <= 1 || rotationQuery.isFetching || rotationQuery.isError}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
                className="px-3 py-1.5 border border-gray-300 rounded-lg disabled:opacity-40 hover:bg-gray-50 min-h-11"
              >
                السابق
              </button>
              <button
                type="button"
                disabled={
                  page >= (data?.totalPages ?? 1) ||
                  rotationQuery.isFetching ||
                  rotationQuery.isError
                }
                onClick={() => setPage((p) => Math.min(data?.totalPages ?? 1, p + 1))}
                className="px-3 py-1.5 border border-gray-300 rounded-lg disabled:opacity-40 hover:bg-gray-50 min-h-11"
              >
                التالي
              </button>
            </div>
          </div>

          <div className="flex items-center justify-end mt-4">
            <button
              type="button"
              onClick={() => void handleSave()}
              disabled={saving || changedEntries.length === 0}
              className="bg-emerald-800 hover:bg-emerald-700 text-white rounded-lg px-6 py-2.5 text-sm font-medium min-h-11 disabled:opacity-50"
            >
              {saving ? 'جارِ الحفظ...' : 'حفظ أرقام الأساس'}
            </button>
          </div>
        </>
      )}

      {warning && (
        <NumberReuseWarningModal
          message={warning.message}
          busy={saving}
          onCancel={() => setWarning(null)}
          onConfirm={() => void handleSave(warning.warningToken)}
        />
      )}
    </div>
  );
}
