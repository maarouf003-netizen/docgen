import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { hasFullAccessRole, isHeadOrSubHeadRole } from '../auth/roles';
import { useUnreadAlertCount } from '../hooks/useUnreadAlertCount';
import { useReminderCancellation } from '../hooks/useReminderCancellation';
import type {
  AppealReminderDto,
  ExecutionCircuitDto,
  PendingRegistrationDto,
  PersonalReminderDto,
  ReminderDto,
} from '../types';
import { DayRemindersModal } from '../components/dashboard/DayRemindersModal';
import { GreetingHeader } from '../components/dashboard/GreetingHeader';
import { HeadIconRow } from '../components/dashboard/HeadIconRow';
import { LawyerCalendar } from '../components/dashboard/LawyerCalendar';
import { LawyerIconRow } from '../components/dashboard/LawyerIconRow';
import { ManagerIconRow } from '../components/dashboard/ManagerIconRow';
import { isDueTodayOrOverdue } from '../components/dashboard/dashboardFormat';
import { currentWeekRange, dayKeyOf, expandPersonalReminder, groupRemindersByDay, hasPendingOccurrenceOnOrBefore, parseDayKey } from '../components/dashboard/personalReminders';
import {
  CORRESPONDENCE_UNSEEN_COUNT_SUFFIX,
  CORRESPONDENCE_UNSEEN_EVENT,
} from '../components/correspondence/correspondenceDisplay';
import { REVIEWS_UNSEEN_EVENT } from '../components/review/reviewDisplay';
import {
  SUGGESTIONS_UNREAD_ENDPOINT,
  SUGGESTIONS_UNREAD_EVENT,
} from '../components/suggestions/suggestionsDisplay';
import { useBadgeCount } from '../hooks/useBadgeCount';
import { ReminderList } from '../components/dashboard/ReminderList';
import ExecutionActionsModal from '../components/ExecutionActionsModal';
import AppealActionsModal from '../components/appeal/AppealActionsModal';

/** هويات فراغ ثابتة تُبقي مراجع `useMemo` مستقرة قبل وصول البيانات. */
const EMPTY_REMINDERS: ReminderDto[] = [];
const EMPTY_APPEAL_REMINDERS: AppealReminderDto[] = [];
const EMPTY_PERSONAL_REMINDERS: PersonalReminderDto[] = [];

