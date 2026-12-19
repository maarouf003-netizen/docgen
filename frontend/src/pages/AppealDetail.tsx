import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { isHeadOrSubHeadRole } from '../auth/roles';
import { sanitizeRichText } from '../utils/richText';
import { appealStatusBadge } from '../utils/appealStatus';
import AppealDetailsBody from '../components/appeal/AppealDetailsBody';
import AppealActionsModal from '../components/appeal/AppealActionsModal';
import AppealRegistrationModal from '../components/appeal/AppealRegistrationModal';
import DecideAppealModal from '../components/appeal/DecideAppealModal';
import StrikeAppealModal from '../components/appeal/StrikeAppealModal';
import AssignAppealModal from '../components/appeal/AssignAppealModal';
import AppealRotationModal from '../components/appeal/AppealRotationModal';
import type { AppealDto, DocumentResponse } from '../types';

/**
 * صفحة تفاصيل الاستئناف للمتابع: بطاقة تفاصيل الاستئناف كاملة، وبطاقة إجراءات
 * وملاحظات الاستئناف (الإدخال الجديد)، وبطاقة إجراءات وملاحظات الملف الأساس
 * للقراءة فقط — مع أزرار القيد والحسم والشطب للمحامي المتابع.
 */
export default function AppealDetail() {
  const { id } = useParams();
  const { user } = useAuth();
  const queryClient = useQueryClient();

  // `P6-01g/12` — استعلاما الهوية المفردة عبر `TanStack Query`: مفتاح الاستئناف
  // يحمل `id` والمفتاح أعلاه، فلا يُعرض كيان سابق تحت عنوان جديد.
  // مفتاح الملف الأساسي هنا **خاص بالاستئناف** (`['appeals','base-document', id]`)
  // عمدًا: هذا المخزَّن يحمل استجابة `/documents/{id}` الخام، بينما صفحات الملف
  // (`DocumentView`/`FileCorrespondence`) تُطبِّعها عبر `normalizeDocumentResponse`
  // عند حدّ الثقة — فمشاركة المفتاح قبل توحيد التطبيع تُخزن شكلين تحت مفتاح واحد.
  // يُوحَّد المفتاح عند ترحيل `DocumentView` في `P6-01g/16`.
  const appealQuery = useQuery({
    queryKey: ['appeals', 'detail', id],
    enabled: Boolean(id),
    queryFn: async ({ signal }) => {
      const { data } = await api.get<AppealDto>(`/appeals/${id}`, { signal });
      return data ?? null;
    },
  });
  const documentId = appealQuery.data?.documentId;
  const docQuery = useQuery({
    queryKey: ['appeals', 'base-document', documentId],
    enabled: Boolean(documentId),
    queryFn: async ({ signal }) => {
      const { data } = await api.get<DocumentResponse>(`/documents/${documentId}`, { signal });
      return data ?? null;
    },
  });

  const [actionsOpen, setActionsOpen] = useState(false);
  const [registrationOpen, setRegistrationOpen] = useState(false);
  const [rotationOpen, setRotationOpen] = useState(false);
  const [decideOpen, setDecideOpen] = useState(false);
  const [strikeOpen, setStrikeOpen] = useState(false);
  const [assignOpen, setAssignOpen] = useState<'assign' | 'transfer' | null>(null);

  const appeal = appealQuery.data ?? null;
  const doc = docQuery.data ?? null;
  const isFollower = user?.role === 'lawyer' && appeal?.assignedLawyerId === user.id;
  const isHeadOrSubHead = isHeadOrSubHeadRole(user?.role);
  const isSubHead = user?.role === 'subhead';
  const isHead = user?.role === 'head';
  const isForwarded = appeal?.forwardState === 'ForwardedToHead';
  const isUnassigned = appeal != null && appeal.assignedLawyerId == null;

  // أفعال الإحالة عبر `useMutation`: إبطال مفاتيح الاستئناف بعد النجاح يحدّث الشارة
  // والقائمة معًا (بلا `refetch` يدوي)، و`isPending` يعطّل الأزرار أثناء الطلب.
  const forwardMutation = useMutation({
    mutationFn: async (path: 'forward' | 'recall-forward' | 'return-forward') => {
      if (!appeal) return;
      await api.post(
        `/appeals/${appeal.id}/${path}`,
        path === 'forward' ? { version: appeal.version ?? null } : {},
      );
    },
    onSuccess: () => {
      // التفاصيل والقائمة فقط؛ الملف الأساسي (`['appeals','base-document',…]`)
      // لا يتغير بفعل الإحالة فلا يُجلب بلا داعٍ.
      void queryClient.invalidateQueries({ queryKey: ['appeals', 'detail'] });
      void queryClient.invalidateQueries({ queryKey: ['appeals', 'list'] });
    },
  });
  const forwardBusy = forwardMutation.isPending;
  const forwardError = forwardMutation.isError ? getApiErrorMessage(forwardMutation.error) : '';
  const runForwardAction = (path: 'forward' | 'recall-forward' | 'return-forward') => {
    if (!appeal || forwardMutation.isPending) return;
    forwardMutation.mutate(path);
  };
  const refreshAppeal = () => {
    void queryClient.invalidateQueries({ queryKey: ['appeals', 'detail'] });
    void queryClient.invalidateQueries({ queryKey: ['appeals', 'list'] });
  };

  const appealError = appealQuery.isError ? getApiErrorMessage(appealQuery.error) : '';
  const docError = docQuery.isError ? getApiErrorMessage(docQuery.error) : '';

  // خطأ التحميل الأول (بلا بيانات) يحجب الصفحة؛ أما فشل إعادة جلب خلفية بعد نجاح
  // سابق فلا يُسقط آخر نسخة صحيحة — يُنبَّه عنه بشريط غير حاجب أدناه.
  if (appealError && !appeal) {
    return (
      <div role="alert" className="max-w-3xl mx-auto">
        <p className="text-danger-600 mb-4">{appealError} — تعذر تحميل الاستئناف.</p>
        <div className="flex gap-3 flex-wrap">
          <button
            type="button"
            onClick={() => { void appealQuery.refetch(); }}
            className="min-h-11 px-4 rounded-lg border border-danger-300 hover:bg-danger-50 text-danger-800 font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-danger-500"
          >
            إعادة المحاولة
          </button>
          <Link
            to="/appeals"
            className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 inline-flex items-center min-h-11"
          >
            عودة للاستئنافات
          </Link>
        </div>
      </div>
    );
  }
  if (!appeal) return <div className="text-gray-500">جارِ التحميل...</div>;

  const badge = appealStatusBadge(appeal.status);
  const baseActions = doc?.executionActions ?? [];

  return (
    <div className="max-w-5xl mx-auto">
      {appealError && (
        <div
          role="alert"
          className="mb-4 rounded-xl border border-warning-200 bg-warning-50 px-4 py-3 text-sm text-warning-900 flex items-center justify-between gap-3 flex-wrap"
        >
          <span>{appealError} — تُعرض آخر نسخة ناجحة من الاستئناف.</span>
          <button
            type="button"
            onClick={() => { void appealQuery.refetch(); }}
            className="min-h-11 px-4 rounded-lg border border-warning-300 hover:bg-warning-100 text-warning-900 font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-warning-500"
          >
            إعادة المحاولة
          </button>
        </div>
      )}
      <div className="sticky top-0 z-30 bg-white/95 backdrop-blur border-b border-gray-200 rounded-b-xl shadow-sm px-4 py-3 mb-5">
        <div className="flex items-center justify-between gap-3 flex-wrap">
          <h2 className="text-xl md:text-2xl font-bold text-gray-800 flex items-center gap-2 flex-wrap min-w-0">
            <span className={`rounded-full px-3 py-1 text-sm ${badge.cls}`}>{badge.text}</span>
            <span className="min-w-0 truncate">استئناف قرار رئيس التنفيذ — {appeal.documentLabel || `ملف #${appeal.documentId}`}</span>
          </h2>
          <div className="flex gap-2 flex-wrap">
            {isFollower && (
              <>
                <button
                  type="button"
                  onClick={() => setRegistrationOpen(true)}
                  disabled={appeal.status !== 'pending'}
                  title={appeal.status !== 'pending' ? 'متاح للاستئنافات المنظورة فقط' : undefined}
                  className="bg-gray-800 hover:bg-gray-700 disabled:opacity-40 text-white rounded-lg px-4 py-2 text-sm min-h-11"
                >
                  تعديل القيد
                </button>
                {/* سجل الأرقام للقراءة والتصحيح الموضعي — متاح بعد الحسم أيضًا (بلا تدوير). */}
                <button
                  type="button"
                  onClick={() => setRotationOpen(true)}
                  className={`rounded-lg px-4 py-2 text-sm min-h-11 border ${
                    appeal.needsRotation
                      ? 'text-danger-700 border-danger-300 hover:bg-danger-50'
                      : 'text-gray-700 border-gray-300 hover:bg-gray-50'
                  }`}
                >
                  {appeal.needsRotation ? 'تدوير' : 'سجل الأرقام'}
                </button>
                {appeal.status === 'pending' && (
                  <>
                    <button
                      type="button"
                      onClick={() => setDecideOpen(true)}
                      className="bg-brand-800 hover:bg-brand-700 text-white rounded-lg px-4 py-2 text-sm min-h-11"
                    >
                      حسم
                    </button>
                    <button
                      type="button"
                      onClick={() => setStrikeOpen(true)}
                      className="text-danger-700 hover:bg-danger-50 border border-danger-200 rounded-lg px-4 py-2 text-sm min-h-11"
                    >
                      مشطوب
                    </button>
                  </>
                )}
              </>
            )}
            {isHeadOrSubHead && appeal.status === 'pending' && (
              <button
                type="button"
                onClick={() => setAssignOpen(appeal.assignedLawyerId ? 'transfer' : 'assign')}
                className="bg-gray-800 hover:bg-gray-700 text-white rounded-lg px-4 py-2 text-sm min-h-11"
              >
                {appeal.assignedLawyerId ? 'نقل المحامي' : 'إسناد لمحامٍ'}
              </button>
            )}
            {isSubHead && appeal.status === 'pending' && !isForwarded && (
              <button
                type="button"
                onClick={() => runForwardAction('forward')}
                disabled={forwardBusy}
                className="border border-warning-300 text-warning-800 hover:bg-warning-50 disabled:opacity-40 rounded-lg px-4 py-2 text-sm min-h-11"
              >
                إحالة لرئيس القسم
              </button>
            )}
            {isSubHead && isForwarded && isUnassigned && appeal.status === 'pending' && (
              <button
                type="button"
                onClick={() => runForwardAction('recall-forward')}
                disabled={forwardBusy}
                className="border border-gray-300 text-gray-700 hover:bg-gray-50 disabled:opacity-40 rounded-lg px-4 py-2 text-sm min-h-11"
              >
                استرجاع الإحالة
              </button>
            )}
            {isHead && isForwarded && isUnassigned && appeal.status === 'pending' && (
              <button
                type="button"
                onClick={() => runForwardAction('return-forward')}
                disabled={forwardBusy}
                className="border border-gray-300 text-gray-700 hover:bg-gray-50 disabled:opacity-40 rounded-lg px-4 py-2 text-sm min-h-11"
              >
                إعادة الإحالة للشعبة
              </button>
            )}
            <Link to="/appeals" className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 inline-flex items-center min-h-11">
              عودة للاستئنافات
            </Link>
          </div>
        </div>
        {forwardError ? (
          <p role="alert" className="mt-3 text-sm text-danger-700 bg-danger-50 border border-danger-200 rounded-lg px-3 py-2">
            {forwardError}
          </p>
        ) : null}
        {isForwarded ? (
          <p className="mt-3 text-sm text-warning-800 bg-warning-50 border border-warning-200 rounded-lg px-3 py-2">
            محال لرئيس القسم — يبقى مرئيًا حتى الحسم النهائي
          </p>
        ) : null}

        <dl className="mt-3 flex flex-wrap gap-2 text-sm">
          <div className="inline-flex items-baseline gap-1.5 rounded-lg bg-gray-50 border border-gray-200 px-3 py-1.5">
            <dt className="text-xs text-gray-500 font-medium">رقم الملف</dt>
            <dd className="text-gray-800 font-semibold tabular-nums">
              {[appeal.documentEffectiveNumber ?? appeal.fileNumber, appeal.documentEffectiveYear ?? appeal.fileYear]
                .filter(Boolean)
                .join(' / ') || '—'}
            </dd>
          </div>
          <div className="inline-flex items-baseline gap-1.5 rounded-lg bg-gray-50 border border-gray-200 px-3 py-1.5">
            <dt className="text-xs text-gray-500 font-medium">الدائرة</dt>
            <dd className="text-gray-800 font-semibold">{appeal.court || '—'}</dd>
          </div>
          <div className="inline-flex items-baseline gap-1.5 rounded-lg bg-gray-50 border border-gray-200 px-3 py-1.5">
            <dt className="text-xs text-gray-500 font-medium">المتابع</dt>
            <dd className="text-gray-800 font-semibold">{appeal.assignedLawyerName || 'بانتظار الإسناد'}</dd>
          </div>
          <Link
            to={`/documents/${appeal.documentId}`}
            className="inline-flex items-center rounded-lg bg-brand-50 border border-brand-200 px-3 py-1.5 text-xs text-brand-800 hover:bg-brand-100"
          >
            فتح الملف الأساسي
          </Link>
        </dl>
      </div>

      <div className="grid lg:grid-cols-2 gap-5">
        {/* بطاقة تفاصيل الاستئناف الكاملة */}
        <section aria-label="تفاصيل الاستئناف" className="lg:col-span-2 bg-white rounded-xl border shadow-sm px-5 py-4">
          <h3 className="text-lg font-bold text-brand-800 mb-3">تفاصيل الاستئناف</h3>
          <AppealDetailsBody appeal={appeal} />
        </section>

        {/* بطاقة إجراءات وملاحظات الاستئناف */}
        <section aria-label="إجراءات وملاحظات الاستئناف" className="bg-white rounded-xl border shadow-sm px-5 py-4">
          <div className="flex items-center justify-between gap-3 mb-3 flex-wrap">
            <h3 className="text-lg font-bold text-brand-800">إجراءات وملاحظات الاستئناف</h3>
            {isFollower ? (
              <button
                type="button"
                onClick={() => setActionsOpen(true)}
                className="bg-official hover:bg-official-hover text-white rounded-lg px-4 py-2 text-sm min-h-11"
              >
                إدخال ملاحظات وإجراءات جديدة
              </button>
            ) : (
              <button
                type="button"
                onClick={() => setActionsOpen(true)}
                className="border border-gray-300 hover:bg-gray-50 text-gray-700 rounded-lg px-4 py-2 text-sm min-h-11"
              >
                عرض الإجراءات والملاحظات
              </button>
            )}
          </div>
          <p className="text-sm text-gray-500">
            قائمة مستقلة عن الملف الأساس{isFollower ? ' — تفتح في نافذة كاملة للإضافة والتعديل.' : ' — للقراءة.'}
          </p>
        </section>

        {/* بطاقة إجراءات وملاحظات الملف الأساس — قراءة فقط */}
        <section aria-label="إجراءات وملاحظات الملف الأساسي" className="bg-white rounded-xl border shadow-sm px-5 py-4">
          <h3 className="text-lg font-bold text-brand-800 mb-3">إجراءات وملاحظات الملف الأساسي</h3>
          {docError && (
            <p
              role="alert"
              className="text-xs text-warning-800 bg-warning-50 border border-warning-200 rounded-lg px-2 py-1 mb-2"
            >
              {docError} — {doc ? 'تُعرض آخر نسخة ناجحة.' : 'تعذر تحميل إجراءات الملف الأساس.'}
            </p>
          )}
          {!doc ? (
            docError ? (
              <button
                type="button"
                onClick={() => { void docQuery.refetch(); }}
                className="min-h-11 px-4 rounded-lg border border-warning-300 hover:bg-warning-50 text-warning-900 text-sm font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-warning-500"
              >
                إعادة المحاولة
              </button>
            ) : (
              <p className="text-gray-500 text-sm">جارِ التحميل...</p>
            )
          ) : baseActions.length === 0 ? (
            <p className="text-gray-400 text-sm">لا توجد إجراءات على الملف الأساس.</p>
          ) : (
            <ul className="space-y-3 max-h-80 overflow-y-auto pl-1" role="list">
              {baseActions.map((a) => (
                <li key={a.id} className="border-b border-gray-100 last:border-0 pb-2 last:pb-0">
                  <div className="flex items-center gap-2 flex-wrap">
                    <span
                      className={`text-[11px] px-2 py-0.5 rounded-full ${
                        a.type === 'note' ? 'bg-gray-100 text-gray-800' : 'bg-gray-100 text-gray-800'
                      }`}
                    >
                      {a.type === 'note' ? 'ملاحظة' : 'إجراء'}
                    </span>
                    <span className="text-brand-600 text-sm tabular-nums">{a.actionDate || '—'}</span>
                    {a.createdByName && <span className="text-gray-400 text-xs">· {a.createdByName}</span>}
                  </div>
                  <div
                    dir="auto"
                    className="text-sm text-gray-800 mt-1 [&_ul]:list-disc [&_ul]:pr-5 [&_ol]:list-decimal [&_ol]:pr-5 break-words line-clamp-4"
                    dangerouslySetInnerHTML={{ __html: sanitizeRichText(a.text) }}
                  />
                </li>
              ))}
            </ul>
          )}
          <p className="text-xs text-gray-400 mt-2">للقراءة فقط — الإدخال من صفحة الملف الأساس.</p>
        </section>
      </div>

      {actionsOpen && appeal && (
        <AppealActionsModal
          appealId={appeal.id}
          onClose={() => setActionsOpen(false)}
          onChanged={refreshAppeal}
          canWrite={isFollower}
        />
      )}
      {registrationOpen && appeal && (
        <AppealRegistrationModal
          appeal={appeal}
          onClose={() => setRegistrationOpen(false)}
          onSaved={() => { setRegistrationOpen(false); refreshAppeal(); }}
        />
      )}
      {rotationOpen && appeal && (
        <AppealRotationModal
          appeal={appeal}
          onClose={() => setRotationOpen(false)}
          onSaved={() => { setRotationOpen(false); refreshAppeal(); }}
          onCorrected={refreshAppeal}
        />
      )}
      {decideOpen && appeal && (
        <DecideAppealModal
          appeal={appeal}
          onClose={() => setDecideOpen(false)}
          onSaved={() => { setDecideOpen(false); refreshAppeal(); }}
        />
      )}
      {strikeOpen && appeal && (
        <StrikeAppealModal
          appeal={appeal}
          onClose={() => setStrikeOpen(false)}
          onSaved={() => { setStrikeOpen(false); refreshAppeal(); }}
        />
      )}
      {assignOpen && appeal && (
        <AssignAppealModal
          appeal={appeal}
          mode={assignOpen}
          onClose={() => setAssignOpen(null)}
          onDone={() => { setAssignOpen(null); refreshAppeal(); }}
        />
      )}
    </div>
  );
}
