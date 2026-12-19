import { useCallback, useState } from 'react';
import { Link } from 'react-router-dom';
import type { AppealReminderDto, ReminderDto } from '../../types';
import { richToPlainText } from '../../utils/richText';
import { appealReminderTitle, borrowerFullName, dueLabel } from './dashboardFormat';
import { ReminderViewModal, type ReminderViewItem } from './ReminderViewModal';

const REMINDER_COLOR_STYLES: Record<string, string> = {
  'أحمر': 'bg-danger-100 text-danger-700 border-danger-200',
  'بنفسجي': 'bg-gray-100 text-gray-700 border-gray-200',
  'أصفر': 'bg-warning-100 text-warning-700 border-warning-200',
};

const REMINDER_COLOR_DOTS: Record<string, string> = {
  'أحمر': '#dc2626',
  'بنفسجي': '#9333ea',
  'أصفر': '#f59e0b',
};

/** عنصر موحّد للعرض: تذكير ملف أو تذكير استئناف، مرتّبان معًا بالأقرب أولًا. */
type UnifiedReminder =
  | { kind: 'file'; dueDate: string; r: ReminderDto }
  | { kind: 'appeal'; dueDate: string; r: AppealReminderDto };

/** عمود الأزرار الموحّد: إلغاء التذكير (اختياري) فوق «عرض التذكير». */
function ReminderRowActions({
  isCancelling,
  onCancel,
  onView,
}: {
  isCancelling: boolean;
  onCancel?: () => void;
  onView: () => void;
}) {
  return (
    <div className="shrink-0 flex flex-col items-stretch gap-1.5">
      {onCancel && (
        <button
          type="button"
          onClick={onCancel}
          disabled={isCancelling}
          className="min-h-11 px-2 py-1 rounded-lg text-[11px] font-medium border border-gray-200 text-gray-600 hover:text-danger-700 hover:border-danger-200 hover:bg-danger-50 disabled:opacity-50 transition-colors whitespace-nowrap"
        >
          {isCancelling ? 'جارِ الإلغاء...' : 'إلغاء التذكير'}
        </button>
      )}
      <button
        type="button"
        onClick={onView}
        className="min-h-11 px-2 py-1 rounded-lg text-[11px] font-medium border border-brand-200 text-brand-800 hover:bg-brand-50 transition-colors whitespace-nowrap"
      >
        عرض التذكير
      </button>
    </div>
  );
}

/**
 * قائمة تذكيرات مشتركة للمحامي ورئيس القسم، تضم تذكيرات الملفات وتذكيرات
 * الاستئنافات مرتبة معًا بالأقرب أولاً.
 * زر «إلغاء التذكير» يظهر فقط عند تمرير onCancel (المحامي)،
 * ويبقى العرض قراءة فقط لرئيس القسم.
 */
