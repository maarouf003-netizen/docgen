import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useUnreadAlertCount } from '../hooks/useUnreadAlertCount';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { hasFullAccessRole, isHeadOrSubHeadRole } from '../auth/roles';
import { formatRoleScope } from '../auth/roleLabels';
import { ChangePasswordForm } from '../components/ChangePasswordForm';
import { SuggestionDialog } from '../components/SuggestionDialog';
import { formatNumber } from '../components/dashboard/dashboardFormat';
import type { AppSuggestionDto, ManagerStatsDto, PersonalReminderDto } from '../types';

/**
 * الحساب الشخصي (`/account` — محامٍ ورئيس قسم/شعبة ومدير/مشرف نظام):
 * بطاقة الملف + تغيير كلمة المرور + تسجيل الخروج + ملخص إحصائي +
 * اقتراحات التطوير وسجلها (لمن يرسلها فقط).
 *
 * الملخص حسب الدور (الاستعلامات المحامية `403` لغيره — تُغلق صراحةً):
 * - المحامي: ملفاتي هذه السنة + تذكيراتي النشطة + تنبيهات غير مقروءة (`scope=user`).
 * - رئيس القسم/الشعبة: ملفات نطاقه هذه السنة (`/stats/manager` — نطاقه إجباري خلفيًا) +
 *   غير المقروء **له** (`unread-count?scope=user` — حُسم 2026-11-02: «غير المقروء لي»،
 *   بدل `received` التجميعي الذي أبقى رقمًا بعد قراءة صاحب الحساب لكل تنبيهاته) + اقتراحاتي.
 * - المدير/مشرف النظام: ملفات هذه السنة (`/stats/manager` العام) + **رابط التنبيهات**
 *   (قراءة إشرافية عبر الفروع — §18:3044) فقط — بلا تذكيرات (محامٍ فقط خلفيًا)
 *   ولا عدّادات تنبيهات (مستلم-محددة خلفيًا) ولا قسم اقتراحات (يستقبلانها في
 *   `/suggestions`، والإرسال محظور خلفيًا `403`).
 */
