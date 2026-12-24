import { describe, expect, it } from 'vitest';
import {
  REPRESENTATION_TYPES,
  RepresentationType,
  isEstateRepresentation,
  normalizeHeirCapacity,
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

  it('normalizeHeirCapacity: حالتان فقط للوريث وأي قيمة أخرى/قديمة تُطبَّع إلى «إضافة لتركة»', () => {
    expect(normalizeHeirCapacity('إضافة لتركة')).toBe('إضافة لتركة');
    expect(normalizeHeirCapacity('أصالة وإضافة')).toBe('أصالة وإضافة');
    expect(normalizeHeirCapacity(' أصالة وإضافة ')).toBe('أصالة وإضافة');
    expect(normalizeHeirCapacity('أصالة')).toBe('إضافة لتركة');
    expect(normalizeHeirCapacity('')).toBe('إضافة لتركة');
    expect(normalizeHeirCapacity(null)).toBe('إضافة لتركة');
    expect(normalizeHeirCapacity(undefined)).toBe('إضافة لتركة');
    expect(normalizeHeirCapacity('قيمة قديمة')).toBe('إضافة لتركة');
  });
});
