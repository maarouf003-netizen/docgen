import type {
  AppealReminderDto,
  HeadAlertTargetType,
  ManagerLawyerMetric,
  ManagerStatsDto,
  MonthlyStatDto,
  ReminderDto,
  StatsPeriod,
  StatsTrendMetric,
} from '../../types';
import { tripleName } from '../../utils/documentDisplay';
import type { PeriodOption, PeriodSelection } from './dashboardTypes';

export const TARGET_TYPE_LABELS: Record<HeadAlertTargetType, string> = {
  document: 'مرتبط بملف',
  lawyer: 'رسالة لمحامٍ',
  branch: 'تعميم للفرع',
  head: 'مرحلة إنابة',
};

export const TARGET_TYPE_BADGES: Record<HeadAlertTargetType, string> = {
  document: 'bg-gray-100 text-gray-700 border-gray-200',
  lawyer: 'bg-gray-100 text-gray-700 border-gray-200',
  branch: 'bg-gray-100 text-gray-700 border-gray-200',
  head: 'bg-slate-100 text-slate-700 border-slate-200',
};

/**
 * تسمية نوع التنبيه واعية بالاستئناف: التنبيهات المرتبطة باستئناف (`appealId`)
 * تحصل على تسميات مرحلتها الخاصة بدل تسميات الإنابة/الرسائل العامة —
 * والبقية تبقى على التسميات الأصلية كما هي.
 */
export function appealAwareTypeLabel(alert: { targetType: string; appealId?: number | null }): string {
  if (alert.appealId) {
    switch (alert.targetType) {
      case 'head':
        return 'بانتظار اختيار محامٍ للاستئناف';
      case 'lawyer':
        return 'إسناد استئناف';
      case 'document':
        return 'حالة استئناف';
      default:
        break;
    }
  }
  const labels = TARGET_TYPE_LABELS as Record<string, string>;
  return labels[alert.targetType] ?? alert.targetType;
}

export const MONTHS = [
  'كانون الثاني', 'شباط', 'آذار', 'نيسان', 'أيار', 'حزيران',
  'تموز', 'آب', 'أيلول', 'تشرين الأول', 'تشرين الثاني', 'كانون الأول',
];

export const PERIODS: { key: StatsPeriod; label: string }[] = [
  { key: 'monthly', label: 'شهري' },
  { key: 'quarterly', label: 'ربعي' },
  { key: 'yearly', label: 'سنوي' },
];

export const QUARTERS = ['الأول', 'الثاني', 'الثالث', 'الرابع'];

/** خيارات قائمة «إحصائيات محامي الفرع» (خطة §2.5/§4.3). */
export const MANAGER_LAWYER_METRICS: { key: ManagerLawyerMetric; label: string }[] = [
  { key: 'all', label: 'كل الملفات' },
  { key: 'circulating', label: 'متداول' },
  { key: 'draft', label: 'تحت رفع' },
  { key: 'deferred', label: 'تريث' },
  { key: 'executed', label: 'منفذ' },
  { key: 'appeals', label: 'الاستئنافات' },
];

export function managerLawyerMetricLabel(metric: ManagerLawyerMetric): string {
  return MANAGER_LAWYER_METRICS.find((m) => m.key === metric)?.label ?? 'كل الملفات';
}

/** مقاييس الرسم الزمني (`GET /api/stats/trend`). */
export const STATS_TREND_METRICS: { key: StatsTrendMetric; label: string }[] = [
  { key: 'registered', label: 'مسجلة' },
  { key: 'executed', label: 'منفذة' },
  { key: 'circulating', label: 'متداولة' },
];

export function statsTrendMetricLabel(metric: StatsTrendMetric): string {
  return STATS_TREND_METRICS.find((m) => m.key === metric)?.label ?? 'مسجلة';
}

/** وقت التحديث المحلي بصيغة 24 ساعة ثابتة (عرض فقط). */
export function formatUpdatedTime(value: Date): string {
  return value.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
}

/** قائمة مبالغ مع بديل عددي قديم بعملة الليرة عند غياب القائمة التفصيلية. */
export function currencyAmountsOrFallback(
  amounts: { currency: string; amount: number | string }[] | null | undefined,
  fallback: number | string | null | undefined,
  fallbackCurrency = 'ليرة سورية',
): { currency: string; amount: number }[] {
  if (amounts && amounts.length > 0) {
    return amounts.map((a) => ({ currency: a.currency, amount: Number(a.amount) || 0 }));
  }
  const value = Number(fallback ?? 0);
  return value ? [{ currency: fallbackCurrency, amount: value }] : [];
}

/** تسمية قصيرة للعملة المعروفة في الإحصاءات (وإلا تبقى العملة كما هي). */
const CURRENCY_SHORT: Record<string, string> = {
  'ليرة سورية': 'ل.س',
  'دولار أمريكي': 'دولار',
  'يورو': 'يورو',
};

export function currencyLabel(currency: string): string {
  return CURRENCY_SHORT[currency] ?? currency;
}

