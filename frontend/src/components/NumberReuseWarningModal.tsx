import { useRef } from 'react';
import Dialog from './Dialog';

/**
 * نافذة تحذير إعادة استخدام رقم أساس: تعرض رسالة النطاق فقط (سنة/نوع/دائرة)
 * وتعيد الإرسال برمز التحذير الصادر من الخادم عند تأكيد المستخدم. تستخدم الحوار
 * الموحّد (`M-4`) فتحصُل على حبس تركيز و`Escape`/قفل تمرير وإرجاع التركيز.
 */
export default function NumberReuseWarningModal({
  message,
  busy,
  onConfirm,
  onCancel,
}: {
  message: string;
  busy?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}) {
  const confirmRef = useRef<HTMLButtonElement>(null);

  return (
    <Dialog
      role="alertdialog"
      title="تأكيد رقم أساس مستخدم"
      onClose={onCancel}
      closeDisabled={busy}
      hideCloseButton
      initialFocusRef={confirmRef}
      overlayClassName="z-[60]"
      panelClassName="max-w-md"
      headerClassName="border-warning-200 bg-warning-50"
      bodyClassName="space-y-4 px-5 py-4"
    >
      <p className="text-sm leading-7 text-gray-700">{message}</p>
      <div className="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          onClick={onCancel}
          disabled={busy}
          className="min-h-11 rounded-lg border border-gray-300 px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500 disabled:opacity-50"
        >
          إلغاء
        </button>
        <button
          ref={confirmRef}
          type="button"
          onClick={onConfirm}
          disabled={busy}
          className="min-h-11 rounded-lg bg-warning-700 px-5 py-2 text-sm font-medium text-white hover:bg-warning-800 focus:outline-none focus-visible:ring-2 focus-visible:ring-warning-500 disabled:opacity-50"
        >
          {busy ? 'جارِ الإدخال…' : 'إدخال على أي حال'}
        </button>
      </div>
    </Dialog>
  );
}
