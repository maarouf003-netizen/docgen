import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useTimeout } from '../hooks/useTimeout';
import { useBranchLawyers } from '../hooks/useBranchLawyers';

export default function TransferDocumentModal({
  documentId,
  currentOwnerId,
  onClose,
  onTransferred,
}: {
  documentId: number;
  currentOwnerId?: number | null;
  onClose: () => void;
  onTransferred?: () => void;
}) {
  const [targetId, setTargetId] = useState<number | ''>('');
  const [error, setError] = useState('');
  const [success, setSuccess] = useState('');

  useTimeout(onClose, success ? 700 : null);

  // `P6-01g/18`: قائمة المحامين من المفتاح المشترك مع نوافذ الاستئناف/التنبيهات.
  const lawyersQuery = useBranchLawyers();
  const queryClient = useQueryClient();
  const loading = lawyersQuery.isLoading;
  const fetchError = lawyersQuery.error;

  const eligible = lawyersQuery.lawyers.filter((l) => l.isActive && l.id !== currentOwnerId);

  const transferMutation = useMutation({
    mutationFn: async (lawyerId: number) => {
      await api.post(`/documents/${documentId}/transfer`, { targetLawyerId: lawyerId });
    },
    onSuccess: () => {
      // ملكية الملف وقوائم المالك تغيّرت: إبطال تفاصيل الملف والقائمة، وبلا
      // إبطال نطاق الإحصاءات/التنبيهات كله. الإبطال بادئة `detail` لا `exact`
      // بالمعرّف الرقمي: مفتاح صفحة الملف يبني المعرّف نصًا من `useParams`،
      // والمطابقة الرقمية لا تصيب المفتاح المخزَّن.
      void queryClient.invalidateQueries({ queryKey: ['documents', 'detail'] });
      void queryClient.invalidateQueries({ queryKey: ['documents', 'list'] });
      setSuccess('تم نقل الملف بنجاح');
      onTransferred?.();
    },
    onError: (cause) => setError(getApiErrorMessage(cause)),
  });
  const saving = transferMutation.isPending;

  const submit = () => {
    if (targetId === '') {
      setError('اختر المحامي المستهدف');
      return;
    }
    setError('');
    setSuccess('');
    transferMutation.mutate(Number(targetId));
  };

  return (
    <div
      className="fixed inset-0 bg-black/50 flex items-center justify-center z-50 p-4"
      dir="rtl"
      role="dialog"
      aria-modal="true"
      aria-label="نقل الملف"
    >
      <div className="bg-white rounded-xl shadow-xl w-full max-w-md">
        <div className="flex items-center justify-between px-5 py-4 border-b border-gray-200">
          <h3 className="text-lg font-bold text-gray-800">نقل الملف إلى محامٍ آخر</h3>
          <button
            onClick={onClose}
            className="text-gray-400 hover:text-gray-600 text-xl leading-none px-2 min-h-11"
            aria-label="إغلاق"
          >
            ×
          </button>
        </div>

        <div className="px-5 py-4">
          {loading && <p className="text-gray-500">جارِ تحميل المحامين...</p>}

          {/* «لا يوجد محامون» لا تُقال عند فشل الجلب: الفشل حالة قراءة لا دليل فراغ. */}
          {!loading && !fetchError && eligible.length === 0 && (
            <p className="text-gray-500">لا يوجد محامون مفعّلون آخرون في فرعك للنقل إليهم</p>
          )}

          {!loading && eligible.length > 0 && (
            <>
              <label htmlFor="transfer-target" className="block text-xs font-medium text-gray-600 mb-1">المحامي المستهدف</label>
              <select
                id="transfer-target"
                value={targetId}
                onChange={(e) => {
                  setTargetId(e.target.value === '' ? '' : Number(e.target.value));
                  setError('');
                }}
                className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white focus:outline-none focus:ring-2 focus:ring-emerald-500"
              >
                <option value="">اختر المحامي...</option>
                {eligible.map((l) => (
                  <option key={l.id} value={l.id}>{l.fullName}</option>
                ))}
              </select>
            </>
          )}

          {(error || fetchError) && (
        <div className="mt-3 space-y-2">
          <p className="text-red-600 text-sm" role="alert">{error || fetchError}</p>
          {fetchError ? (
            <button
              type="button"
              onClick={lawyersQuery.refetch}
              className="min-h-11 rounded-lg border border-gray-300 px-4 text-sm font-medium text-gray-700 hover:bg-gray-50 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-600"
            >
              إعادة المحاولة
            </button>
          ) : null}
        </div>
      )}
          {success && <p className="text-emerald-700 text-sm mt-3">{success}</p>}

          <div className="mt-5 flex flex-wrap gap-2">
            <button
              onClick={submit}
              disabled={saving || loading || eligible.length === 0}
              className="bg-emerald-800 hover:bg-emerald-700 disabled:opacity-50 text-white rounded-lg px-4 py-2 text-sm min-h-11"
            >
              {saving ? 'جارِ النقل...' : 'نقل الملف'}
            </button>
            <button
              onClick={onClose}
              className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 min-h-11"
            >
              إلغاء
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}
