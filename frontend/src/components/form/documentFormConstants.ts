import { RepresentationType, normalizeHeirCapacity } from './representationTypes';
import type {
  ApplicantPublicEntityDto,
  DocumentResponse,
  DocumentUpsertRequest,
  ExecutedNaturalPersonDto,
  ExecutedPublicEntityDto,
  ExecutionApplicantDto,
  GuarantorDto,
  HeirDto,
} from '../../types';
import { normalizeArabicDigits } from '../../utils/arabicDigits';
import { normalizeContractType, normalizePrecautionaryType } from '../../utils/contractType';
import { legacyToAnnexes } from './documentAnnexFields';
import type { LabelValueOption } from './formLabelTypes';

// إعادة تصدير الوحدات المفكّكة (`P6-02f`) للحفاظ على واجهة الاستيراد القائمة.
export type { LabelValueOption } from './formLabelTypes';
export * from './documentFormAssets';
export * from './documentAmountKeys';
export * from './documentAnnexFields';
export * from './interventionConstants';

/**
 * قاعدة عامة تسري على كل الكود: سنة الملف لا تكون سنة مستقبلية — الحد الأقصى
 * السنة الجارية (تتبدل تلقائيًا كل سنة)، والماضي مفتوح منذ هذا الحد الأدنى.
 * الخلفية (`DocumentValidator.ValidateFileYearNotFuture`) هي مصدر الحقيقة
 * (توقيت دمشق)؛ هذه القائمة للعرض فقط.
 */
export const FILE_YEAR_FLOOR = 2000;

/** سنوات الملف المتاحة حتى سنة معطاة (عادة الجارية خادميًا): من الحد الأدنى صعودًا — لا مستقبل أبدًا. */
export function fileYearsUpto(currentYear: number): string[] {
  const top = Number.isFinite(currentYear) ? Math.trunc(currentYear) : FILE_YEAR_FLOOR;
  const years: string[] = [];
  for (let y = FILE_YEAR_FLOOR; y <= Math.max(top, FILE_YEAR_FLOOR); y++) years.push(String(y));
  return years;
}

/** تحليل سنة حرة (عربية/لاتينية الأرقام) إلى رقم — null عند الفراغ أو غير الرقمي. */
export function parseFileYear(value: string | null | undefined): number | null {
  const digits = normalizeArabicDigits(value ?? '').trim();
  if (!digits) return null;
  return /^\d+$/.test(digits) ? Number(digits) : null;
}

/** هل السنة مستقبلية بالنسبة لسنة معطاة؟ غير الرقمي والفارغ ليسا مستقبليين (مسار تحقق آخر). */
export function isFutureFileYear(value: string | number | null | undefined, currentYear: number): boolean {
  const year = typeof value === 'number' ? value : parseFileYear(typeof value === 'string' ? value : null);
  return year != null && year > currentYear;
}

/** رسالة الرفض الأمامية الموحدة (الخلفية ترد بصياغتها الديناميكية عند التجاوز المباشر). */
export const FUTURE_FILE_YEAR_MESSAGE = 'سنة الملف لا يمكن أن تكون سنة مستقبلية';

/** طبيعة طرف الملف (مقترض/كفيل/طالب تنفيذ): شخص طبيعي أو شخص اعتباري. */
export const PARTY_NATURE_OPTIONS: LabelValueOption[] = [
  { value: 'natural', label: 'شخص طبيعي' },
  { value: 'legal', label: 'شخص اعتباري' },
];

/** طبيعة المنفذ عليه في وضع «منفذ عليه»: جهة عامة أو شخص اعتباري. */
export const ENTITY_NATURE_OPTIONS: LabelValueOption[] = [
  { value: 'public', label: 'جهة عامة' },
  { value: 'legal', label: 'شخص اعتباري' },
];

