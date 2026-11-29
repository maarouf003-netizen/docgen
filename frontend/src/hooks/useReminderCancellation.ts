import { useState } from 'react';
import { api, getApiErrorMessage } from '../api/client';
import type { AppealReminderDto, ReminderDto } from '../types';

/**
 * مخزن قائمة التذكيرات المعروضة — عقد حدّي واحد يفصل منطق الإلغاء المشترك عن
 * مصدر البيانات: `useCancellableRequest` أو مخزَّن `TanStack Query` (كلٌّ يمرّر
 * دالة حذف موضعي تحدّث ما يراه المستخدم فورًا بعد نجاح الحذف الخادمي).
 */
export interface ReminderListStore<T> {
  /** يحذف من القائمة المعروضة كل عنصر يطابق الشرط. */
  removeWhere: (predicate: (item: T) => boolean) => void;
}

/**
 * إلغاء تذكيرات الملف/الاستئناف (حذف التذكير لا الإجراء) — منطق مشترك بين
 * لوحة المحامي وصفحة التقويم: يُحدّث القائمة محليًا فور النجاح.
 */
export function useReminderCancellation(
  reminders: ReminderListStore<ReminderDto>,
  appealReminders: ReminderListStore<AppealReminderDto>,
) {
  const [cancellingKey, setCancellingKey] = useState<string | null>(null);
  const [actionError, setActionError] = useState('');

  const cancelReminder = async (r: ReminderDto) => {
    const key = String(r.actionId);
    setCancellingKey(key);
    setActionError('');
    try {
      await api.delete(`/documents/${r.documentId}/actions/${r.actionId}/reminder`);
      reminders.removeWhere((x) => x.actionId === r.actionId);
    } catch (err) {
      setActionError(getApiErrorMessage(err));
    } finally {
      setCancellingKey(null);
    }
  };

  const cancelAppealReminder = async (r: AppealReminderDto) => {
    const key = `appeal-${r.actionId}`;
    setCancellingKey(key);
    setActionError('');
    try {
      await api.delete(`/appeals/${r.appealId}/actions/${r.actionId}/reminder`);
      appealReminders.removeWhere((x) => x.actionId === r.actionId);
    } catch (err) {
      setActionError(getApiErrorMessage(err));
    } finally {
      setCancellingKey(null);
    }
  };

  return { cancellingKey, actionError, cancelReminder, cancelAppealReminder };
}
