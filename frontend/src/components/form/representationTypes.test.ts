import { describe, expect, it } from 'vitest';
import {
  REPRESENTATION_TYPES,
  RepresentationType,
  isEstateRepresentation,
} from './representationTypes';

describe('representationTypes (W11-F4)', () => {
  it('يثبّت القيم العربية حرفيًا (كشف أي تغيير صامت)', () => {
    expect(RepresentationType).toEqual({
      Original: 'أصالة',
      EstateOnly: 'إضافة لتركة',
      OriginalAndEstate: 'أصالة وإضافة',
    });
    expect(REPRESENTATION_TYPES).toEqual(['أصالة', 'إضافة لتركة', 'أصالة وإضافة']);
  });

  it('isEstateRepresentation للصفتين فقط', () => {
    expect(isEstateRepresentation('إضافة لتركة')).toBe(true);
    expect(isEstateRepresentation('أصالة وإضافة')).toBe(true);
    expect(isEstateRepresentation('أصالة')).toBe(false);
    expect(isEstateRepresentation('')).toBe(false);
    expect(isEstateRepresentation(null)).toBe(false);
    expect(isEstateRepresentation('قيمة قديمة')).toBe(false);
  });
});