/** نوع عنوان الشخص (مقترض/كفيل): «يمثله» مخزَّنة وتُعرض «وكيله القانوني». */
export const ADDRESS_TYPE_OPTIONS: LabelValueOption[] = [
  { value: 'موطن مختار', label: 'موطن مختار' },
  { value: 'عنوان', label: 'عنوان' },
  { value: 'يمثله', label: 'وكيله القانوني' },
];

/** نوع عنوان وريث «طالبة التنفيذ»: يضاف له «موطن مختار» و«وكيل» مخزَّنة وتُعرض «وكيله القانوني». */
export const HEIR_ADDRESS_TYPE_OPTIONS: LabelValueOption[] = [
  { value: 'عنوان', label: 'عنوان' },
  { value: 'موطن مختار', label: 'موطن مختار' },
  { value: 'وكيل', label: 'وكيله القانوني' },
];

/** نوع عنوان ورثة وضع «منفذ عليه» والشخص الطبيعي: بلا «موطن مختار»، «وكيل» تُعرض «وكيله القانوني». */
export const EXECUTED_HEIR_ADDRESS_TYPE_OPTIONS: LabelValueOption[] = [
  { value: 'عنوان', label: 'عنوان' },
  { value: 'وكيل', label: 'وكيله القانوني' },
];

/** نوع عنوان الممثل الشرعي: موطن مختار / عنوان / وكيل قانوني. */
export const REPRESENTATIVE_ADDRESS_TYPE_OPTIONS: LabelValueOption[] = [
  { value: 'موطن مختار', label: 'موطن مختار' },
  { value: 'عنوان', label: 'عنوان' },
  { value: 'وكيل قانوني', label: 'وكيل قانوني' },
];

/** صفة الوريث حالتان فقط: الوريث دائمًا مضاف لتركة مورثه («أصالة» وحدها غير صالحة له). */
export const HEIR_CAPACITIES = [
  RepresentationType.EstateOnly,
  RepresentationType.OriginalAndEstate,
] as const;
export const REPRESENTATIVE_CAPACITIES = ['ولي', 'وصي', 'قيم'] as const;

/** سقف عدد الكفلاء/المنفذ عليهم الآخرين (قرار المالك: إجمالي 50 شاملًا المقترض).
 * يطابق `PartyLimitsCatalog.MaxGuarantors` في الخلفية — أي تغيير يستلزم تغييرًا
 * مقابلًا هناك (وقد يستلزم تحديث قالب `Seizure.docx` إن تجاوز 50). */
/** الحد الأقصى لملاحق السند التنفيذي (مطابق AnnexLimitsCatalog.MaxAnnexes خادميًا). */
export const MAX_ANNEXES = 5;

export const MAX_GUARANTORS = 49;

/** إجمالي المنفذ عليهم في الملف شاملًا المقترض (1 مقترض + حتى 49 كفيلًا). */
export const MAX_TOTAL_DEBTORS = MAX_GUARANTORS + 1;

/** الرقم التالي للكفيل (هوية مستقرة = max + 1، والحذف الأوسط يترك فجوة) —
 * مشترك بين حارس الإضافة وحالة الزر فلا يفترقان. */
export function nextGuarantorNumber(guarantors: { guarantorNumber?: number | null }[]): number {
  return guarantors.reduce((max, g) => Math.max(max, g.guarantorNumber ?? 1), 0) + 1;
}

/** حالة زر الإضافة: العدد والرقم معًا ضمن النطاق (العادي يُرقَّم موضعيًا عند
 * الحفظ فيُكتفى بالعدد، والمصرفي مستقر الأرقام فقد تُستنفَد الأرقام قبل الصفوف
 * بعد حذف أوسط — وإلا وُلد رقم بلا خانة في القالب فيرفضه الخلفي لاحقًا).
 * المتبقي الحقيقي = min(الصفوف، الأرقام) لأن كل إضافة تستهلك واحدًا من كلٍّ منهما. */
