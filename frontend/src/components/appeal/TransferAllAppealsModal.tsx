import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../../api/client';
import { useBranchLawyers } from '../../hooks/useBranchLawyers';

/**
 * نقل كل استئنافات محامٍ إلى محامٍ آخر ضمن الفرع — رئيس القسم.
 * آلة خطوتين على نمط نقل الملفات: اختيار وعدّاد معاينة، ثم تأكيد نهائي أحمر
 * لا يُتراجع عنه (فعل خطر يتطلب تأكيدًا صريحًا).
 */
export default function TransferAllAppealsModal({
  onClose,
  onTransferred,
}: {
  onClose: () => void;
  onTransferred: (count: number) => void;
}) {
  // `P6-01g/18`: قائمة المحامين من المفتاح المشترك (لا طلب مكرر عند فتح النافذة
  // بعد نافذة الإسناد/صفحة التنبيهات خلال `staleTime`).
  const lawyersQuery = useBranchLawyers();
  const queryClient = useQueryClient();

  const [sourceId, setSourceId] = useState('');
  const [targetId, setTargetId] = useState('');
  const [step, setStep] = useState<1 | 2>(1);
  const [count, setCount] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  const countMutation = useMutation({
    mutationFn: async (source: string) => {
      const response = await api.get<{ count: number }>(`/appeals/owner/${source}/count`);
      return typeof response.data?.count === 'number' ? response.data.count : 0;
    },
    onSuccess: (value) => {
      setCount(value);
      setStep(2);
    },
    onError: (cause) => setError(getApiErrorMessage(cause)),
  });

  const transferMutation = useMutation({
    mutationFn: async (payload: { source: number; target: number }) => {
      const response = await api.post<{ transferredCount: number }>('/appeals/transfer-all', {
        sourceLawyerId: payload.source,
        targetLawyerId: payload.target,
      });
      return response.data?.transferredCount ?? 0;
    },
    onSuccess: (transferred) => {
      // النقل الجماعي يغيّر مالك استئنافات كثيرة ومفاتيحها المرئية، فيُبطل نطاق
      // القائمة (والشرائح المشتقة من التنبيهات) لا تفاصيل استئناف واحد.
      void queryClient.invalidateQueries({ queryKey: ['appeals', 'list'] });
      void queryClient.invalidateQueries({ queryKey: ['alerts', 'feed'] });
      onTransferred(transferred);
    },
    onError: (cause) => {
      setError(getApiErrorMessage(cause));
      setStep(1);
    },
  });

  const busy = countMutation.isPending || transferMutation.isPending;
  const lawyers = lawyersQuery.lawyers.filter((l) => l.isActive);
  const sourceName = lawyers.find((l) => String(l.id) === sourceId)?.fullName ?? '';
  const targetName = lawyers.find((l) => String(l.id) === targetId)?.fullName ?? '';

  const loadCount = () => {
    setError(null);
    if (!sourceId || !targetId) {
      setError('اختر المحامي المصدر والمحامي المستهدف');
      return;
    }
    if (sourceId === targetId) {
      setError('لا يمكن النقل إلى المحامي نفسه');
      return;
    }
    countMutation.mutate(sourceId);
  };

  const confirmTransfer = () => {
    setError(null);
    transferMutation.mutate({ source: Number(sourceId), target: Number(targetId) });
  };

  const fieldCls =
    'w-full border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white text-gray-800 focus:outline-none focus:ring-2 focus:ring-brand-500 min-h-11';
  const activeLawyers = lawyers.filter((l) => String(l.id) !== sourceId);

  return (
    <div
      dir="rtl"
      role="dialog"
      aria-modal="true"
      aria-label="نقل كل استئنافات محامٍ"
      className="fixed inset-0 bg-black/50 flex items-center justify-center z-50 p-4 overscroll-contain"
    >
      <div className="bg-white rounded-xl shadow-xl w-full max-w-md">
        <div className="flex justify-between items-center px-5 py-4 border-b border-gray-200">
          <h3 className="text-lg font-bold text-brand-800">نقل استئنافات محامٍ</h3>
          <button
            type="button"
            onClick={onClose}
            aria-label="إغلاق"
            disabled={busy}
            className="text-gray-500 hover:text-gray-700 hover:bg-gray-100 rounded-lg w-11 h-11 inline-flex items-center justify-center text-xl focus:outline-none focus:ring-2 focus:ring-brand-500"
          >
            ×
          </button>
        </div>

        <div className="px-5 py-4 space-y-4">
          {error && (
            <div role="alert" className="bg-danger-50 border border-danger-200 rounded-lg px-4 py-3 text-sm text-danger-700">
              {error}
            </div>
          )}
          {lawyersQuery.isLoading ? (
            <p className="text-gray-500 text-sm" role="status">جارِ التحميل…</p>
          ) : lawyersQuery.error ? (
            <div className="space-y-2">
              <p role="alert" className="text-sm text-danger-700">{lawyersQuery.error}</p>
              <button
                type="button"
                onClick={lawyersQuery.refetch}
                className="min-h-11 rounded-lg border border-gray-300 px-4 text-sm font-medium text-gray-700 hover:bg-gray-50 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-600"
              >
                إعادة المحاولة
              </button>
            </div>
          ) : (
            <>
              <div>
                <label htmlFor="transfer-source" className="block text-sm font-medium text-gray-700 mb-1">من المحامي</label>
                <select
                  id="transfer-source"
                  value={sourceId}
                  onChange={(e) => { setSourceId(e.target.value); setStep(1); setCount(null); }}
                  disabled={busy || step === 2}
                  className={fieldCls}
                >
                  <option value="">اختر المحامي المصدر…</option>
                  {lawyers.map((l) => (
                    <option key={l.id} value={l.id}>{l.fullName}</option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="transfer-target" className="block text-sm font-medium text-gray-700 mb-1">إلى المحامي</label>
                <select
                  id="transfer-target"
                  value={targetId}
                  onChange={(e) => { setTargetId(e.target.value); setStep(1); setCount(null); }}
                  disabled={busy || step === 2}
                  className={fieldCls}
                >
                  <option value="">اختر المحامي المستهدف…</option>
                  {activeLawyers.map((l) => (
                    <option key={l.id} value={l.id}>{l.fullName}</option>
                  ))}
                </select>
              </div>

              {step === 2 && (
                <div role="status" className="rounded-lg border border-warning-200 bg-warning-50 px-4 py-3 text-sm text-warning-900">
                  سيتم نقل <span className="font-bold tabular-nums">{count}</span> استئنافًا من{' '}
                  <span className="font-semibold">{sourceName}</span> إلى{' '}
                  <span className="font-semibold">{targetName}</span>.
                  <span className="block text-xs mt-1">تُنقل الاستئنافات المنظورة فقط — وضمن نطاقك (دوائرك) حصرًا، والباقي يبقى لأصحابه.</span>
                </div>
              )}

              {step === 2 ? (
                <>
                  <div className="rounded-lg border border-danger-200 bg-danger-50 px-4 py-3 text-sm text-danger-800">
                    لا يمكن التراجع عن هذه العملية. ستنتقل متابعة جميع الاستئنافات المذكورة إلى المحامي المستهدف.
                  </div>
                  <div className="flex gap-2 flex-wrap">
                    <button
                      type="button"
                      onClick={confirmTransfer}
                      disabled={busy}
                      className="bg-danger-700 hover:bg-danger-600 disabled:opacity-60 text-white rounded-lg px-5 py-2 text-sm font-medium min-h-11 focus:outline-none focus:ring-2 focus:ring-danger-400"
                    >
                      {busy ? 'جارٍ النقل…' : 'تأكيد النقل النهائي'}
                    </button>
                    <button
                      type="button"
                      onClick={() => { setStep(1); setCount(null); }}
                      disabled={busy}
                      className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 min-h-11"
                    >
                      رجوع
                    </button>
                  </div>
                </>
              ) : (
                <div className="flex gap-2 pt-1">
                  <button
                    type="button"
                    onClick={loadCount}
                    disabled={busy || !sourceId || !targetId}
                    className="bg-gray-800 hover:bg-gray-700 disabled:opacity-60 text-white rounded-lg px-5 py-2 text-sm font-medium min-h-11 focus:outline-none focus:ring-2 focus:ring-brand-400"
                  >
                    {busy ? 'جارٍ الحساب…' : 'متابعة'}
                  </button>
                  <button
                    type="button"
                    onClick={onClose}
                    disabled={busy}
                    className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 min-h-11"
                  >
                    إلغاء
                  </button>
                </div>
              )}
            </>
          )}
        </div>
      </div>
    </div>
  );
}