export function ReminderList({
  reminders,
  appealReminders = [],
  onCancel,
  onCancelAppeal,
  onOpenActions,
  onOpenAppealActions,
  cancellingKey,
}: {
  reminders: ReminderDto[];
  /** تذكيرات إجراءات الاستئنافات التي يتابعها المحامي. */
  appealReminders?: AppealReminderDto[];
  onCancel?: (r: ReminderDto) => void;
  onCancelAppeal?: (r: AppealReminderDto) => void;
  /** فتح نافذة الإجراءات والملاحظات لملف من نافذة «عرض التذكير». */
  onOpenActions?: (r: ReminderDto) => void;
  /** فتح نافذة إجراءات الاستئناف من نافذة «عرض التذكير». */
  onOpenAppealActions?: (r: AppealReminderDto) => void;
  cancellingKey?: string | null;
}) {
  const [viewing, setViewing] = useState<ReminderViewItem | null>(null);
  const closeView = useCallback(() => setViewing(null), []);
  const unified: UnifiedReminder[] = [
    ...reminders.map((r) => ({ kind: 'file' as const, dueDate: r.dueDate, r })),
    ...appealReminders.map((r) => ({ kind: 'appeal' as const, dueDate: r.dueDate, r })),
  ].sort((a, b) => a.dueDate.localeCompare(b.dueDate));

  const openActions = (() => {
    if (!viewing) return undefined;
    if (viewing.kind === 'file') {
      return onOpenActions
        ? () => {
            onOpenActions(viewing.r);
            closeView();
          }
        : undefined;
    }
    return onOpenAppealActions
      ? () => {
          onOpenAppealActions(viewing.r);
          closeView();
        }
      : undefined;
  })();

  return (
    <>
      <ul className="divide-y divide-gray-100 max-h-[420px] overflow-y-auto">
        {unified.map((item) => {
          if (item.kind === 'appeal') {
          const r = item.r;
          const due = dueLabel(r.dueDate);
          const dot = REMINDER_COLOR_DOTS[r.reminderColor ?? ''];
          const isCancelling = cancellingKey === `appeal-${r.actionId}`;
          return (
            <li key={`appeal-${r.appealId}-${r.actionId}`}>
              <div className="flex items-center gap-3 px-4 sm:px-5 py-3">
                <span
                  className="shrink-0 w-2.5 h-2.5 rounded-full"
                  style={{ backgroundColor: dot ?? '#9ca3af' }}
                  aria-hidden="true"
                />
                <Link to={`/appeals/${r.appealId}`} className="min-w-0 flex-1 group min-h-11">
                  <span className="block font-medium text-gray-800 group-hover:text-brand-700 truncate">
                    <span className="text-[11px] px-2 py-0.5 rounded-full bg-danger-50 text-danger-700 border border-danger-200 ml-1">
                      استئناف
                    </span>
                    {appealReminderTitle(r)}
                  </span>
                  <span className="block text-sm text-gray-500 truncate mt-0.5">{richToPlainText(r.actionText)}</span>
                </Link>
                <span className="shrink-0 flex flex-col items-end gap-1.5">
                  {r.dueDateSuspect ? (
                    <span className="text-[11px] px-2 py-0.5 rounded-full border bg-warning-50 text-warning-700 border-warning-200">
                      تاريخ مشتبه — تحقق
                    </span>
                  ) : null}
                  {r.reminderColor ? (
                    <span
                      className={`text-[11px] px-2 py-0.5 rounded-full border ${
                        REMINDER_COLOR_STYLES[r.reminderColor] ?? 'bg-gray-100 text-gray-700 border-gray-200'
                      }`}
                    >
                      {r.reminderColor}
                    </span>
                  ) : null}
                  <span className={`text-[11px] px-2 py-0.5 rounded-full border ${due.tone}`}>{due.text}</span>
                </span>
                <ReminderRowActions
                  isCancelling={isCancelling}
                  onCancel={onCancelAppeal ? () => onCancelAppeal(r) : undefined}
                  onView={() => setViewing({ kind: 'appeal', r })}
                />
              </div>
            </li>
          );
        }

        const r = item.r;
        const due = dueLabel(r.dueDate);
        const dot = REMINDER_COLOR_DOTS[r.reminderColor ?? ''];
        const isCancelling = cancellingKey === String(r.actionId);
        return (
          <li key={`${r.documentId}-${r.actionId}`}>
            <div className="flex items-center gap-3 px-4 sm:px-5 py-3">
              <span
                className="shrink-0 w-2.5 h-2.5 rounded-full"
                style={{ backgroundColor: dot ?? '#9ca3af' }}
                aria-hidden="true"
              />
              <Link
                to={`/documents/${r.documentId}`}
                className="min-w-0 flex-1 group min-h-11"
              >
                <span className="block font-medium text-gray-800 group-hover:text-brand-700 truncate">
                  {borrowerFullName(r)}
                </span>
                <span className="block text-sm text-gray-500 truncate mt-0.5">{richToPlainText(r.actionText)}</span>
              </Link>
              <span className="shrink-0 flex flex-col items-end gap-1.5">
                {r.dueDateSuspect ? (
                  <span className="text-[11px] px-2 py-0.5 rounded-full border bg-warning-50 text-warning-700 border-warning-200">
                    تاريخ مشتبه — تحقق
                  </span>
                ) : null}
                {r.reminderColor ? (
                  <span
                    className={`text-[11px] px-2 py-0.5 rounded-full border ${
                      REMINDER_COLOR_STYLES[r.reminderColor] ?? 'bg-gray-100 text-gray-700 border-gray-200'
                    }`}
                  >
                    {r.reminderColor}
                  </span>
                ) : null}
                <span className={`text-[11px] px-2 py-0.5 rounded-full border ${due.tone}`}>{due.text}</span>
              </span>
              <ReminderRowActions
                isCancelling={isCancelling}
                onCancel={onCancel ? () => onCancel(r) : undefined}
                onView={() => setViewing({ kind: 'file', r })}
              />
            </div>
          </li>
        );
      })}
      </ul>
      {viewing && (
        <ReminderViewModal
          item={viewing}
          onClose={closeView}
          onOpenActions={openActions}
        />
      )}
    </>
  );
}