export default function AccountPage() {
  const { user, logout } = useAuth();
  const userReady = Boolean(user);
  const isHeadOrSubHead = isHeadOrSubHeadRole(user?.role);
  const isManager = hasFullAccessRole(user?.role);
  const isLawyer = user?.role === 'lawyer';
  const [dialogOpen, setDialogOpen] = useState(false);
  const [sentFlash, setSentFlash] = useState(false);

  // النطاق `user` يشترط **الفرع** للرئيس/الشعبة فقط (يُفرَض خلفيًا بـ`RequireBranch`
  // — `D11`)، لا الشعبة؛ فرئيس شعبة بفرع بلا شعبة ما زال يحق له العدّاد. ورئيس بلا
  // فرع لا يُطلق له طلب (مردود `403`) وتُعرض «—» في بطاقته (لا صفر كاذب، نفس قاعدة `Dashboard`).
  const headUnreadEnabled = isHeadOrSubHead && (user?.branchId ?? null) != null;

  const queryClient = useQueryClient();
  // `P6-01g/15` — ملخص الحساب عبر `TanStack Query`. مفاتيح مستقلة عن صفحة
  // الإحصائيات (مفتاحها يحمل الفترة)، ومفتاح التذكيرات مشترك مع اللوحة/التقويم.
  const overviewEndpoint = isHeadOrSubHead || isManager ? '/stats/manager' : '/stats/me';
  const statsQuery = useQuery({
    queryKey: ['stats', 'account-overview', overviewEndpoint],
    enabled: userReady,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<ManagerStatsDto>(overviewEndpoint, { signal });
      return data;
    },
  });
  const personalQuery = useQuery({
    queryKey: ['personal-reminders'],
    enabled: userReady && isLawyer,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PersonalReminderDto[]>('/personal-reminders', { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  // عدّاد غير المقروء الشخصي الموحّد — شرح النطاق `user` في `useUnreadAlertCount`.
  const unreadQuery = useUnreadAlertCount(
    userReady && !isManager && (isLawyer || headUnreadEnabled),
  );
  // سجل «اقتراحاتي» للمرسلين فقط (محامٍ ورئيس) — شكل الاستجابة مصفوفة.
  // المدير/المشرف يستقبلان الصندوق المرقّم في `/suggestions` (شكل `PagedResult`
  // لا يطابق هذا السجل)، فلا يُجلب هنا أصلًا ويُخفى القسم كله أدناه.
  const suggestionsQuery = useQuery({
    queryKey: ['app-suggestions', 'mine'],
    enabled: userReady && !isManager,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<AppSuggestionDto[]>('/app-suggestions', { signal });
      return Array.isArray(data) ? data : [];
    },
  });

  const suggestions = suggestionsQuery.data ?? [];
  const statsError = statsQuery.isError ? getApiErrorMessage(statsQuery.error) : '';
  const personalError = personalQuery.isError ? getApiErrorMessage(personalQuery.error) : '';
  const suggestionsError = suggestionsQuery.isError
    ? getApiErrorMessage(suggestionsQuery.error)
    : '';
  const initials = (user?.fullName ?? '').trim().slice(0, 2) || '؟';
  // عزل الفشل الجزئي: انقطاع استعلام واحد يُعلَن في سطر، وتُعرض «—» في بطاقته وحدها،
  // وتبقى بقية الأرقام المعروفة ظاهرة — بدل إسقاط الملخص كله بسبب عدّاد واحد.
  // ورئيس بلا فرع: «—» لا صفر كاذب (فالعدّاد غير متاح له أصلًا — `D11`، ونفس منطق `Dashboard`).
  // خطأ الاقتراحات يُعلَن في قسمه وحده (لا تكرار في شريط الملخص).
  const summaryError =
    statsError ||
    (isManager
      ? ''
      : isHeadOrSubHead
        ? (unreadQuery.error ?? '')
        : (personalError || unreadQuery.error));
  // هل للاستعلام الذي فشل بيانات سابقة؟ `[]` صادقة في JS، فالمعيار وجود الحقل نفسه.
  // التنبيه غير الحاجب مشروط ببقاء رقم معروض فعلًا، وإلا فهو حاجب بلا ادعاء «آخر أرقام».
  const summaryHasFallback = statsError
    ? statsQuery.data != null
    : personalError
      ? personalQuery.data != null
      : unreadQuery.data != null;
  // وجود أي بيانات ناجحة في الملخص يجعل الإعلان غير حاجب، لكن عبارة «آخر أرقام
  // ناجحة» لا تُضاف إلا إذا كان للاستعلام الفاشل نفسه رقم سابق.
  const summaryHasAnyData =
    statsQuery.data != null || personalQuery.data != null || unreadQuery.data != null;
  // «—» لفشل بلا بيانات فقط؛ وفشل إعادة جلب بعد نجاح يُبقي آخر رقم مع تنبيه غير حاجب.
  const filesValue = statsQuery.data
    ? formatNumber(statsQuery.data.allFilesInPeriod ?? statsQuery.data.totalFiles)
    : statsError
      ? '—'
      : '…';
  // ترتيب القيمة: آخر بيانات ناجحة تبقى حتى على فشل إعادة الجلب؛ و«—» للفشل بلا بيانات.
  const headUnreadValue = !headUnreadEnabled
    ? '—'
    : unreadQuery.data
      ? formatNumber(Number(unreadQuery.data.count) || 0)
      : unreadQuery.error
        ? '—'
        : '…';
  const suggestionsValue = suggestionsQuery.data
    ? formatNumber(suggestions.length)
    : suggestionsError
      ? '—'
      : '…';
  const personalValue = personalQuery.data
    ? formatNumber(personalQuery.data.length)
    : personalError
      ? '—'
      : '…';
  const personalUnreadValue = unreadQuery.data
    ? formatNumber(Number(unreadQuery.data.count) || 0)
    : unreadQuery.error
      ? '—'
      : '…';

  return (
    <div className="max-w-3xl mx-auto">
      <h2 className="text-xl sm:text-2xl font-bold text-gray-900 mb-6 text-balance">الحساب الشخصي</h2>

      {sentFlash ? (
        <p role="status" className="text-sm text-emerald-700 bg-emerald-50 border border-emerald-200 rounded-xl px-3 py-2 mb-4">
          تم إرسال اقتراحك إلى المشرف — شكرًا لك.
        </p>
      ) : null}

      <div className="grid grid-cols-1 gap-4">
        <section aria-label="الملف الشخصي" className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5">
          <div className="flex items-center gap-3 min-w-0">
            <span
              className="shrink-0 w-14 h-14 rounded-full bg-emerald-700 text-white inline-flex items-center justify-center text-xl font-bold"
              aria-hidden="true"
            >
              {initials}
            </span>
            <div className="min-w-0">
              <p className="font-bold text-gray-900 truncate">{user?.fullName}</p>
              <p className="text-sm text-gray-500 truncate" dir="ltr">
                {user?.username}
              </p>
              <p className="text-xs text-gray-500 mt-0.5">
                {formatRoleScope(user)}
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={logout}
            className="mt-4 w-full sm:w-auto min-h-11 px-4 rounded-lg border border-gray-200 text-sm hover:bg-gray-50 focus-visible:ring-2 focus-visible:ring-emerald-600"
          >
            تسجيل الخروج
          </button>
        </section>

        <section aria-label="تغيير كلمة المرور" className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5">
          <h3 className="font-bold text-gray-900 mb-3">تغيير كلمة المرور</h3>
          <ChangePasswordForm />
        </section>

        <section aria-label="ملخص إحصائي" className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5">
          <h3 className="font-bold text-gray-900 mb-3">ملخص سريع</h3>
          {/* الخطأ معلن، لكنه لا يُسقط الأرقام المتاحة: كل بطاقة تُظهر «—» عند فشل استعلامها. */}
          {summaryError ? (
            <p
              role={summaryHasAnyData ? 'status' : 'alert'}
              className={`text-sm mb-3 ${
                summaryHasAnyData
                  ? 'text-amber-800 bg-amber-50 border border-amber-200 rounded-lg px-3 py-2'
                  : 'text-red-700'
              }`}
            >
              {summaryError}
              {summaryHasFallback ? ' — تُعرض آخر أرقام ناجحة.' : ''}
            </p>
          ) : null}
          <dl className="grid grid-cols-1 sm:grid-cols-3 gap-3 text-center">
            <div className="rounded-xl bg-gray-50 px-2 py-3">
              <dt className="text-xs text-gray-500 mb-1">{isHeadOrSubHead ? 'ملفات النطاق هذه السنة' : isManager ? 'ملفات هذه السنة' : 'ملفاتي هذه السنة'}</dt>
              <dd className="text-xl font-bold text-gray-900 tabular-nums" dir="ltr">
                {filesValue}
              </dd>
            </div>
            {isManager ? null : isHeadOrSubHead ? (
              <div className="rounded-xl bg-gray-50 px-2 py-3">
                <dt className="text-xs text-gray-500 mb-1">غير المقروء في تنبيهاتك</dt>
                <dd className="text-xl font-bold text-gray-900 tabular-nums" dir="ltr">
                  {headUnreadValue}
                </dd>
              </div>
            ) : (
              <div className="rounded-xl bg-gray-50 px-2 py-3">
                <dt className="text-xs text-gray-500 mb-1">تذكيراتي النشطة</dt>
                <dd className="text-xl font-bold text-gray-900 tabular-nums" dir="ltr">
                  {personalValue}
                </dd>
              </div>
            )}
            {isManager ? null : isHeadOrSubHead ? (
              <div className="rounded-xl bg-gray-50 px-2 py-3">
                <dt className="text-xs text-gray-500 mb-1">اقتراحاتي</dt>
                <dd className="text-xl font-bold text-gray-900 tabular-nums" dir="ltr">
                  {suggestionsValue}
                </dd>
              </div>
            ) : (
              <div className="rounded-xl bg-gray-50 px-2 py-3">
                <dt className="text-xs text-gray-500 mb-1">تنبيهات غير مقروءة</dt>
                <dd className="text-xl font-bold text-gray-900 tabular-nums" dir="ltr">
                  {personalUnreadValue}
                </dd>
              </div>
            )}
          </dl>
        </section>

        {/* وصول إشرافي للتنبيهات (§18:3044): المدير/المشرف يفتحان القائمة للقراءة عبر
            الفروع. رابط لا زر (تنقّل)، وبهذا الحجم (`min-h-11`) هدف لمس صحيح على الجوال.
            بلا عدّاد عمدًا: العدّاد مستلم-محدد خلفيًا ولا يُطلب لهما (انظر `unreadQuery`). */}
        {isManager ? (
          <section
            aria-label="التنبيهات (قراءة إشرافية)"
            className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5"
          >
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="min-w-0">
                <h3 className="font-bold text-gray-900">التنبيهات</h3>
                <p className="text-xs text-gray-500 mt-1">
                  قراءة إشرافية عبر الفروع — بلا تعليم مقروء ولا عدّاد.
                </p>
              </div>
              <Link
                to="/alerts"
                className="inline-flex items-center justify-center min-h-11 px-4 rounded-lg bg-emerald-700 hover:bg-emerald-600 text-white text-sm font-medium focus-visible:ring-2 focus-visible:ring-emerald-600"
              >
                عرض التنبيهات
              </Link>
            </div>
          </section>
        ) : null}

        {/* قسم الاقتراحات للمرسلين فقط — المدير/المشرف يستقبلانها في
            `/suggestions` (والإرسال محظور خلفيًا)، فلا زر إرسال ولا سجل هنا. */}
        {isManager ? null : (
        <section aria-label="اقتراحات التطوير" className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5">
          <div className="flex items-center justify-between gap-3 mb-3">
            <h3 className="font-bold text-gray-900">اقتراحات التطوير</h3>
            <button
              type="button"
              onClick={() => setDialogOpen(true)}
              className="min-h-11 px-4 rounded-lg bg-emerald-700 hover:bg-emerald-600 text-white text-sm font-medium focus-visible:ring-2 focus-visible:ring-emerald-600"
            >
              إرسال اقتراح لتطوير التطبيق
            </button>
          </div>
          <h4 className="text-sm font-medium text-gray-700 mb-2">اقتراحاتي</h4>
          {suggestionsError && !suggestionsQuery.data ? (
            <p role="alert" className="text-red-700 text-sm">
              {suggestionsError}
            </p>
          ) : null}
          {suggestionsError && suggestionsQuery.data ? (
            <p role="status" className="text-amber-800 text-sm bg-amber-50 border border-amber-200 rounded-lg px-3 py-2 mb-2">
              {suggestionsError} — تُعرض آخر قائمة ناجحة.
            </p>
          ) : null}
          {suggestionsQuery.isPending ? (
            <p className="text-gray-500 text-sm motion-safe:animate-pulse">جارِ تحميل اقتراحاتك…</p>
          ) : suggestions.length === 0 && !suggestionsError ? (
            <p className="text-gray-400 text-sm">لا اقتراحات بعد — رأيك يطوّر التطبيق.</p>
          ) : suggestions.length > 0 ? (
            <ul className="divide-y divide-gray-100">
              {suggestions.map((s) => (
                <li key={s.id} className="py-2.5">
                  <p className="text-sm text-gray-800 break-words">{s.message}</p>
                  <p className="flex flex-wrap items-center gap-x-2 gap-y-0.5 mt-1 text-xs text-gray-400">
                    <span className="tabular-nums" dir="ltr">
                      {s.createdAt.slice(0, 10)}
                    </span>
                    <span
                      className={`rounded-full px-2 py-0.5 font-medium ${
                        s.isRead ? 'bg-emerald-100 text-emerald-700' : 'bg-amber-100 text-amber-800'
                      }`}
                    >
                      {s.isRead ? 'مقروء' : 'بانتظار القراءة'}
                    </span>
                  </p>
                </li>
              ))}
            </ul>
          ) : null}
        </section>
        )}
      </div>

      {dialogOpen ? (
        <SuggestionDialog
          onClose={() => setDialogOpen(false)}
          onSent={() => {
            void queryClient.invalidateQueries({ queryKey: ['app-suggestions', 'mine'] });
            setSentFlash(true);
          }}
        />
      ) : null}
    </div>
  );
}