export function guarantorAddState(
  guarantors: { guarantorNumber?: number | null }[],
  isOrdinary: boolean,
): { canAdd: boolean; remaining: number } {
  const byCount = MAX_GUARANTORS - guarantors.length;
  if (isOrdinary) {
    return { canAdd: byCount > 0, remaining: Math.max(0, byCount) };
  }
  const byNumber = MAX_GUARANTORS - (nextGuarantorNumber(guarantors) - 1);
  const remaining = Math.min(byCount, byNumber);
  return { canAdd: remaining > 0, remaining: Math.max(0, remaining) };
}

export { REPRESENTATION_TYPES } from './representationTypes';
export const EXECUTED_STATUS_OPTIONS = [
  { value: '', label: 'متداول' },
  { value: 'منفذ', label: 'منفذ' },
  { value: 'مشطوب', label: 'مشطوب' },
] as const;

export function emptyGuarantor(): GuarantorDto {
  return { guarantorNumber: 1, name: '', father: '', family: '', mother: '', birth: '', register: '', nationalId: '', address: '', addressType: 'موطن مختار', heirs: [], nature: 'natural', registrationNumber: '', representedBy: '' };
}

export function emptyHeir(): HeirDto {
  return {
    name: '', father: '', family: '', capacity: 'إضافة لتركة', addressType: 'عنوان', address: '',
    representativeName: '', representativeFather: '', representativeFamily: '',
    representativeCapacity: '', representativeAddressType: '', representativeAddress: '',
  };
}

export function addressLabelOf(addressType: string | null | undefined): string {
  return addressType === 'يمثله' ? 'الوكيل القانوني' : 'العنوان';
}

/** تسمية حقل عنوان الوريث: «الوكيل القانوني»/«الموطن المختار»/«العنوان» حسب النوع المخزن. */
export function heirAddressLabelOf(addressType: string | null | undefined): string {
  if (addressType === 'وكيل') return 'الوكيل القانوني';
  if (addressType === 'موطن مختار') return 'الموطن المختار';
  return 'العنوان';
}

/** تسمية حقل عنوان الممثل الشرعي: «الوكيل القانوني»/«الموطن المختار»/«العنوان». */
export function representativeAddressLabelOf(addressType: string | null | undefined): string {
  if (addressType === 'وكيل قانوني') return 'الوكيل القانوني';
  if (addressType === 'موطن مختار') return 'الموطن المختار';
  return 'العنوان';
}

/** هل الممثل الشرعي حاضر واجهةً (أي حقل من اسمه الثلاثي أو صفته غير فارغ)؟
 * للعرض فقط (إظهار المحرر/إخفاء العنوان) — لا يُستخدم لقرارات الحمولة. */
export function hasRepresentative(rep: {
  representativeName?: string | null;
  representativeFather?: string | null;
  representativeFamily?: string | null;
  representativeCapacity?: string | null;
}): boolean {
  return Boolean(
    (rep.representativeName ?? '').trim()
    || (rep.representativeFather ?? '').trim()
    || (rep.representativeFamily ?? '').trim()
    || (rep.representativeCapacity ?? '').trim(),
  );
}

/** هل الممثل الشرعي مخزَّن فعليًا في القاعدة (يتوافق مع IsEmptyRepresentative الخلفي:
 * الاسم الثلاثي فقط — الصفة وحدها (زر «إضافة ممثل شرعي» يضبط «ولي» بلا اسم) لا تُخزَّن.
 * يُستخدم حصرًا عند بناء الحمولة: تصفير العناوين لممثل لن يُحفظ يُفقد بيانات،
 * بينما إبقاؤها يحفظها والخلفية تُصفّر الشبح تلقائيًا فيعيد التحميل نظيفًا. */
export function hasStoredRepresentative(rep: {
  representativeName?: string | null;
  representativeFather?: string | null;
  representativeFamily?: string | null;
}): boolean {
  return Boolean(
    (rep.representativeName ?? '').trim()
    || (rep.representativeFather ?? '').trim()
    || (rep.representativeFamily ?? '').trim(),
  );
}

