/**
 * صفات تمثيل الطرف/الوريث — مصدر واحد في الواجهة (W11-F4)، مطابق لـ
 * `RepresentationTypeCatalog` في الخلفية. أي قيمة غير معروفة/فارغة تُعامل «أصالة»
 * في التحقق، بينما العرض يتركها كما هي.
 */
export const RepresentationType = {
  Original: 'أصالة',
  EstateOnly: 'إضافة لتركة',
  OriginalAndEstate: 'أصالة وإضافة',
} as const;

export const REPRESENTATION_TYPES = [
  RepresentationType.Original,
  RepresentationType.EstateOnly,
  RepresentationType.OriginalAndEstate,
] as const;

/** هل الصفة تمثّل تركة (متوفى أو حيّ مضاف)؟ */
export function isEstateRepresentation(value: string | null | undefined): boolean {
  return value === RepresentationType.EstateOnly || value === RepresentationType.OriginalAndEstate;
}

/** صفة «أصالة» بعد التطبيع: أي قيمة غير معروفة/فارغة تُعامل «أصالة» (مطابق للخلفية). */
export function isOriginalRepresentation(value: string | null | undefined): boolean {
  const type = (value ?? '').trim();
  return !isEstateRepresentation(type);
}
