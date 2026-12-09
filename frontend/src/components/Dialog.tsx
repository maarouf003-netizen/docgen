import {
  useEffect,
  useId,
  useRef,
  type KeyboardEvent,
  type ReactNode,
  type RefObject,
} from 'react';
import { createPortal } from 'react-dom';
import { useFocusTrap } from '../hooks/useFocusTrap';

/**
 * حوار موحّد (`M-4`): غلاف واحد يضمن ما كان ناقصًا في النوافذ المتفرقة:
 * - `role="dialog"` + `aria-modal` + `aria-labelledby` لعنوان مرئي حقيقي.
 * - حبس التركيز داخل اللوحة (`Tab`/`Shift+Tab`) وإعادته إلى العنصر السابق عند الإغلاق.
 * - `Escape` يغلق (إلا أثناء عملية غير قابلة للإلغاء)، وقفل تمرير الخلفية.
 *
 * يُركَّب في `document.body` عبر portal حتى لا تتأثر اللوحة بـ`overflow`/`z-index`
 * لأي حاوية أب. يُركَّب المحتوى عند `open` فقط كي يعمل حبس التركيز عند الظهور.
 */
export interface DialogProps {
  open?: boolean;
  title: string;
  onClose: () => void;
  children: ReactNode;
  /** `alertdialog` للتحذيرات التي تتطلب تأكيدًا صريحًا. */
  role?: 'dialog' | 'alertdialog';
  /** عنصر يُركَّز عند الفتح بدل اللوحة نفسها (مثلًا زر التأكيد). */
  initialFocusRef?: RefObject<HTMLElement | null>;
  /** تعطيل الإغلاق بـ`Escape`/زر × أثناء الحفظ. */
  closeDisabled?: boolean;
  /** إخفاء زر × (للتحذيرات التي لها أزرار قرار صريحة). */
  hideCloseButton?: boolean;
  panelClassName?: string;
  bodyClassName?: string;
  headerClassName?: string;
  overlayClassName?: string;
}

let bodyScrollLocks = 0;
let previousBodyOverflow = '';

function lockBodyScroll() {
  if (bodyScrollLocks === 0) {
    previousBodyOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
  }
  bodyScrollLocks += 1;
}

function unlockBodyScroll() {
  bodyScrollLocks = Math.max(0, bodyScrollLocks - 1);
  if (bodyScrollLocks === 0) {
    document.body.style.overflow = previousBodyOverflow;
  }
}

export default function Dialog({ open = true, ...props }: DialogProps) {
  if (!open) return null;
  return <DialogContent {...props} />;
}

function DialogContent({
  title,
  onClose,
  children,
  role = 'dialog',
  initialFocusRef,
  closeDisabled = false,
  hideCloseButton = false,
  panelClassName,
  bodyClassName,
  headerClassName,
  overlayClassName,
}: Omit<DialogProps, 'open'>) {
  const titleId = useId();
  const panelRef = useFocusTrap<HTMLDivElement>();
  const previouslyFocusedRef = useRef<HTMLElement | null>(null);

  useEffect(() => {
    previouslyFocusedRef.current =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;
    lockBodyScroll();
    (initialFocusRef?.current ?? panelRef.current)?.focus();
    return () => {
      unlockBodyScroll();
      const target = previouslyFocusedRef.current;
      if (target?.isConnected) target.focus();
    };
  }, [initialFocusRef, panelRef]);

  const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key !== 'Escape' || closeDisabled) return;
    event.preventDefault();
    event.stopPropagation();
    onClose();
  };

  return createPortal(
    <div
      className={`fixed inset-0 z-50 flex items-start sm:items-center justify-center overflow-y-auto overscroll-contain bg-black/50 p-4 ${overlayClassName ?? ''}`}
      dir="rtl"
      role="presentation"
    >
      <div
        ref={panelRef}
        role={role}
        aria-modal="true"
        aria-labelledby={titleId}
        tabIndex={-1}
        onKeyDown={handleKeyDown}
        className={`w-full bg-white rounded-xl shadow-xl focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 ${panelClassName ?? 'max-w-lg'}`}
      >
        <div
          className={`flex items-center justify-between px-5 py-4 border-b border-gray-200 ${headerClassName ?? ''}`}
        >
          <h2 id={titleId} className="text-lg font-bold text-gray-800 text-balance">
            {title}
          </h2>
          {!hideCloseButton && (
            <button
              type="button"
              onClick={onClose}
              disabled={closeDisabled}
              className="text-gray-400 hover:text-gray-600 text-xl leading-none px-2 min-h-11 disabled:opacity-40 rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
              aria-label="إغلاق"
            >
              ×
            </button>
          )}
        </div>
        <div className={bodyClassName ?? 'px-5 py-4'}>{children}</div>
      </div>
    </div>,
    document.body,
  );
}