/** هل الوريث حاضر (اسمه أو أبيه أو نسبته غير فارغ)؟ */
export function hasHeirName(h: { name?: string | null; father?: string | null; family?: string | null }): boolean {
  return Boolean((h.name ?? '').trim() || (h.father ?? '').trim() || (h.family ?? '').trim());
}

/**
 * رسالة تعارض «الممثل الشرعي + الورثة» في الواجهة لطرفي «طالبة تنفيذ»
 * (المقترض/الكفيل). أطراف «منفذ عليها/عرض وايداع» مستثناة: الممثل للحي لا للمتوفى.
 * الحارس الخلفي (`DocumentValidator.ValidateRepresentativeHeirExclusivity`) يطبّق التفصيل نفسه.
 */
export function representativeHeirConflictMessage(input: {
  borrowerNature?: string;
  borrowerHasHeirs: boolean;
  borrowerHasRep: boolean;
  guarantors: GuarantorDto[];
}): string | null {
  if ((input.borrowerNature ?? 'natural') !== 'legal' && input.borrowerHasHeirs && input.borrowerHasRep)
    return 'لا يجتمع الممثل الشرعي مع الورثة — المقترض: احذف الممثل الشرعي أو الورثة أولًا';

  for (const g of input.guarantors) {
    if ((g.nature ?? 'natural') === 'legal') continue;
    const hasHeirs = (g.heirs ?? []).some(hasHeirName);
    if (hasHeirs && hasStoredRepresentative(g))
      return `لا يجتمع الممثل الشرعي مع الورثة — الكفيل ${g.guarantorNumber}: احذف الممثل الشرعي أو الورثة أولًا`;
  }

  // أطراف «منفذ عليها/عرض وايداع» خارج هذا الفحص: الممثل الشرعي هناك للحي لا للمتوفى،
  // فيجتمع مع ورثة المورث (الحارس الخلفي يطبّق القاعدة نفسها).
  return null;
}

/**
 * حمولة ورثة السند: تُرسل حقول الممثل فقط عند وجوده مخزَّنًا (اسم ثلاثي غير فارغ)،
 * ويُصفَّر عنوان الوريث حينها لأن عنوان الممثل هو المعتبر. غياب الممثل يعني غياب
 * مفاتيحه من الحمولة (لا ضجيج حقول فارغة).
 */
export function toHeirPayload(h: HeirDto): HeirDto {
  const {
    representativeName,
    representativeFather,
    representativeFamily,
    representativeCapacity,
    representativeAddressType,
    representativeAddress,
    ...core
  } = h;
  // الصفة المخزَّنة قد تكون قديمة («أصالة») فتُطبَّع إلى الحالتين المعتمدتين للوريث.
  const normalizedCore =
    core.capacity === undefined
      ? core
      : { ...core, capacity: normalizeHeirCapacity(core.capacity) };
  if (!hasStoredRepresentative(h)) return normalizedCore;

  return {
    ...normalizedCore,
    addressType: '',
    address: '',
    representativeName,
    representativeFather,
    representativeFamily,
    representativeCapacity,
    representativeAddressType,
    representativeAddress,
  };
}

// حمولة ورثة وضع «منفذ عليه» أُزيلت مع نموذج «الوارث أولًا»؛ كل وريث صفّ طرف مستقل.

export function emptyExecutionApplicant(): ExecutionApplicantDto {
  return {
    name: '',
    father: '',
    family: '',
    legalRepresentative: '',
    representationType: 'أصالة',
    deceasedName: '',
    deceasedFather: '',
    deceasedFamily: '',
    nature: 'natural',
    registrationNumber: '',
    representedBy: '',
    addressType: '',
    address: '',
  };
}

export function emptyExecutedPublicEntity(): ExecutedPublicEntityDto {
  return { entityName: '', entityBranch: '', nature: 'public', registrationNumber: '', representedBy: '', addressType: '', address: '', registryId: null };
}

