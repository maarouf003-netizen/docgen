import { describe, it, expect } from 'vitest';
import { createTraceparent, TRACEPARENT_PATTERN } from './traceContext';

const zeros = (length: number) => new Uint8Array(length);

describe('traceContext (P5-01b)', () => {
  it('يبني traceparent بصيغة W3C صحيحة', () => {
    const value = createTraceparent();
    expect(value).toMatch(TRACEPARENT_PATTERN);
  });

  it('يولّد قيمًا مختلفة لكل طلب', () => {
    const values = new Set(Array.from({ length: 50 }, () => createTraceparent()));
    expect(values.size).toBe(50);
  });

  it('يستخدم البايتات المحقونة حرفيًا', () => {
    const bytes = new Uint8Array(24);
    for (let i = 0; i < bytes.length; i += 1) bytes[i] = i + 1;

    expect(createTraceparent(() => bytes)).toBe(
      '00-0102030405060708090a0b0c0d0e0f10-1112131415161718-01',
    );
  });

  it('يمنع trace/span صفريًا (مرفوض في المواصفة)', () => {
    const value = createTraceparent(() => zeros(24));
    expect(value).toBe('00-00000000000000000000000000000001-0000000000000001-01');
    expect(value).toMatch(TRACEPARENT_PATTERN);
  });

  it('يرفض مصدر عشوائي بطول خاطئ', () => {
    expect(() => createTraceparent(() => zeros(8))).toThrow(/wrong byte length/);
  });
});
