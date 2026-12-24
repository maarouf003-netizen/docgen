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

/**
 * صفة الوريث حالتان فقط: «إضافة لتركة» أو «أصالة وإضافة»؛ «أصالة» وحدها غير صالحة
 * للوريث، وأي قيمة أخرى/فارغة/قديمة تُطبَّع إلى «إضافة لتركة» (مطابق
 * `RepresentationTypeCatalog.NormalizeHeirCapacity` في الخلفية).
 */
export function normalizeHeirCapacity(value: string | null | undefined): string {
  return (value ?? '').trim() === RepresentationType.OriginalAndEstate
    ? RepresentationType.OriginalAndEstate
    : RepresentationType.EstateOnly;
}
