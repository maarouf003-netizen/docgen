/**
 * خريطة الصفات في الواجهة — مصدر واحد لتسمية الصفة والقدرات الظاهرة التي تحتاجها الواجهة
 * (لا استعلامات ولا قرارات خادمية). تعكس خريطة الخلفية `GeneralEntitySideProfiles` في الجزء
 * المرئي فقط. تُترك مُساعدات `documentDisplay.ts` (isExecutedLike/isIntervener/isRestoration)
 * مصدرًا للتمييز بين الصفات، وهذه الخريطة مصدرًا للعرض والقدرات المرئية.
 */
export type GeneralEntitySide = 'applicant' | 'executed' | 'deposit' | 'intervener' | 'restoration';

export interface SideConfig {
  /** تسمية الصفة المعروضة للمستخدم. */
  label: string;
  /** حقول «الملف المرمم» (رقم/نوع/سنة) — صفة الترميم فقط. */
  hasRestoredFile: boolean;
  /** إدارة المتدخلين متاحة — كل الصفات ما عدا «عرض وايداع». */
  allowsInterventions: boolean;
  /** بانر «حجز المنظومة» — صفتا «طالبة تنفيذ» و«طالبة ترميم» فقط. */
  hasSeizureBanner: boolean;
  /** إتاحة زر «توليد المستندات» — صفة «طالبة تنفيذ» فقط (مرآة `GenerationAllowed` الخلفية). */
  canGenerate: boolean;
}

export const SIDE_CONFIGS: Record<GeneralEntitySide, SideConfig> = {
  applicant: {
    label: 'الجهة العامة طالبة التنفيذ',
    hasRestoredFile: false,
    allowsInterventions: true,
    hasSeizureBanner: true,
    canGenerate: true,
  },
  executed: {
    label: 'الجهة العامة منفذ عليها',
    hasRestoredFile: false,
    allowsInterventions: true,
    hasSeizureBanner: false,
    canGenerate: false,
  },
  deposit: {
    label: 'عرض وايداع',
    hasRestoredFile: false,
    allowsInterventions: false,
    hasSeizureBanner: false,
    canGenerate: false,
  },
  intervener: {
    label: 'الجهة العامة متدخلة',
    hasRestoredFile: false,
    allowsInterventions: true,
    hasSeizureBanner: false,
    canGenerate: false,
  },
  restoration: {
    label: 'الجهة العامة طالبة ترميم',
    hasRestoredFile: true,
    allowsInterventions: true,
    hasSeizureBanner: true,
    canGenerate: false,
  },
};

/** خريطة الصفة، أو `undefined` لصفة غير معروفة. الفارغ/الأبيض يُفسَّر «طالبة تنفيذ» (توافق
 * الخادم الذي يطبّع الصفة الفارغة إلى `applicant`) فلا تفترق الواجهة عن الخلفية في ملف بلا صفة صريحة. */
export function sideConfig(side?: string | null): SideConfig | undefined {
  if (!side) return SIDE_CONFIGS.applicant;
  return SIDE_CONFIGS[side as GeneralEntitySide];
}
