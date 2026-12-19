import { isRestoration } from '../utils/documentDisplay';

/**
 * شارة «مرمم» — تميّز ملف «الجهة العامة طالبة ترميم» في القوائم وصفحة العرض.
 * تُعرض فقط لصفة الترميم (لا شيء لغيرها)، فلا تكسر تخطيط الصفوف الأخرى.
 */
export default function RestorationBadge({ side }: { side?: string | null }) {
  if (!isRestoration(side)) return null;
  return (
    <span
      className="text-xs px-2 py-1 rounded-full shrink-0 bg-warning-100 text-warning-800 font-bold"
      title="ملف مُرمَّم — الجهة العامة طالبة ترميم"
    >
      مرمم
    </span>
  );
}
