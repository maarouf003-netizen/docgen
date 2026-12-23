/**
 * المصدر الوحيد لقيم «نوع السند» (`contractTypeSelector`) في الواجهة — مطابق حرفيًا لـ
 * `ContractTypeCatalog` في الخلفية: «عادي» و«احتياطي» (بعد التشذيب) لهما قواعدهما،
 * وما عداهما مصرفي (بما فيها الفارغ/`null`).
 *
 * التشذيب يطابق مجموعة الخلفية بالضبط: كل فراغ Unicode الذي يشمله `trim()` في JS
 * (`\s` ويضم `U+FEFF`) **زائد** `U+0085` (NEL) الذي يعتبره `char.IsWhiteSpace` في .NET
 * ولا يشمله `\s`. لذلك لا يُستخدم `trim()` الخام (ينحرف في `U+0085`) ولا `Trim()` وحده
 * (ينحرف في `U+FEFF`).
 */
export const CONTRACT_TYPE_BANKING = 'مصرفي';
export const CONTRACT_TYPE_ORDINARY = 'عادي';
export const CONTRACT_TYPE_PRECAUTIONARY = 'احتياطي';

/** نوعا الحجز الاحتياطي (`PrecautionaryTypeCatalog` في الخلفية). */
export const PRECAUTIONARY_TYPE_ORDINARY = 'عادي';
export const PRECAUTIONARY_TYPE_BANKING = 'مصرفي';

const CONTRACT_TYPE_TRIM = /^[\s\u0085]+|[\s\u0085]+$/g;

/** يشذّب أطراف القيمة بمجموعة فراغ الخلفية (C# + `trim()` في JS بلا انحراف). */
function trimContractType(selector: string): string {
  return selector.replace(CONTRACT_TYPE_TRIM, '');
}

/**
 * تطبيع القيمة عند القراءة: تشذيب الفراغ، مع الرجوع إلى «مصرفي» للفارغ/`null`
 * (دلالة الخلفية عند غياب القيمة).
 */
export function normalizeContractType(selector: string | null | undefined): string {
  const trimmed = selector == null ? '' : trimContractType(selector);
  return trimmed || CONTRACT_TYPE_BANKING;
}

/** هل السند عادي؟ — مطابق لـ`ContractTypeCatalog.IsOrdinary`. */
export function isOrdinaryContract(selector: string | null | undefined): boolean {
  return selector != null && trimContractType(selector) === CONTRACT_TYPE_ORDINARY;
}

/** هل السند «احتياطي» (قرار حجز احتياطي)؟ — مطابق لـ`ContractTypeCatalog.IsPrecautionary`. */
export function isPrecautionaryContract(selector: string | null | undefined): boolean {
  return selector != null && trimContractType(selector) === CONTRACT_TYPE_PRECAUTIONARY;
}

/**
 * هل يتبع السند قواعد وحقول «العادي» (العادي أو الاحتياطي)؟ — مطابق لـ`IsOrdinaryLike`:
 * المبالغ في `Inclusion*`، المحكمة/رقم/تاريخ القرار، المتضمن/الملاحظات، بلا ملاحق عقد.
 */
export function isOrdinaryLikeContract(selector: string | null | undefined): boolean {
  return isOrdinaryContract(selector) || isPrecautionaryContract(selector);
}

/**
 * هل السند مصرفي؟ كل ما ليس «عادي» ولا «احتياطي» (بعد التشذيب) مصرفي — مطابق لـ`IsBanking`.
 */
export function isBankingContract(selector: string | null | undefined): boolean {
  return !isOrdinaryContract(selector) && !isPrecautionaryContract(selector);
}

/** تسمية عرض نوع السند: «احتياطي» → «قرار حجز احتياطي» (والعرض في Excel يبقى القيمة الخام). */
export function contractTypeDisplayLabel(selector: string | null | undefined): string {
  const trimmed = selector == null ? '' : trimContractType(selector);
  if (trimmed === CONTRACT_TYPE_PRECAUTIONARY) return 'قرار حجز احتياطي';
  if (trimmed === CONTRACT_TYPE_ORDINARY) return CONTRACT_TYPE_ORDINARY;
  return CONTRACT_TYPE_BANKING;
}

/** تطبيع نوع الحجز الاحتياطي: تشذيب، والفارغ/`null` → `''`. */
export function normalizePrecautionaryType(value: string | null | undefined): string {
  return value == null ? '' : trimContractType(value);
}
