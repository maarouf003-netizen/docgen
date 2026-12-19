import { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { useReminderCancellation } from '../hooks/useReminderCancellation';
import { DayRemindersModal, PersonalForm } from '../components/dashboard/DayRemindersModal';
import { LawyerCalendar } from '../components/dashboard/LawyerCalendar';
import { ReminderList } from '../components/dashboard/ReminderList';
import ExecutionActionsModal from '../components/ExecutionActionsModal';
import AppealActionsModal from '../components/appeal/AppealActionsModal';
import {
  dayLabelOf,
  dotTone,
  groupRemindersByDay,
  nextOccurrenceKey,
  parseDayKey,
  toDayKey,
} from '../components/dashboard/personalReminders';
import type { AppealReminderDto, PersonalReminderDto, ReminderDto } from '../types';

/** ثوابت فراغ ثابتة الهوية: تُبقي مراجع `useMemo` مستقرة قبل وصول البيانات. */
const EMPTY_REMINDERS: ReminderDto[] = [];
const EMPTY_APPEAL_REMINDERS: AppealReminderDto[] = [];
const EMPTY_PERSONAL_REMINDERS: PersonalReminderDto[] = [];

/**
 * صفحة التقويم (`/calendar` — محامي فقط): التقويم العربي الكامل مع نافذة اليوم،
 * وتحته **جميع** التذكيرات — ملف/استئناف كاملة، والشخصية بتعريفاتها (عنوان +
 * تكرار + الوقوع التالي) مع إنجاز/تعديل/حذف. لوحة التحكم تُبقي نسختها المصغرة
 * (التقويم + تذكيرات الأسبوع).
 */
export default function CalendarPage() {
  const { user } = useAuth();
  const userReady = Boolean(user);
  const queryClient = useQueryClient();

  // `P6-01g/13` — ثلاث قوائم مستقلة بمفاتيح ثابتة؛ كل استعلام يحمل `signal` للإلغاء.
  // فشل إعادة الجلب الخلفية يُبقي آخر قائمة ناجحة (لا يمسحها) وتُعرض تنبيهات غير حاجبة.
  const remindersQuery = useQuery({
    queryKey: ['reminders'],
    enabled: userReady,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<ReminderDto[]>('/reminders', { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const appealRemindersQuery = useQuery({
    queryKey: ['appeals', 'reminders'],
    enabled: userReady,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<AppealReminderDto[]>('/appeals/reminders', { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const personalQuery = useQuery({
    queryKey: ['personal-reminders'],
    enabled: userReady,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PersonalReminderDto[]>('/personal-reminders', { signal });
      return Array.isArray(data) ? data : [];
    },
  });

  const reminders = remindersQuery.data ?? EMPTY_REMINDERS;
  const appealReminders = appealRemindersQuery.data ?? EMPTY_APPEAL_REMINDERS;
  const personalReminders = personalQuery.data ?? EMPTY_PERSONAL_REMINDERS;
  const remindersError = remindersQuery.isError ? getApiErrorMessage(remindersQuery.error) : '';
  const appealRemindersError = appealRemindersQuery.isError
    ? getApiErrorMessage(appealRemindersQuery.error)
    : '';
  const personalError = personalQuery.isError ? getApiErrorMessage(personalQuery.error) : '';
  // جلب أولي فقط حين لا قائمة ناجحة بعد: فشل إحدى القائمتين لا يخفي الأخرى
  // خلف «جارِ التحميل…» عند إعادة محاولتها.
  const filePending = remindersQuery.isPending && appealRemindersQuery.isPending;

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

  // نافذة الإجراءات والملاحظات المفتوحة من «عرض التذكير».
  const [actionsDocumentId, setActionsDocumentId] = useState<number | null>(null);
  const [actionsAppealId, setActionsAppealId] = useState<number | null>(null);

  const [selectedDay, setSelectedDay] = useState<string | null>(null);
  const dayOccurrences = useMemo(() => {
    if (!selectedDay) return [];
    const day = parseDayKey(selectedDay);
    if (!day) return [];
    return groupRemindersByDay([...reminders, ...appealReminders], personalReminders, day, day).get(selectedDay) ?? [];
  }, [selectedDay, reminders, appealReminders, personalReminders]);

  const refreshAll = () => {
    void queryClient.invalidateQueries({ queryKey: ['reminders'] });
    void queryClient.invalidateQueries({ queryKey: ['appeals', 'reminders'] });
    void queryClient.invalidateQueries({ queryKey: ['personal-reminders'] });
  };
  const refreshPersonal = () => {
    void queryClient.invalidateQueries({ queryKey: ['personal-reminders'] });
  };

  const todayKey = toDayKey(new Date());
  const fileCount = reminders.length + appealReminders.length;

  return (
    <div className="max-w-7xl mx-auto">
      <h2 className="text-xl sm:text-2xl font-bold text-gray-900 mb-6 text-balance">التقويم</h2>

      <section aria-label="التقويم الشهري" className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5">
        <LawyerCalendar
          reminders={[...reminders, ...appealReminders]}
          personal={personalReminders}
          weekStartsOn="sunday"
          selectedDay={selectedDay}
          onSelectDay={setSelectedDay}
        />
      </section>

      {selectedDay ? (
        <DayRemindersModal
          dayKey={selectedDay}
          occurrences={dayOccurrences}
          onClose={() => setSelectedDay(null)}
          onChanged={refreshAll}
        />
      ) : null}

      <section aria-label="تذكيرات الملفات والاستئنافات" className="bg-white rounded-2xl shadow-sm border border-gray-100 flex flex-col overflow-hidden mt-6">
        <div className="flex items-center gap-2 px-4 sm:px-5 py-4 border-b border-gray-100">
          <span className="w-2 h-2 rounded-full bg-warning-500" aria-hidden="true" />
          <h3 className="font-bold text-gray-900">تذكيرات الملفات والاستئنافات</h3>
          <span
            aria-label="عدد تذكيرات الملفات والاستئنافات"
            className="text-xs bg-gray-100 text-gray-800 rounded-full px-2 py-0.5 font-medium tabular-nums"
          >
            {filePending || remindersError || appealRemindersError ? '—' : fileCount}
          </span>
        </div>
        {(actionError || remindersError || appealRemindersError) && (
          <div className="px-4 sm:px-5 py-2.5 bg-danger-50 border-b border-danger-100 flex items-center justify-between gap-3 flex-wrap">
            <p role="alert" className="text-danger-700 text-sm">
              {actionError || remindersError || appealRemindersError}
            </p>
            <button
              type="button"
              onClick={() => {
                void remindersQuery.refetch();
                void appealRemindersQuery.refetch();
              }}
              className="min-h-11 px-4 rounded-lg border border-danger-300 hover:bg-danger-100 text-danger-900 text-sm font-medium"
            >
              إعادة المحاولة
            </button>
          </div>
        )}
        {filePending ? (
          <div className="p-10 text-center">
            <p className="text-gray-500 text-sm motion-safe:animate-pulse">جارِ تحميل التذكيرات…</p>
          </div>
        ) : fileCount === 0 && !remindersError && !appealRemindersError ? (
          <div className="p-10 text-center">
            <p className="text-gray-400 text-sm">لا توجد تذكيرات ملفات حالياً</p>
          </div>
        ) : (
          <ReminderList
            reminders={reminders}
            appealReminders={appealReminders}
            onCancel={cancelReminder}
            onCancelAppeal={cancelAppealReminder}
            onOpenActions={(r) => setActionsDocumentId(r.documentId)}
            onOpenAppealActions={(r) => setActionsAppealId(r.appealId)}
            cancellingKey={cancellingKey}
          />
        )}
      </section>

      <PersonalDefinitionsSection
        personal={personalReminders}
        pending={personalQuery.isPending}
        loadError={personalError}
        onChanged={refreshPersonal}
        onRetry={() => { void personalQuery.refetch(); }}
        todayKey={todayKey}
      />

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
          canWrite={user?.role === 'lawyer'}
        />
      )}
    </div>
  );
}

function PersonalDefinitionsSection({
  personal,
  pending,
  loadError,
  onChanged,
  onRetry,
  todayKey,
}: {
  personal: PersonalReminderDto[];
  pending: boolean;
  loadError: string;
  onChanged: () => void;
  onRetry: () => void;
  todayKey: string;
}) {
  const [editingId, setEditingId] = useState<number | null>(null);
  const [deleting, setDeleting] = useState<PersonalReminderDto | null>(null);

  // الأفعال عبر `useMutation`: الحالة `isPending` تعطّل الزر المحدد، والخطأ يُعرض
  // بنص `getApiErrorMessage` — والتحديث يأتي من إبطال مفتاح القائمة بعد النجاح.
  const toggleMutation = useMutation({
    mutationFn: async (p: PersonalReminderDto) => {
      const next = nextOccurrenceKey(p);
      if (!next) return;
      await api.patch(`/personal-reminders/${p.id}/occurrences`, {
        occurrenceDate: next,
        done: true,
        version: p.version,
      });
    },
    onSuccess: onChanged,
  });
  const deleteMutation = useMutation({
    mutationFn: async (p: PersonalReminderDto) => {
      await api.delete(`/personal-reminders/${p.id}`);
    },
    onSuccess: () => {
      setDeleting(null);
      setEditingId(null);
      onChanged();
    },
  });

  const toggleNext = (p: PersonalReminderDto) => {
    if (toggleMutation.isPending) return;
    // خطأ فعل سابق لا يظل معروضًا فوق فعل جديد ناجح.
    deleteMutation.reset();
    toggleMutation.mutate(p);
  };

  const confirmDelete = () => {
    if (!deleting || deleteMutation.isPending) return;
    toggleMutation.reset();
    deleteMutation.mutate(deleting);
  };

  const actingKey = toggleMutation.isPending && toggleMutation.variables
    ? `done-${toggleMutation.variables.id}`
    : null;
  const deletingNow =
    deleteMutation.isPending && deleteMutation.variables?.id === deleting?.id;
  const error =
    (toggleMutation.isError ? getApiErrorMessage(toggleMutation.error) : '') ||
    (deleteMutation.isError ? getApiErrorMessage(deleteMutation.error) : '');

  return (
    <section aria-label="التذكيرات الشخصية" className="bg-white rounded-2xl shadow-sm border border-gray-100 flex flex-col overflow-hidden mt-6">
      <div className="flex items-center gap-2 px-4 sm:px-5 py-4 border-b border-gray-100">
        <span className="w-2 h-2 rounded-full bg-gray-500" aria-hidden="true" />
        <h3 className="font-bold text-gray-900">التذكيرات الشخصية</h3>
        <span
          aria-label="عدد التذكيرات الشخصية"
          className="text-xs bg-gray-100 text-gray-800 rounded-full px-2 py-0.5 font-medium tabular-nums"
        >
          {pending || loadError ? '—' : personal.length}
        </span>
      </div>

      {(error || loadError) ? (
        <div className="px-4 sm:px-5 py-2.5 bg-danger-50 border-b border-danger-100 flex items-center justify-between gap-3 flex-wrap">
          <p role="alert" className="text-danger-700 text-sm">{error || loadError}</p>
          {!error && (
            <button
              type="button"
              onClick={onRetry}
              className="min-h-11 px-4 rounded-lg border border-danger-300 hover:bg-danger-100 text-danger-900 text-sm font-medium"
            >
              إعادة المحاولة
            </button>
          )}
        </div>
      ) : null}

      {deleting ? (
        <div className="mx-4 sm:mx-5 mt-4 border border-danger-200 bg-danger-50 rounded-2xl p-4" role="alert">
          <p className="text-sm text-danger-900 font-medium break-words">
            حذف «{deleting.title}» مع كل تكراراته؟ لا يمكن التراجع.
          </p>
          <div className="flex gap-2 mt-3">
            <button
              type="button"
              onClick={confirmDelete}
              disabled={deleteMutation.isPending}
              className="min-h-11 px-4 rounded-lg bg-danger-600 hover:bg-danger-700 text-white text-sm font-medium disabled:opacity-50 focus-visible:ring-2 focus-visible:ring-danger-600"
            >
              {deletingNow ? 'جارٍ الحذف…' : 'تأكيد الحذف'}
            </button>
            <button
              type="button"
              onClick={() => setDeleting(null)}
              className="min-h-11 px-4 rounded-lg border border-gray-200 text-sm hover:bg-gray-50 focus-visible:ring-2 focus-visible:ring-brand-600"
            >
              تراجع
            </button>
          </div>
        </div>
      ) : null}

      {pending ? (
        <div className="p-10 text-center">
          <p className="text-gray-500 text-sm motion-safe:animate-pulse">جارِ تحميل التذكيرات الشخصية…</p>
        </div>
      ) : personal.length === 0 && !loadError ? (
        <div className="p-10 text-center">
          <p className="text-gray-400 text-sm">لا تذكيرات شخصية — أضفها من أي يوم في التقويم أعلاه</p>
        </div>
      ) : (
        <ul className="divide-y divide-gray-100">
          {personal.map((p) => {
            const next = nextOccurrenceKey(p);
            const doneKey = `done-${p.id}`;
            return (
              <li key={p.id} className="px-4 sm:px-5 py-3">
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <p className="font-medium text-gray-900 break-words">{p.title}</p>
                    {p.notes ? (
                      <p className="text-xs text-gray-500 mt-0.5 break-words line-clamp-2">{p.notes}</p>
                    ) : null}
                    <p className="text-xs text-gray-400 mt-1">
                      {p.recurrence}
                      {p.recurrenceEnd ? ` · حتى ${p.recurrenceEnd}` : ' · بلا نهاية'}
                      {next ? ` · الوقوع التالي: ${dayLabelOf(next)}` : ' · انتهت التكرارات'}
                    </p>
                  </div>
                  <span
                    className={`w-2.5 h-2.5 rounded-full shrink-0 mt-1.5 ${dotTone(p.color)}`}
                    aria-hidden="true"
                  />
                </div>
                {editingId === p.id ? (
                  <div className="mt-2">
                    <PersonalForm
                      key={`cal-edit-${p.id}`}
                      dayKey={todayKey}
                      initial={p}
                      onClose={() => setEditingId(null)}
                      onSaved={() => {
                        setEditingId(null);
                        onChanged();
                      }}
                    />
                  </div>
                ) : (
                  <div className="flex flex-wrap gap-2 mt-2">
                    {next ? (
                      <button
                        type="button"
                        onClick={() => toggleNext(p)}
                        disabled={actingKey === doneKey}
                        className="min-h-11 px-3 rounded-lg text-xs font-medium border border-gray-200 hover:bg-gray-50 disabled:opacity-50 focus-visible:ring-2 focus-visible:ring-brand-600"
                      >
                        تم
                      </button>
                    ) : null}
                    <button
                      type="button"
                      onClick={() => setEditingId(p.id)}
                      className="min-h-11 px-3 rounded-lg text-xs font-medium border border-gray-200 hover:bg-gray-50 focus-visible:ring-2 focus-visible:ring-brand-600"
                    >
                      تعديل
                    </button>
                    <button
                      type="button"
                      onClick={() => setDeleting(p)}
                      className="min-h-11 px-3 rounded-lg text-xs font-medium text-danger-700 hover:bg-danger-50 focus-visible:ring-2 focus-visible:ring-danger-600"
                    >
                      حذف
                    </button>
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
