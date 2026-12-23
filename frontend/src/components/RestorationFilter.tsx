/** قيم فلتر القائمة الموحّد: «مرمم» أو «حجوز احتياطية». */
const RESTORATION_OPTION = 'مرمم';
const PRECAUTIONARY_OPTION = 'حجوز احتياطية';

export type RestorationFilterValue = '' | 'restoration' | 'precautionary';

export type RestorationFilterProps = {
  /** القيمة الحالية من حالة الصفحة: '' (الكل) أو 'restoration' (مرمم) أو 'precautionary' (حجوز احتياطية). */
  side: string;
  /** يُستدعى بالقيمة الجديدة على مستوى الخادم. */
  onChange: (side: RestorationFilterValue) => void;
  /** تفعيل خيار «حجوز احتياطية» (القائمة الرئيسية فقط افتراضيًا). */
  allowPrecautionary?: boolean;
  /** معرّف العنصر (لربط <label htmlFor>) — اختياري؛ والاسم الميسَّر عبر aria-label دائمًا. */
  id?: string;
  /** أصناف تخطيط إضافية (عرض/موضع) من الصفحة المستهلكة. */
  className?: string;
};

/**
 * منتقي «مرمم» المشترك — المصدر الوحيد لفلتر صفة «الجهة العامة طالبة ترميم» في صفحات القوائم،
 * مع خيار «حجوز احتياطية» عند تفعيله في القائمة الرئيسية.
 */
export function RestorationFilter({
  side,
  onChange,
  allowPrecautionary = false,
  id,
  className,
}: RestorationFilterProps) {
  const value =
    side === 'restoration'
      ? RESTORATION_OPTION
      : side === 'precautionary' && allowPrecautionary
        ? PRECAUTIONARY_OPTION
        : '';
  return (
    <select
      id={id}
      name="side"
      value={value}
      onChange={(e) => {
        const next = e.target.value;
        if (next === RESTORATION_OPTION) onChange('restoration');
        else if (next === PRECAUTIONARY_OPTION && allowPrecautionary) onChange('precautionary');
        else onChange('');
      }}
      aria-label={allowPrecautionary ? 'فلترة الملفات' : 'فلترة مرمم'}
      className={`min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500 ${className ?? ''}`}
    >
      <option value="">كل الملفات</option>
      <option value={RESTORATION_OPTION}>{RESTORATION_OPTION}</option>
      {allowPrecautionary && (
        <option value={PRECAUTIONARY_OPTION}>{PRECAUTIONARY_OPTION}</option>
      )}
    </select>
  );
}
