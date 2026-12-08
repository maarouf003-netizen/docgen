/**
 * المصدر الوحيد لقيم «نوع السند» (`contractTypeSelector`) في الواجهة — مطابق لـ
 * `ContractTypeCatalog` في الخلفية: «عادي» (بعد التشذيب) عادي، وما عداها مصرفي
 * (بما فيها الفارغ/`null`). التشذيب يزيل كل فراغ Unicode (بما فيه `NBSP` و`EN QUAD`)
 * فلا تتباعد دلالة العرض عن مسار الكتابة في الخلفية.
 */
export const CONTRACT_TYPE_BANKING = 'مصرفي';
export const CONTRACT_TYPE_ORDINARY = 'عادي';

/**
 * تطبيع القيمة عند القراءة: تشذيب الفراغ، مع الرجوع إلى «مصرفي» للفارغ/`null`
 * (دلالة الخلفية عند غياب القيمة).
 */
export function normalizeContractType(selector: string | null | undefined): string {
  const trimmed = selector?.trim() ?? '';
  return trimmed || CONTRACT_TYPE_BANKING;
}

/** هل السند عادي؟ — مطابق لـ`ContractTypeCatalog.IsOrdinary`. */
export function isOrdinaryContract(selector: string | null | undefined): boolean {
  return selector?.trim() === CONTRACT_TYPE_ORDINARY;
}

/** هل السند مصرفي؟ كل ما ليس «عادي» (بعد التشذيب) مصرفي — مطابق لـ`IsBanking`. */
export function isBankingContract(selector: string | null | undefined): boolean {
  return !isOrdinaryContract(selector);
}