/** الأصل الوحيد لعرض الأرقام في لوحة التحكم: فواصل الآلاف عبر Intl.NumberFormat (بدل toLocaleString المكرر). */
const numberFormatter = new Intl.NumberFormat('en-US');

export function formatNumber(value: number): string {
  return numberFormatter.format(value);
}

/** تسمية توضيحية للفترة المعروضة، محسوبة من حقول الفترة الصادرة من الخادم. */
export function periodLabel(stats: ManagerStatsDto): string {
  if (stats.periodMonth) {
    return `${MONTHS[stats.periodMonth - 1]} ${stats.periodYear}`;
  }
  if (stats.periodQuarter) {
    return `الربع ${QUARTERS[stats.periodQuarter - 1]} ${stats.periodYear}`;
  }
  return `السنة ${stats.periodYear}`;
}

/** خيارات الفترة المحددة من الأشهر المتاحة (تاريخ القيد): شهر/ربع/سنة، الأحدث أولًا. */
export function periodOptions(available: MonthlyStatDto[], period: StatsPeriod): PeriodOption[] {
  if (period === 'monthly') {
    return [...available]
      .sort((a, b) => b.year - a.year || b.month - a.month)
      .map((m) => ({
        value: `${m.year}-${m.month}`,
        label: `${MONTHS[m.month - 1]} ${m.year}`,
        year: m.year,
        month: m.month,
      }));
  }
  if (period === 'quarterly') {
    const map = new Map<string, { year: number; quarter: number }>();
    for (const m of available) {
      const quarter = Math.floor((m.month - 1) / 3) + 1;
      map.set(`${m.year}-${quarter}`, { year: m.year, quarter });
    }
    return [...map.values()]
      .sort((a, b) => b.year - a.year || b.quarter - a.quarter)
      .map((q) => ({
        value: `${q.year}-${q.quarter}`,
        label: `الربع ${QUARTERS[q.quarter - 1]} ${q.year}`,
        year: q.year,
        quarter: q.quarter,
      }));
  }
  const years = [...new Set(available.map((m) => m.year))].sort((a, b) => b - a);
  return years.map((y) => ({ value: String(y), label: String(y), year: y }));
}

/** أحدث فترة متاحة حسب النوع، أو null عند غياب أي بيانات مسجلة. */
export function mostRecentSelection(available: MonthlyStatDto[], period: StatsPeriod): PeriodSelection | null {
  const option = periodOptions(available, period)[0];
  return option ? { year: option.year, month: option.month, quarter: option.quarter } : null;
}

/** قيمة الفترة المحددة كمفتاح مقارنة مع خيارات periodOptions. */
export function selectionValue(selection: PeriodSelection | null): string {
  if (!selection) return '';
  if (selection.month != null) return `${selection.year}-${selection.month}`;
  if (selection.quarter != null) return `${selection.year}-${selection.quarter}`;
  return String(selection.year);
}

export function daysUntilDue(dueDate: string): number {
  const due = new Date(dueDate);
  if (Number.isNaN(due.getTime())) return 0;
  due.setHours(0, 0, 0, 0);
  const today = new Date();
  today.setHours(0, 0, 0, 0);
  return Math.round((due.getTime() - today.getTime()) / 86_400_000);
}

export function pluralDays(n: number): string {
  const abs = Math.abs(n);
  if (abs === 2) return 'يومين';
  if (abs >= 3 && abs <= 10) return `${abs} أيام`;
  return `${abs} يوم`;
}

export function dueLabel(dueDate: string): { text: string; tone: string } {
  const days = daysUntilDue(dueDate);
  // شارات الحالة خلفيتها محايدة ولونها في النص الدلالي فقط (الخطة §1).
  if (days < 0) return { text: `متأخر ${pluralDays(days)}`, tone: 'bg-gray-50 text-danger-700 border-danger-200' };
  if (days === 0) return { text: 'اليوم', tone: 'bg-gray-50 text-danger-700 border-danger-200' };
  if (days === 1) return { text: 'غدًا', tone: 'bg-gray-50 text-warning-800 border-warning-200' };
  return { text: `بعد ${pluralDays(days)}`, tone: 'bg-gray-50 text-gray-700 border-gray-200' };
}

export function borrowerFullName(r: ReminderDto): string {
  // اسم العرض الموحّد من الخادم يغطي عائلة «منفذ عليها/عرض وايداع» التي لا تحمل
  // اسم مقترض، فلا يسقط التذكير إلى نوع المستند (مثل «متداول»).
  return r.documentLabel?.trim()
    || tripleName(r.borrowerName, r.borrowerFather, r.borrowerFamily)
    || r.documentType
    || `مستند ${r.documentId}`;
}

/** عنوان تذكير الاستئناف: اسم الملف أولًا ثم نوع الاستئناف/اتجاهه. */
export function appealReminderTitle(
  r: Pick<AppealReminderDto, 'appealTitle' | 'documentLabel'>,
): string {
  const label = r.documentLabel?.trim();
  return label ? `${label} — ${r.appealTitle}` : r.appealTitle;
}

