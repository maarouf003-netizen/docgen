/** قيمة «مرمم» المعروضة في المنتقي — مصدر واحد. */
const RESTORATION_OPTION = 'مرمم';

export type RestorationFilterProps = {
  /** الصفة الحالية من حالة الصفحة: '' (الكل) أو 'restoration' (مرمم). */
  side: string;
  /** يُستدعى بالقيمة الجديدة على مستوى الخادم: '' أو 'restoration'. */
  onChange: (side: '' | 'restoration') => void;
  /** معرّف العنصر (لربط <label htmlFor>) — اختياري؛ والاسم الميسَّر عبر aria-label دائمًا. */
  id?: string;
  /** أصناف تخطيط إضافية (عرض/موضع) من الصفحة المستهلكة. */
  className?: string;
};

/**
 * منتقي «مرمم» المشترك — المصدر الوحيد لفلتر صفة «الجهة العامة طالبة ترميم» في صفحات القوائم
 * الخمس (`DocumentsList`/`ArchivedDocumentsList`/`PortalFiles`/`Rotation`/`StrikeOffReminders`).
 * يوحّد النسخ بلا تغيير سلوك ولا `aria-label` («فلترة مرمم»).
 */
export function RestorationFilter({ side, onChange, id, className }: RestorationFilterProps) {
  return (
    <select
      id={id}
      name="side"
      value={side === 'restoration' ? RESTORATION_OPTION : ''}
      onChange={(e) => onChange(e.target.value === RESTORATION_OPTION ? 'restoration' : '')}
      aria-label="فلترة مرمم"
      className={`min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 ${className ?? ''}`}
    >
      <option value="">كل الملفات</option>
      <option value={RESTORATION_OPTION}>{RESTORATION_OPTION}</option>
    </select>
  );
}
