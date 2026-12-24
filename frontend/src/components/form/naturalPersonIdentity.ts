/** حقول تفاصيل الهوية الإضافية للشخص الطبيعي (تُخفى افتراضيًا خلف زر). */
export interface NaturalPersonIdentityValues {
  mother?: string | null;
  birth?: string | null;
  register?: string | null;
  nationalId?: string | null;
}

/** هل يحمل الشخص أي قيمة محفوظة في تفاصيل هويته الإضافية؟ */
export function hasNaturalPersonIdentityDetails(values: NaturalPersonIdentityValues): boolean {
  return [values.mother, values.birth, values.register, values.nationalId].some(
    (value) => (value ?? '').trim().length > 0,
  );
}