export default function Dashboard() {
  const { user } = useAuth();
  const isLawyer = user?.role === 'lawyer';
  const isManager = hasFullAccessRole(user?.role);
  const isHeadOrSubHead = isHeadOrSubHeadRole(user?.role);
  const isSubHead = user?.role === 'subhead';

  const userReady = Boolean(user);
  // رئيس بلا فرع (ورئيس شعبة برمز بلا شعبة): عدّادات شاراته مرفوضة (`400`/`403`) أو صفرية خلفيًا —
  // لا تُطلق ولا تُستطلع أصلًا، وتبقى الشارات صفرًا.
  const headBadgesEnabled =
    userReady && isHeadOrSubHead && (user?.branchId ?? null) != null && (isSubHead ? (user?.sectionId ?? null) != null : true);

  // `P6-01g/14` — تذكيرات اللوحة عبر `TanStack Query` بمفاتيح مشتركة مع صفحة
  // التقويم (`['reminders']`، `['appeals','reminders']`، `['personal-reminders']`)،
  // فالتنقل بين اللوحة والتقويم لا يكرر الجلب. خاصة بالمحامي فقط.
  const queryClient = useQueryClient();
  const remindersQuery = useQuery({
    queryKey: ['reminders'],
    enabled: userReady && !isManager && isLawyer,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<ReminderDto[]>('/reminders', { signal });
      return Array.isArray(data) ? data : [];
    },
  });

  // تذكيرات إجراءات الاستئنافات التي يتابعها المحامي — تُدمج في بطاقة التذكيرات نفسها.
  const appealRemindersQuery = useQuery({
    queryKey: ['appeals', 'reminders'],
    enabled: userReady && isLawyer,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<AppealReminderDto[]>('/appeals/reminders', { signal });
      return Array.isArray(data) ? data : [];
    },
  });

  // التذكيرات الشخصية الحرة — تُدمج في التقويم ونافذة اليوم.
  const personalQuery = useQuery({
    queryKey: ['personal-reminders'],
    enabled: userReady && isLawyer,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PersonalReminderDto[]>('/personal-reminders', { signal });
      return Array.isArray(data) ? data : [];
    },
  });

  const { cancellingKey, actionError, cancelReminder, cancelAppealReminder } =
    useReminderCancellation(
      {
        removeWhere: (predicate) => {
          queryClient.setQueryData<ReminderDto[]>(['reminders'], (prev) =>
            (prev ?? []).filter((item) => !predicate(item)),
          );
        },
      },
      {
        removeWhere: (predicate) => {
          queryClient.setQueryData<AppealReminderDto[]>(['appeals', 'reminders'], (prev) =>
            (prev ?? []).filter((item) => !predicate(item)),
          );
        },
      },
    );

  // نافذة الإجراءات والملاحظات المفتوحة من «عرض التذكير» — ملف أو استئناف.
  const [actionsDocumentId, setActionsDocumentId] = useState<number | null>(null);
  const [actionsAppealId, setActionsAppealId] = useState<number | null>(null);

  // نطاق شارة غير المقروء لرئيس القسم/الشعبة يشترط **الفرع** فقط (`RequireBranch` خلفيًا)،
  // لا الشعبة — فاشتراط الشعبة هنا كان يحجب عدّادًا مشروعًا ويُبقي 403 لرئيس بلا فرع.
  const headAlertsScopeEnabled = userReady && isHeadOrSubHead && (user?.branchId ?? null) != null;

  // عدّاد غير المقروء الشخصي الموحّد — شرح النطاق `user` في `useUnreadAlertCount`.
  const unreadQuery = useUnreadAlertCount(
    userReady && !isManager && (isLawyer || headAlertsScopeEnabled),
  );

  // عدّاد بطاقة سجل الجهات: جهات أدخلها المحامون وبانتظار مراجعة رئيس القسم —
  // endpoint عدّ خفيف (`{ count }`) بدل تنزيل القائمة كاملة كل دقيقة.
  const entityPending = useBadgeCount('/entity-registry/pending-review-count', {
    enabled: headBadgesEnabled,
    intervalMs: 60_000,
    shape: 'count',
  });

  // عدّادا بطاقتي المطالعات/المراسلات للمحامي: جلب واحد عند التركيب + تحديث
  // فور حدث المشاهدة/الرد — بلا استطلاع دوري مكرر (الاستطلاع الدوري في `Layout` وحده).
  const unseenRepliesQuery = useQuery({
    queryKey: ['review-letters', 'unseen-replies-count'],
    enabled: userReady && isLawyer,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<{ count: number }>('/review-letters/unseen-replies-count', {
        signal,
      });
      return data;
    },
  });
  const unseenCorrespondenceQuery = useQuery({
    queryKey: ['correspondence', 'unseen-count'],
    enabled: userReady && isLawyer,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<{ count: number }>(
        `/correspondence${CORRESPONDENCE_UNSEEN_COUNT_SUFFIX}`,
        { signal },
      );
      return data;
    },
  });
  const refetchReplies = useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: ['review-letters', 'unseen-replies-count'] });
  }, [queryClient]);
  const refetchUnseenCorrespondence = useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: ['correspondence', 'unseen-count'] });
  }, [queryClient]);
  useEffect(() => {
    if (!isLawyer) return;
    window.addEventListener(REVIEWS_UNSEEN_EVENT, refetchReplies);
    window.addEventListener(CORRESPONDENCE_UNSEEN_EVENT, refetchUnseenCorrespondence);
    return () => {
      window.removeEventListener(REVIEWS_UNSEEN_EVENT, refetchReplies);
      window.removeEventListener(CORRESPONDENCE_UNSEEN_EVENT, refetchUnseenCorrespondence);
    };
  }, [isLawyer, refetchReplies, refetchUnseenCorrespondence]);

  // عدّادات بطاقات رئيس القسم: جلب عند التركيب + استطلاع كل دقيقة (إيقاع الأجراس
  // السابقة) + تحديث حدثي للمراسلات — بلا استطلاع مكرر في `Layout` له.
  const reviewsPending = useBadgeCount('/review-letters/pending-count', {
    enabled: headBadgesEnabled,
    intervalMs: 60_000,
    shape: 'count',
  });
  const headUnseenCorrespondence = useBadgeCount(`/correspondence${CORRESPONDENCE_UNSEEN_COUNT_SUFFIX}`, {
    enabled: headBadgesEnabled,
    intervalMs: 60_000,
    shape: 'count',
    eventName: CORRESPONDENCE_UNSEEN_EVENT,
  });
  const delegationsPending = useBadgeCount('/delegations/pending-count', {
    enabled: headBadgesEnabled,
    intervalMs: 60_000,
    shape: 'count',
  });

  // شارة «اقتراحات التطوير» لصندوق المشرف/المدير: عدد غير المقروء، تُجلب عند
  // التركيب ثم كل دقيقة، وتُحدَّث فورًا عند التعليم داخل صفحة الاقتراحات.
  const suggestionsUnread = useBadgeCount(SUGGESTIONS_UNREAD_ENDPOINT, {
    enabled: userReady && isManager,
    intervalMs: 60_000,
    shape: 'count',
    eventName: SUGGESTIONS_UNREAD_EVENT,
    pauseWhenHidden: true,
  });

  // شارة معلقات الدوائر لرئيس القسم (B44): مجموع pendingCount من قائمة الإدارة —
  // تُجلب مرة عند التركيب (بلا استطلاع: التحديث عبر صفحة الإدارة نفسها).
  const circuitsQuery = useQuery({
    queryKey: ['execution-circuits', 'mine'],
    enabled: headBadgesEnabled,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<ExecutionCircuitDto[]>('/execution-circuits/mine', { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const circuitsPending = useMemo(() => {
    if (!isHeadOrSubHead) return 0;
    return (circuitsQuery.data ?? []).reduce((n, c) => n + Math.max(0, Number(c.pendingCount) || 0), 0);
  }, [isHeadOrSubHead, circuitsQuery.data]);

  // مدخل معلقات المحامي (B19): عدد ملفاته المحالة بانتظار تحديث بياناتها — بطاقة «ملفات معلقة».
  // تُحجب البطاقة بعد نجاح الجلب والصفر المؤكد فقط؛ وتبقى أثناء التحميل وعند الخطأ (fail-open).
  const pendingRegistrationsQuery = useQuery({
    queryKey: ['documents', 'my-pending-registrations'],
    enabled: userReady && isLawyer,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PendingRegistrationDto[]>(
        '/documents/my-pending-registrations',
        { signal },
      );
      return Array.isArray(data) ? data : [];
    },
  });
  const pendingRegistrations = isLawyer ? (pendingRegistrationsQuery.data ?? []).length : 0;
  const showReferredFiles =
    pendingRegistrationsQuery.isPending ||
    pendingRegistrationsQuery.isError ||
    pendingRegistrations > 0;

  // شارة «تذكيرات الشطب»: عدد ملفات المحامي التي مضى على آخر إجراء فيها 5 أشهر.
  const strikeOffReminders = useBadgeCount('/documents/strike-off-reminders/count', {
    enabled: userReady && isLawyer,
    shape: 'count',
    pauseWhenHidden: true,
  });
  const reminders = remindersQuery.data ?? EMPTY_REMINDERS;
  const appealReminders = appealRemindersQuery.data ?? EMPTY_APPEAL_REMINDERS;
  const personalReminders = personalQuery.data ?? EMPTY_PERSONAL_REMINDERS;
  const remindersError = remindersQuery.isError ? getApiErrorMessage(remindersQuery.error) : '';
  const appealRemindersError = appealRemindersQuery.isError
    ? getApiErrorMessage(appealRemindersQuery.error)
    : '';
  const unreadCount = Math.max(0, Number(unreadQuery.data?.count) || 0);
  const unreadError = unreadQuery.error;
  const unseenReplies = isLawyer ? Math.max(0, Number(unseenRepliesQuery.data?.count) || 0) : 0;
  const unseenCorrespondence = isLawyer ? Math.max(0, Number(unseenCorrespondenceQuery.data?.count) || 0) : 0;
  // بطاقة التذكيرات في اللوحة: الأسبوع الحالي فقط (من الأحد إلى السبت) —
  // ملف/استئناف بتواريخها، والشخصي بتكراراته غير المنجزة (الكل في `/calendar`).
  const weekRange = useMemo(() => currentWeekRange(), []);
  const inWeekFileReminders = useMemo(() => {
    if (!isLawyer) return { reminders: [] as ReminderDto[], appealReminders: [] as AppealReminderDto[] };
    const inWeek = (dueDate: string) => {
      const key = dayKeyOf(dueDate);
      return key !== null && key >= weekRange.fromKey && key <= weekRange.toKey;
    };
    return {
      reminders: reminders.filter((r) => inWeek(r.dueDate)),
      appealReminders: appealReminders.filter((r) => inWeek(r.dueDate)),
    };
  }, [isLawyer, reminders, appealReminders, weekRange]);
  const inWeekPersonalCount = useMemo(() => {
    if (!isLawyer) return 0;
    return personalReminders.reduce(
      (n, p) => n + expandPersonalReminder(p, weekRange.fromDate, weekRange.toDate).length,
      0,
    );
  }, [isLawyer, personalReminders, weekRange]);
  const totalReminderCount = inWeekFileReminders.reminders.length + inWeekFileReminders.appealReminders.length + inWeekPersonalCount;
  // جرس التقويم: تذكير اليوم أو متأخر فقط (المعيار المعتمد) — مشتق محليًا من دمج
  // التذكيرات الثلاثة (ملف + استئناف + شخصي بتكراراته غير المنجزة).
  const calendarAlerts = useMemo(() => {
    if (!isLawyer) return 0;
    const today = new Date();
    const fileAlerts = [...reminders, ...appealReminders].filter((r) => isDueTodayOrOverdue(r.dueDate)).length;
    const personalAlerts = personalReminders.filter((p) => hasPendingOccurrenceOnOrBefore(p, today)).length;
    return fileAlerts + personalAlerts;
  }, [isLawyer, reminders, appealReminders, personalReminders]);

  const [selectedDay, setSelectedDay] = useState<string | null>(null);
  const dayOccurrences = useMemo(() => {
    if (!isLawyer || !selectedDay) return [];
    const day = parseDayKey(selectedDay);
    if (!day) return [];
    return groupRemindersByDay([...reminders, ...appealReminders], personalReminders, day, day).get(selectedDay) ?? [];
  }, [isLawyer, selectedDay, reminders, appealReminders, personalReminders]);

  const remindersPending = remindersQuery.isPending || appealRemindersQuery.isPending;
  // فشل التذكيرات الشخصية يدخل الشريط أيضًا: بدونه كانت البطاقة تدّعي «لا توجد
  // تذكيرات هذا الأسبوع» ويهبط جرس التقويم بلا إعلان.
  const personalError = personalQuery.isError ? getApiErrorMessage(personalQuery.error) : '';
  const remindersBanner = actionError || remindersError || appealRemindersError || personalError;
  const refreshReminders = () => {
    void queryClient.invalidateQueries({ queryKey: ['reminders'] });
    void queryClient.invalidateQueries({ queryKey: ['appeals', 'reminders'] });
    void queryClient.invalidateQueries({ queryKey: ['personal-reminders'] });
  };


  if (isManager) {
    // المدير/مشرف النظام: نفس نمط المحامي ورئيس القسم — ترحيب + صف أيقونات،
    // والإحصائيات تُفتح من بطاقة «الإحصائيات» في `/stats` (لا عرض مباشر في اللوحة).
    const isAdmin = user?.role === 'admin';
    return (
      <div className="max-w-7xl mx-auto">
        <GreetingHeader fullName={user?.fullName} />
        <div className="mt-4">
          <ManagerIconRow isAdmin={isAdmin} suggestionsUnread={suggestionsUnread} />
        </div>
      </div>
    );
  }

  return (
    <div className="max-w-7xl mx-auto">
      {isLawyer ? (
        <>
          <GreetingHeader fullName={user?.fullName} />
          {unreadError && (
            <p role="status" className="mt-3 rounded-lg border border-warning-200 bg-warning-50 px-3 py-2 text-sm text-warning-800">
              تعذّر تحديث عدّاد التنبيهات — قد لا يكون الرقم محدّثًا.
            </p>
          )}
          <div className="mt-4">
            <LawyerIconRow
              counts={{ unseenReplies, unseenCorrespondence, calendarAlerts, pendingRegistrations, alertUnread: unreadCount, strikeOffReminders }}
              showReferredFiles={showReferredFiles}
              pendingState={
                pendingRegistrationsQuery.isPending
                  ? 'loading'
                  : pendingRegistrationsQuery.isError
                    ? 'error'
                    : undefined
              }
            />
          </div>

          <section aria-label="التقويم" id="lawyer-calendar" className="scroll-mt-4 mt-8">
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5">
              <div className="flex items-center gap-2 mb-4">
                <span className="w-2 h-2 rounded-full bg-gray-500" aria-hidden="true" />
                <h3 className="font-bold text-gray-900">التقويم</h3>
              </div>
              <LawyerCalendar
                reminders={[...reminders, ...appealReminders]}
                personal={personalReminders}
                weekStartsOn="sunday"
                selectedDay={selectedDay}
                onSelectDay={setSelectedDay}
              />
            </div>
          </section>

          {selectedDay ? (
            <DayRemindersModal
              dayKey={selectedDay}
              occurrences={dayOccurrences}
              onClose={() => setSelectedDay(null)}
              onChanged={refreshReminders}
            />
          ) : null}
        </>
      ) : (
        <>
          <GreetingHeader fullName={user?.fullName} />
          {unreadError && (
            <p role="status" className="mt-3 rounded-lg border border-warning-200 bg-warning-50 px-3 py-2 text-sm text-warning-800">
              تعذّر تحديث عدّاد التنبيهات — قد لا يكون الرقم محدّثًا.
            </p>
          )}
          <div className="mt-4">
            <HeadIconRow
              counts={{
                reviewsPending,
                unseenCorrespondence: headUnseenCorrespondence,
                delegationsPending,
                entityPending,
                circuitsPending,
                alertUnread: unreadCount,
              }}
              scopeLabel={isSubHead ? 'مؤشرات الشعبة' : 'مؤشرات الفرع'}
              isSubHead={isSubHead}
            />
          </div>
        </>
      )}

      {isLawyer ? (
        <>
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 flex flex-col overflow-hidden mt-8">
            <div className="flex items-center justify-between gap-3 px-4 sm:px-5 py-4 border-b border-gray-100">
              <div className="flex items-center gap-2">
                <span className="w-2 h-2 rounded-full bg-warning-500" aria-hidden="true" />
                <h3 className="font-bold text-gray-900">التذكيرات</h3>
                <span className="text-xs bg-gray-100 text-gray-800 rounded-full px-2 py-0.5 font-medium tabular-nums">
                  {totalReminderCount}
                </span>
              </div>
              <span className="text-xs text-gray-400">الأسبوع الحالي</span>
            </div>

            {remindersBanner ? (
              <div className="px-4 sm:px-5 py-2.5 bg-danger-50 border-b border-danger-100 flex items-center justify-between gap-3 flex-wrap">
                <p role="alert" className="text-danger-700 text-sm">{remindersBanner}</p>
                <button
                  type="button"
                  onClick={() => {
                    void remindersQuery.refetch();
                    void appealRemindersQuery.refetch();
                    void personalQuery.refetch();
                  }}
                  className="min-h-11 px-4 rounded-lg border border-danger-300 hover:bg-danger-100 text-danger-900 text-sm font-medium"
                >
                  إعادة المحاولة
                </button>
              </div>
            ) : null}

            {remindersPending ? (
              <div className="p-10 text-center">
                <p className="text-gray-500 text-sm motion-safe:animate-pulse">جارِ تحميل التذكيرات…</p>
              </div>
            ) : totalReminderCount === 0 && !remindersBanner ? (
              <div className="p-10 text-center">
                <p className="text-gray-400 text-sm">لا توجد تذكيرات هذا الأسبوع</p>
              </div>
            ) : (
              <>
                {inWeekFileReminders.reminders.length + inWeekFileReminders.appealReminders.length > 0 ? (
                  <ReminderList
                    reminders={inWeekFileReminders.reminders}
                    appealReminders={inWeekFileReminders.appealReminders}
                    onCancel={cancelReminder}
                    onCancelAppeal={cancelAppealReminder}
                    onOpenActions={(r) => setActionsDocumentId(r.documentId)}
                    onOpenAppealActions={(r) => setActionsAppealId(r.appealId)}
                    cancellingKey={cancellingKey}
                  />
                ) : null}
                {inWeekPersonalCount > 0 ? (
                  <Link
                    to="/calendar"
                    className={`block px-4 sm:px-5 py-3 text-sm text-brand-800 hover:bg-brand-50 focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-brand-600 min-h-11 ${
                      inWeekFileReminders.reminders.length + inWeekFileReminders.appealReminders.length > 0
                        ? 'border-t border-gray-100'
                        : ''
                    }`}
                  >
                    تذكيرات شخصية هذا الأسبوع ({inWeekPersonalCount}) — عرض في التقويم ←
                  </Link>
                ) : null}
              </>
            )}
          </div>

        </>
      ) : null}

      {actionsDocumentId != null && (
        <ExecutionActionsModal
          documentId={actionsDocumentId}
          onClose={() => setActionsDocumentId(null)}
          onChanged={() => { void remindersQuery.refetch(); }}
        />
      )}
      {actionsAppealId != null && (
        <AppealActionsModal
          appealId={actionsAppealId}
          onClose={() => setActionsAppealId(null)}
          onChanged={() => { void appealRemindersQuery.refetch(); }}
          canWrite={isLawyer}
        />
      )}
    </div>
  );
}
