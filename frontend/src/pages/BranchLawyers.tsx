import { useEffect, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { isHeadOrSubHeadRole } from '../auth/roles';
import { MIN_PASSWORD_LENGTH } from '../utils/passwordPolicy';
import TransferAllFilesModal from '../components/TransferAllFilesModal';
import { useIsMobile } from '../hooks/useMediaQuery';
import type { BranchDto, LawyerListItem } from '../types';

export default function BranchLawyers() {
  const { user } = useAuth();
  const isAdmin = user?.role === 'admin';
  const isHeadOrSubHead = isHeadOrSubHeadRole(user?.role);
  const isSubHead = user?.role === 'subhead';
  const isMobile = useIsMobile();

  const queryClient = useQueryClient();
  const [branchId, setBranchId] = useState<number | null>(null);
  const [actionError, setActionError] = useState('');

  const [showForm, setShowForm] = useState(false);
  const [fullName, setFullName] = useState('');
  const [password, setPassword] = useState('');
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState('');

  const [busyId, setBusyId] = useState<number | null>(null);
  const [transferSource, setTransferSource] = useState<LawyerListItem | null>(null);

  const [editing, setEditing] = useState<LawyerListItem | null>(null);
  const [editFullName, setEditFullName] = useState('');
  const [editPassword, setEditPassword] = useState('');
  const [editSaving, setEditSaving] = useState(false);
  const [editError, setEditError] = useState('');

  // `P6-01g/2` — الفروع/المحامون عبر TanStack Query: مفتاح المحامين يحمل الوضع
  // والفرع، فلا تظهر صفوف فرع سابق عند تبديله، ويُبطَل بعد كل كتابة بدل `load()`.
  const branchesQuery = useQuery({
    queryKey: ['branches'],
    enabled: isAdmin,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<BranchDto[]>('/branches', { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const branches = branchesQuery.data ?? [];
  const effectiveBranchId = isAdmin ? (branchId ?? branches[0]?.id ?? null) : null;

  const lawyersQuery = useQuery({
    queryKey: ['branch-lawyers', isSubHead ? 'mine' : 'branch', isAdmin ? effectiveBranchId : null],
    enabled: !isAdmin || branchesQuery.isSuccess,
    queryFn: async ({ signal }) => {
      // صفحة الإدارة تعرض كل محامي النطاق (§5.4 `mode=branch`) لرئيس القسم/المشرف،
      // ورئيس الشعبة `mode=mine` لأن نطاق الكتابة أصبح شعبته فقط (W2/B3).
      const params: Record<string, unknown> = { mode: isSubHead ? 'mine' : 'branch' };
      if (isAdmin && effectiveBranchId) params.branchId = effectiveBranchId;
      const { data } = await api.get<LawyerListItem[]>('/users/lawyers', { params, signal });
      return Array.isArray(data) ? data : [];
    },
  });

  const lawyers = lawyersQuery.data ?? [];
  const branchesError = branchesQuery.isError ? getApiErrorMessage(branchesQuery.error) : '';
  // فشل الفروع يوقف الانتظار ويعرض خطأً قابلًا لإعادة المحاولة — لا «جارِ التحميل» أبدية.
  const loading =
    (isAdmin && branchesQuery.isPending) || (!(isAdmin && branchesQuery.isError) && lawyersQuery.isPending);
  // خطأ إعادة الجلب لا يُخفي آخر صفوف ناجحة؛ خطأ الجلب الأول لا يدّعي «لا يوجد محامون».
  const listError = lawyersQuery.isError ? getApiErrorMessage(lawyersQuery.error) : '';
  const error = actionError || branchesError || listError;

  // خطأ فعل قديم لا يبقى بعد نجاح إعادة جلب/تبديل فرع.
  useEffect(() => {
    setActionError('');
  }, [lawyersQuery.dataUpdatedAt, effectiveBranchId]);

  const invalidateLawyerWrites = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: ['branch-lawyers'] }),
      queryClient.invalidateQueries({ queryKey: ['users'] }),
    ]);

  const createLawyer = useMutation({
    mutationFn: (payload: { username: string; fullName: string; password: string; branchId: number | null }) =>
      api.post('/users/lawyers', payload),
    onSuccess: invalidateLawyerWrites,
  });
  const toggleLawyer = useMutation({
    mutationFn: ({ id, isActive }: { id: number; isActive: boolean }) =>
      api.patch(`/users/${id}/active`, { isActive }),
    onSuccess: invalidateLawyerWrites,
  });
  const updateLawyer = useMutation({
    mutationFn: ({ id, payload }: { id: number; payload: { fullName: string; password: string | null; version?: number } }) =>
      api.put(`/users/lawyers/${id}`, payload),
    onSuccess: invalidateLawyerWrites,
  });

  const resetForm = () => {
    setFullName('');
    setPassword('');
    setFormError('');
    setShowForm(false);
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!fullName.trim()) {
      setFormError('الاسم الثلاثي مطلوب');
      return;
    }
    if (password.length < MIN_PASSWORD_LENGTH) {
      setFormError(`كلمة المرور يجب أن تكون ${MIN_PASSWORD_LENGTH} أحرف على الأقل`);
      return;
    }

    setSaving(true);
    setFormError('');
    try {
      const name = fullName.trim();
      await createLawyer.mutateAsync({
        username: name,
        fullName: name,
        password,
        branchId: isAdmin ? effectiveBranchId : null,
      });
      resetForm();
    } catch (err) {
      setFormError(getApiErrorMessage(err));
    } finally {
      setSaving(false);
    }
  };

  const toggleActive = async (lawyer: LawyerListItem) => {
    if (!window.confirm(`هل أنت متأكد من ${lawyer.isActive ? 'إيقاف' : 'تفعيل'} ${lawyer.fullName}؟`)) return;
    setBusyId(lawyer.id);
    setActionError('');
    try {
      await toggleLawyer.mutateAsync({ id: lawyer.id, isActive: !lawyer.isActive });
    } catch (err) {
      setActionError(getApiErrorMessage(err));
    } finally {
      setBusyId(null);
    }
  };

  const activeCount = lawyers.filter((l) => l.isActive).length;

  const openEdit = (l: LawyerListItem) => {
    setEditing(l);
    setEditFullName(l.fullName);
    setEditPassword('');
    setEditError('');
  };

  const closeEdit = () => {
    setEditing(null);
    setEditPassword('');
    setEditError('');
  };

  const saveEdit = async () => {
    if (!editing) return;
    if (!editFullName.trim()) {
      setEditError('الاسم الثلاثي مطلوب');
      return;
    }
    if (editPassword && editPassword.length < MIN_PASSWORD_LENGTH) {
      setEditError(`كلمة المرور الجديدة يجب أن تكون ${MIN_PASSWORD_LENGTH} أحرف على الأقل`);
      return;
    }

    setEditSaving(true);
    setEditError('');
    try {
      await updateLawyer.mutateAsync({
        id: editing.id,
        payload: {
          fullName: editFullName.trim(),
          password: editPassword || null,
          version: editing.version,
        },
      });
      closeEdit();
    } catch (err) {
      setEditError(getApiErrorMessage(err));
    } finally {
      setEditSaving(false);
    }
  };

  return (
    <div className="max-w-4xl mx-auto">
      <h2 className="text-2xl font-bold text-gray-800 mb-6">محامو الفرع</h2>

      {isAdmin && (
        <div className="bg-white rounded-xl shadow p-4 mb-4 flex flex-col sm:flex-row sm:items-center gap-3">
          <label htmlFor="branch-filter" className="text-sm text-gray-600">الفرع</label>
          <select
            id="branch-filter"
            value={effectiveBranchId ?? ''}
            onChange={(e) => setBranchId(e.target.value ? Number(e.target.value) : null)}
            className="border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 flex-1 min-h-11"
          >
            {branches.map((b) => (
              <option key={b.id} value={b.id}>{b.name}</option>
            ))}
          </select>
        </div>
      )}

      <div className="bg-white rounded-xl shadow p-4 mb-4 flex flex-wrap items-center justify-between gap-3">
        <div className="text-sm text-gray-600">
          {loading ? 'جارِ التحميل...' : `${lawyers.length} محامٍ (${activeCount} مفعّل)`}
        </div>
        <button
          onClick={() => setShowForm((v) => !v)}
          className="bg-emerald-800 hover:bg-emerald-700 text-white rounded-lg px-4 py-2 text-sm min-h-11"
        >
          {showForm ? 'إلغاء' : '+ إضافة محامٍ'}
        </button>
      </div>

      {showForm && (
        <form
          onSubmit={submit}
          className="bg-white rounded-xl shadow p-4 mb-4 grid sm:grid-cols-2 gap-4"
        >
          <div className="sm:col-span-2">
            <label htmlFor="lawyer-fullname" className="block text-xs font-medium text-gray-600 mb-1">الاسم الثلاثي (اسم الدخول)</label>
            <input
              id="lawyer-fullname"
              value={fullName}
              onChange={(e) => setFullName(e.target.value)}
              placeholder="مثال: محمد أحمد علي"
              className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-emerald-500"
            />
          </div>
          <div className="sm:col-span-2">
            <label htmlFor="lawyer-password" className="block text-xs font-medium text-gray-600 mb-1">كلمة المرور ({MIN_PASSWORD_LENGTH} أحرف على الأقل)</label>
            <input
              id="lawyer-password"
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-emerald-500"
            />
          </div>
          {formError && <p className="text-red-600 text-sm sm:col-span-2">{formError}</p>}
          <div className="sm:col-span-2 flex gap-2">
            <button
              type="submit"
              disabled={saving}
              className="bg-emerald-800 hover:bg-emerald-700 disabled:opacity-50 text-white rounded-lg px-4 py-2 text-sm min-h-11"
            >
              {saving ? 'جارِ الحفظ...' : 'حفظ المحامي'}
            </button>
          </div>
        </form>
      )}

      {error && (
        <div className="text-red-600 mb-4 flex flex-wrap items-center gap-3" role="alert">
          <span>{error}</span>
          {branchesError && (
            <button
              type="button"
              onClick={() => void branchesQuery.refetch()}
              className="border border-red-300 text-red-700 hover:bg-red-50 rounded-lg px-3 py-1.5 text-xs min-h-11"
            >
              إعادة المحاولة
            </button>
          )}
        </div>
      )}

      <div className="bg-white rounded-xl shadow overflow-hidden">
        {!isMobile && (
          <table className="w-full text-sm">
            <thead className="bg-gray-50 text-gray-600">
              <tr className="text-right">
                <th className="px-4 py-3">الاسم</th>
                <th className="px-4 py-3">اسم المستخدم</th>
                <th className="px-4 py-3">الفرع</th>
                <th className="px-4 py-3">الحالة</th>
                <th className="px-4 py-3">إجراء</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {lawyers.map((l) => (
                <tr key={l.id} className="hover:bg-gray-50">
                  <td className="px-4 py-3 font-medium text-gray-800">{l.fullName}</td>
                  <td className="px-4 py-3">{l.username}</td>
                  <td className="px-4 py-3">{l.branchName || '—'}</td>
                  <td className="px-4 py-3">
                    <span
                      className={`inline-block rounded-full px-2 py-0.5 text-xs ${
                        l.isActive ? 'bg-emerald-100 text-emerald-800' : 'bg-gray-200 text-gray-600'
                      }`}
                    >
                      {l.isActive ? 'مفعّل' : 'موقوف'}
                    </span>
                  </td>
                  <td className="px-4 py-3">
                    <div className="flex flex-wrap gap-2">
                      <button
                        onClick={() => openEdit(l)}
                        className="text-sky-700 hover:bg-sky-50 rounded-lg px-3 py-1.5 text-xs min-h-11"
                      >
                        تعديل
                      </button>
                      {isHeadOrSubHead && (
                        <button
                          onClick={() => setTransferSource(l)}
                          className="bg-indigo-50 text-indigo-700 hover:bg-indigo-100 rounded-lg px-3 py-1.5 text-xs min-h-11"
                        >
                          نقل كامل ملفاته
                        </button>
                      )}
                      <button
                        onClick={() => toggleActive(l)}
                        disabled={busyId === l.id}
                        className={`rounded-lg px-3 py-1.5 text-xs min-h-11 ${
                          l.isActive
                            ? 'bg-red-50 text-red-700 hover:bg-red-100'
                            : 'bg-emerald-50 text-emerald-700 hover:bg-emerald-100'
                        }`}
                      >
                        {busyId === l.id ? 'جارٍ...' : l.isActive ? 'إيقاف' : 'تفعيل'}
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
              {!loading && !error && lawyers.length === 0 && (
                <tr>
                  <td colSpan={5} className="px-4 py-8 text-center text-gray-400">لا يوجد محامون</td>
                </tr>
              )}
            </tbody>
          </table>
        )}

        {isMobile && (
          <div className="divide-y divide-gray-100">
            {!loading && !error && lawyers.length === 0 && (
              <div className="px-4 py-8 text-center text-gray-400">لا يوجد محامون</div>
            )}
            {lawyers.map((l) => (
              <div key={l.id} className="p-4">
                <div className="flex items-start justify-between gap-3">
                  <div className="font-bold text-gray-800">{l.fullName}</div>
                  <span
                    className={`rounded-full px-2 py-0.5 text-xs ${
                      l.isActive ? 'bg-emerald-100 text-emerald-800' : 'bg-gray-200 text-gray-600'
                    }`}
                  >
                    {l.isActive ? 'مفعّل' : 'موقوف'}
                  </span>
                </div>
                <div className="text-sm text-gray-600 mt-1">
                  {l.username}
                  {l.branchName ? <span className="text-gray-400"> · {l.branchName}</span> : null}
                </div>
                <div className="mt-3 flex flex-wrap gap-2">
                  <button
                    onClick={() => openEdit(l)}
                    className="rounded-lg px-3 py-2 text-xs min-h-11 text-sky-700 hover:bg-sky-50"
                  >
                    تعديل
                  </button>
                  {isHeadOrSubHead && (
                    <button
                      onClick={() => setTransferSource(l)}
                      className="rounded-lg px-3 py-2 text-xs min-h-11 bg-indigo-50 text-indigo-700 hover:bg-indigo-100"
                    >
                      نقل كامل ملفاته
                    </button>
                  )}
                  <button
                    onClick={() => toggleActive(l)}
                    disabled={busyId === l.id}
                    className={`rounded-lg px-3 py-2 text-xs min-h-11 ${
                      l.isActive
                        ? 'bg-red-50 text-red-700 hover:bg-red-100'
                        : 'bg-emerald-50 text-emerald-700 hover:bg-emerald-100'
                    }`}
                  >
                    {busyId === l.id ? 'جارٍ...' : l.isActive ? 'إيقاف الحساب' : 'تفعيل الحساب'}
                  </button>
                </div>
              </div>
            ))}
          </div>
          )}
        </div>

        {editing && (
          <div
            className="fixed inset-0 bg-black/50 flex items-center justify-center z-50 p-4"
            dir="rtl"
            role="dialog"
            aria-modal="true"
            aria-label="تعديل محامٍ"
          >
            <div className="bg-white rounded-xl shadow-xl w-full max-w-lg max-h-[85vh] overflow-y-auto p-5">
              <div className="flex items-center justify-between mb-4">
                <h3 className="text-lg font-bold text-gray-800">تعديل محامٍ</h3>
                <button
                  onClick={closeEdit}
                  className="text-gray-400 hover:text-gray-600 text-xl leading-none px-2 min-h-11"
                  aria-label="إغلاق"
                >
                  ×
                </button>
              </div>

              <div className="grid sm:grid-cols-2 gap-4">
                <div className="sm:col-span-2">
                  <label htmlFor="edit-lawyer-fullname" className="block text-xs font-medium text-gray-600 mb-1">الاسم الثلاثي (اسم الدخول)</label>
                  <input
                    id="edit-lawyer-fullname"
                    value={editFullName}
                    onChange={(e) => setEditFullName(e.target.value)}
                    autoComplete="off"
                    className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-emerald-500"
                  />
                  <p className="text-[11px] text-gray-400 mt-1">تعديل الاسم يحدّث اسم الدخول تلقائياً.</p>
                </div>
                <div className="sm:col-span-2">
                  <label htmlFor="edit-lawyer-password" className="block text-xs font-medium text-gray-600 mb-1">كلمة مرور جديدة (اختياري)</label>
                  <input
                    id="edit-lawyer-password"
                    type="password"
                    value={editPassword}
                    onChange={(e) => setEditPassword(e.target.value)}
                    placeholder="اتركها فارغة للإبقاء"
                    autoComplete="new-password"
                    className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-emerald-500"
                  />
                </div>
              </div>

              {editError && <p className="text-red-600 text-sm mt-3">{editError}</p>}

              <div className="mt-5 flex flex-wrap gap-2">
                <button
                  onClick={saveEdit}
                  disabled={editSaving}
                  className="bg-emerald-800 hover:bg-emerald-700 disabled:opacity-50 text-white rounded-lg px-4 py-2 text-sm min-h-11"
                >
                  {editSaving ? 'جارِ الحفظ...' : 'حفظ التعديل'}
                </button>
                <button
                  onClick={closeEdit}
                  className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 min-h-11"
                >
                  إلغاء
                </button>
              </div>
            </div>
          </div>
        )}

        {transferSource && (
          <TransferAllFilesModal
            sourceLawyer={transferSource}
            lawyers={lawyers}
            onClose={() => setTransferSource(null)}
            onTransferred={() => void queryClient.invalidateQueries({ queryKey: ['branch-lawyers'] })}
          />
        )}
      </div>
  );
}