/** الاسم الأول من الاسم الكامل (أول كلمة بعد تطبيع الفراغات)، مع `fallback` للكامل عند غيابه. */
export function firstName(fullName: string | null | undefined): string {
  const normalized = (fullName ?? '').trim().replace(/\s+/g, ' ');
  if (!normalized) return '';
  return normalized.split(' ')[0];
}

/**
 * الفترة السابقة لنفس النطاق (للدلتا عن الفترة السابقة)، مع لفّ الحدود:
 * كانون الثاني → كانون الأول (سنة−1)، والربع الأول → الرابع (سنة−1)؛
 * `null` عند غياب التحديد أو تجاوز حد سنة الخلفية (1900).
 */
export function previousSelection(selection: PeriodSelection | null, period: StatsPeriod): PeriodSelection | null {
  if (!selection) return null;
  if (period === 'monthly' && selection.month != null) {
    if (selection.month > 1) return { year: selection.year, month: selection.month - 1 };
    if (selection.year - 1 < 1900) return null;
    return { year: selection.year - 1, month: 12 };
  }
  if (period === 'quarterly' && selection.quarter != null) {
    if (selection.quarter > 1) return { year: selection.year, quarter: selection.quarter - 1 };
    if (selection.year - 1 < 1900) return null;
    return { year: selection.year - 1, quarter: 4 };
  }
  if (period === 'yearly') {
    if (selection.year - 1 < 1900) return null;
    return { year: selection.year - 1 };
  }
  return null;
}

/**
 * نسبة التغيّر المئوية `(current − previous) / |previous| × 100` —
 * `null` عند غياب السابق أو صفره (الدلتا تُخفى حينها بدل عرض مضلِّل).
 */
export function deltaPercent(current: number, previous: number | null | undefined): number | null {
  if (previous == null || previous === 0) return null;
  return ((current - previous) / Math.abs(previous)) * 100;
}

/** تنسيق الدلتا للعرض: إشارة صريحة ومنزلة عشرية واحدة (`‎+12.5%`). */
export function formatDelta(value: number): string {
  const rounded = Number(value.toFixed(1));
  return `${rounded > 0 ? '+' : ''}${String(rounded)}%`;
}

/**
 * أشهر متصلة من أول شهر متاح لآخره مع صفر-fill للفجوات —
 * `GET /stats/periods` يُرجع الأشهر ذات البيانات فقط، والرسم يحتاج السلسلة كاملة.
 */
export function zeroFilledMonthlyCounts(
  available: MonthlyStatDto[],
): { year: number; month: number; count: number }[] {
  if (available.length === 0) return [];
  const byKey = new Map<string, number>();
  for (const m of available) byKey.set(`${m.year}-${m.month}`, m.count);
  const sorted = [...available].sort((a, b) => a.year - b.year || a.month - b.month);
  const first = sorted[0];
  const last = sorted[sorted.length - 1];
  const out: { year: number; month: number; count: number }[] = [];
  let y = first.year;
  let mo = first.month;
  while (y < last.year || (y === last.year && mo <= last.month)) {
    out.push({ year: y, month: mo, count: byKey.get(`${y}-${mo}`) ?? 0 });
    mo += 1;
    if (mo > 12) {
      mo = 1;
      y += 1;
    }
  }
  return out;
}

/**
 * تسمية عدّية عربية سليمة: مفرد تام عند 1 («مراسلة عاجلة واحدة»)،
 * والعدد مع الجمع فيما فوق («3 مراسلات عاجلة») — تُستخدم في شارات
 * `aria-label` لصفّي المحامي ورئيس القسم.
 */
export function arabicCount(n: number, one: string, many: string): string {
  return n === 1 ? one : `${n} ${many}`;
}

/**
 * اتجاه سلسلة العدّات الشهرية (آخر نقطة مقابل أولها) لوصف `sparkline` لقارئ الشاشة —
 * منطق مشترك بين قسمي المحامي والمدير.
 */
export function trendDirectionText(points: { count: number }[]): string {
  if (points.length <= 1) return 'نقطة واحدة';
  const last = points[points.length - 1].count;
  const first = points[0].count;
  if (last > first) return 'ارتفاع';
  if (last < first) return 'انخفاض';
  return 'ثبات';
}

/**
 * هل تاريخ الاستحقاق اليوم أو متأخر؟ — التواريخ الفاسدة تُستبعد (لا تُحسب «اليوم»)
 * خلاف `daysUntilDue` الذي يُرجع 0 للفاسد.
 */
export function isDueTodayOrOverdue(dueDate: string): boolean {
  const due = new Date(dueDate);
  if (Number.isNaN(due.getTime())) return false;
  due.setHours(0, 0, 0, 0);
  const today = new Date();
  today.setHours(0, 0, 0, 0);
  return due.getTime() <= today.getTime();
}
