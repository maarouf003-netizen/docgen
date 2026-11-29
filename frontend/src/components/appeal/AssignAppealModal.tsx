import { useEffect, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../../api/client';
import { useAuth } from '../../auth/useAuth';
import { useBranchLawyers } from '../../hooks/useBranchLawyers';
import type { AppealDto } from '../../types';

/**
 * إسناد الاستئناف إلى محامي الفرع (أو نقله بينهم) — رئيس القسم:
 * قائمة المحامين المفعلين في فرعه فقط، وبعد النجاح يُشعَر المحامي تلقائيًا من الخلفية.
 */
export default function AssignAppealModal({
  appeal,
  mode,
  onClose,
  onDone,
}: {
  appeal: AppealDto;
  /** assign: إسناد أول؛ transfer: نقل من المحامي الحالي. */
  mode: 'assign' | 'transfer';
  onClose: () => void;
  onDone: (lawyerName: string) => void;
}) {
  const { user } = useAuth();
  // `P6-01g/18`: مفتاح مشترك مع صفحة التنبيهات ونافذة النقل الجماعي.
  const lawyersQuery = useBranchLawyers();
  const queryClient = useQueryClient();

  const [targetId, setTargetId] = useState('');
  const [error, setError] = useState<string | null>(null);

  // رئيس القسم يختار من محامي فرعه فقط (الخلفية تتحقق أيضًا).
  const options = lawyersQuery.lawyers.filter(
    (l) => l.isActive && l.branchId === user?.branchId && l.id !== appeal.assignedLawyerId,
  );

  // الفعل عبر `useMutation`: إبطال دقيق لقائمة الاستئنافات وتفاصيل هذا الاستئناف
  // بعد النجاح، وبلا جلب مكرر عند إعادة الفتح (`staleTime` المشترك للقائمة).
  const assignMutation = useMutation({
    mutationFn: async () => {
      const isTransfer = mode === 'transfer';
      const response = await api.post<AppealDto>(
        isTransfer ? `/appeals/${appeal.id}/transfer` : `/appeals/${appeal.id}/assign`,
        isTransfer
          ? { targetLawyerId: Number(targetId) }
          : { assignedLawyerId: Number(targetId) },
      );
      return response.data;
    },
    onSuccess: (data) => {
      void queryClient.invalidateQueries({ queryKey: ['appeals', 'list'] });
      // بادئة التفاصيل لا `exact` بالمعرّف الرقمي: مفتاح صفحة الاستئناف يبني
      // المعرّف نصًا من `useParams`، فالمطابقة الرقمية لا تصيب المخزَّن.
      void queryClient.invalidateQueries({ queryKey: ['appeals', 'detail'] });
      onDone(data?.assignedLawyerName ?? 'المحامي المختص');
    },
    onError: (cause) => setError(getApiErrorMessage(cause)),
  });
  const saving = assignMutation.isPending;

  useEffect(() => {
    if (!targetId && options.length > 0) {
      setTargetId(String(options[0].id));
    }
  }, [options, targetId]);

  const submit = (e: React.FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    if (!targetId) {
      setError('اختر المحامي المختص');
      return;
    }
    assignMutation.mutate();
  };

  const fieldCls =
    'w-full border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white text-gray-800 focus:outline-none focus:ring-2 focus:ring-emerald-500 min-h-11';

  return (
    <div
      dir="rtl"
      role="dialog"
      aria-modal="true"
      aria-label={mode === 'assign' ? 'إسناد الاستئناف لمحامٍ' : 'نقل الاستئناف لمحامٍ آخر'}
      className="fixed inset-0 bg-black/50 flex items-center justify-center z-50 p-4 overscroll-contain"
    >
      <div className="bg-white rounded-xl shadow-xl w-full max-w-md">
        <div className="flex justify-between items-center px-5 py-4 border-b border-gray-200">
          <h3 className="text-lg font-bold text-emerald-800">
            {mode === 'assign' ? 'إسناد الاستئناف لمحامٍ' : 'نقل الاستئناف لمحامٍ آخر'}
          </h3>
          <button
            type="button"
            onClick={onClose}
            aria-label="إغلاق"
            disabled={saving}
            className="text-gray-500 hover:text-gray-700 hover:bg-gray-100 rounded-lg w-11 h-11 inline-flex items-center justify-center text-xl focus:outline-none focus:ring-2 focus:ring-emerald-500"
          >
            ×
          </button>
        </div>

        <form onSubmit={submit} noValidate className="px-5 py-4 space-y-4">
          {error && (
            <div role="alert" className="bg-red-50 border border-red-200 rounded-lg px-4 py-3 text-sm text-red-700">
              {error}
            </div>
          )}
          {mode === 'transfer' && (
            <p className="text-sm text-gray-600">
              المحامي الحالي: <span className="font-medium">{appeal.assignedLawyerName ?? '—'}</span>
            </p>
          )}
          <div>
            <label htmlFor="assign-lawyer" className="block text-sm font-medium text-gray-700 mb-1">
              المحامي المختص للمتابعة
            </label>
            {lawyersQuery.isLoading ? (
              <p className="text-gray-500 text-sm" role="status">جارِ التحميل…</p>
            ) : lawyersQuery.error ? (
              <div className="space-y-2">
                <p role="alert" className="text-sm text-red-700">{lawyersQuery.error}</p>
                <button
                  type="button"
                  onClick={lawyersQuery.refetch}
                  className="min-h-11 rounded-lg border border-gray-300 px-4 text-sm font-medium text-gray-700 hover:bg-gray-50 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-600"
                >
                  إعادة المحاولة
                </button>
              </div>
            ) : (
              <select id="assign-lawyer" value={targetId} onChange={(e) => setTargetId(e.target.value)} className={fieldCls}>
                <option value="">اختر المحامي…</option>
                {options.map((l) => (
                  <option key={l.id} value={l.id}>
                    {l.fullName}
                  </option>
                ))}
              </select>
            )}
          </div>

          {saving ? (
            <p role="status" className="text-sm text-gray-500">جارٍ التنفيذ…</p>
          ) : (
            <div className="flex gap-2 pt-1">
              <button
                type="submit"
                disabled={saving || !targetId}
                className="bg-emerald-800 hover:bg-emerald-700 disabled:opacity-60 text-white rounded-lg px-5 py-2 text-sm font-medium min-h-11 focus:outline-none focus:ring-2 focus:ring-emerald-500"
              >
                {mode === 'assign' ? 'إسناد' : 'نقل'}
              </button>
              <button
                type="button"
                onClick={onClose}
                disabled={saving}
                className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 min-h-11"
              >
                إلغاء
              </button>
            </div>
          )}
        </form>
      </div>
    </div>
  );
}