export function emptyApplicantPublicEntity(): ApplicantPublicEntityDto {
  return { name: '', branch: '', registryId: null };
}

export function emptyExecutedNaturalPerson(): ExecutedNaturalPersonDto {
  return {
    name: '',
    father: '',
    family: '',
    addressType: 'عنوان',
    addressOrRepresentative: '',
    representationType: 'أصالة',
    deceasedName: '',
    deceasedFather: '',
    deceasedFamily: '',
  };
}

/** تحويل مستند مُحمَّل إلى طلب تحديث يملأ النموذج، مع ترك القوائم المركّبة فارغة تنتظر تفصيلها. */
export function toUpsert(d: DocumentResponse): DocumentUpsertRequest {
  return {
    documentType: d.documentType ?? '',
    borrowerName: d.borrowerName ?? '',
    borrowerFather: d.borrowerFather ?? '',
    borrowerFamily: d.borrowerFamily ?? '',
    borrowerMother: d.borrowerMother ?? '',
    borrowerBirth: d.borrowerBirth ?? '',
    borrowerRegister: d.borrowerRegister ?? '',
    borrowerNationalId: d.borrowerNationalId ?? '',
    borrowerAddress: d.borrowerAddress ?? '',
    borrowerAddressType: d.borrowerAddressType ?? 'موطن مختار',
    borrowerRepresentativeName: d.borrowerRepresentativeName ?? '',
    borrowerRepresentativeFather: d.borrowerRepresentativeFather ?? '',
    borrowerRepresentativeFamily: d.borrowerRepresentativeFamily ?? '',
    borrowerRepresentativeCapacity: d.borrowerRepresentativeCapacity ?? '',
    borrowerRepresentativeAddressType: d.borrowerRepresentativeAddressType ?? '',
    borrowerRepresentativeAddress: d.borrowerRepresentativeAddress ?? '',
    borrowerNature: d.borrowerNature ?? 'natural',
    borrowerRegistrationNumber: d.borrowerRegistrationNumber ?? '',
    borrowerRepresentedBy: d.borrowerRepresentedBy ?? '',
    contractType: d.contractType ?? '',
    contractTypeSelector: normalizeContractType(d.contractTypeSelector),
    precautionaryType: normalizePrecautionaryType(d.precautionaryType),
    contractNumber: d.contractNumber ?? '',
    contractDate: d.contractDate ?? '',
    lawsuitBaseNumber: d.lawsuitBaseNumber ?? '',
    annexType: d.annexType ?? '',
    annexNumber: d.annexNumber ?? '',
    annexDate: d.annexDate ?? '',
    annexes: d.annexes?.length ? d.annexes : legacyToAnnexes(d),
    inclusionText: d.inclusionText ?? '',
    inclusionNotes: d.inclusionNotes ?? '',
    amountNumeric: d.amountNumeric,
    currency: d.currency ?? 'ليرة سورية',
    amount2Numeric: d.amount2Numeric,
    currency2: d.currency2 ?? 'دولار أمريكي',
    amount3Numeric: d.amount3Numeric,
    currency3: d.currency3 ?? 'ليرة سورية',
    inclusionAmountNumeric: d.inclusionAmountNumeric,
    inclusionCurrency: d.inclusionCurrency ?? 'ليرة سورية',
    inclusionAmount2Numeric: d.inclusionAmount2Numeric,
    inclusionCurrency2: d.inclusionCurrency2 ?? 'ليرة سورية',
    inclusionAmount3Numeric: d.inclusionAmount3Numeric,
    inclusionCurrency3: d.inclusionCurrency3 ?? 'ليرة سورية',
    court: d.court ?? '',
    executionCircuitId: d.executionCircuitId ?? null,
    applicant: d.applicant ?? '',
    fileNumber: d.fileNumber ?? '',
    fileType: d.fileType ?? '',
    fileYear: d.fileYear ?? '',
    // حقول «الملف المرمم» تُملأ عند تحرير ملف ترميم قائم (تُرسل كما هي، والإلزام في التحقق).
    restoredFileNumber: d.restoredFileNumber ?? '',
    restoredFileType: d.restoredFileType ?? '',
    restoredFileYear: d.restoredFileYear ?? '',
    fileIncoming: d.fileIncoming ?? '',
    fileIncomingDate: d.fileIncomingDate ?? '',
    underFilingNumber: d.underFilingNumber ?? '',
    fileRegistrationDate: d.fileRegistrationDate ?? '',
    branchName: d.branchName ?? '',
    seizureDate: d.seizureDate ?? '',
    immediateActions: d.immediateActions ?? '',
    notes: d.notes ?? '',
    guarantors: [],
    assets: [],
    generalEntitySide: d.generalEntitySide ?? 'applicant',
    executedStatus: d.executedStatus ?? '',
    struckOffDate: d.struckOffDate?.slice(0, 10) ?? '',
    renewalFileReceiptNumber: d.renewalFileReceiptNumber ?? '',
    renewalFileReceiptDate: d.renewalFileReceiptDate?.slice(0, 10) ?? '',
    renewalFileNumber: d.renewalFileNumber ?? '',
    renewalFileType: d.renewalFileType ?? '',
    renewalDate: d.renewalDate?.slice(0, 10) ?? '',
    executedDescription: d.executedDescription ?? '',
    fileReceiptDate: d.fileReceiptDate?.slice(0, 10) ?? '',
    fileReceiptNumber: d.fileReceiptNumber ?? '',
    executedRequiredAmount: d.executedRequiredAmount,
    executedRequiredCurrency: d.executedRequiredCurrency ?? 'ليرة سورية',
    executedRequiredAmount2: d.executedRequiredAmount2,
    executedRequiredCurrency2: d.executedRequiredCurrency2 ?? 'ليرة سورية',
    executedRequiredAmount3: d.executedRequiredAmount3,
    executedRequiredCurrency3: d.executedRequiredCurrency3 ?? 'ليرة سورية',
    executedPaidAmount: d.executedPaidAmount,
    executedPaidCurrency: d.executedPaidCurrency ?? 'ليرة سورية',
    executedPaidAmount2: d.executedPaidAmount2,
    executedPaidCurrency2: d.executedPaidCurrency2 ?? 'ليرة سورية',
    executedPaidAmount3: d.executedPaidAmount3,
    executedPaidCurrency3: d.executedPaidCurrency3 ?? 'ليرة سورية',
    executedDepositDate: d.executedDepositDate?.slice(0, 10) ?? '',
    executionApplicants: [],
    executedPublicEntities: [],
    executedNaturalPersons: [],
    applicantPublicEntities: [],
    intervenerPublicEntities: d.intervenerPublicEntities?.length
      ? d.intervenerPublicEntities.map((e) => ({ ...e }))
      : [],
    intervenerParties: d.intervenerParties?.length
      ? d.intervenerParties.map((p) => ({ ...p }))
      : [],
    // التواريخ نص حر: تُعرض وتُحرَّر كما هي (yyyy-MM-dd من الخادم عند التحميل).
    interventionDate: d.interventionDate?.slice(0, 10) ?? '',
    publicEntityLetterNumber: d.publicEntityLetterNumber ?? '',
    publicEntityLetterDate: d.publicEntityLetterDate?.slice(0, 10) ?? '',
    interventionSubject: d.interventionSubject ?? '',
    borrowerHeirs: [],
    fileArrivalNumber: d.fileArrivalNumber ?? '',
    fileArrivalDate: d.fileArrivalDate ?? '',
    // عدّاد التزامن المتفائل (RF-010): يُحفَظ من الجلب ويُرسَل في `PUT` — غيابه توافق (بلا فحص).
    version: d.version ?? null,
  };
}
