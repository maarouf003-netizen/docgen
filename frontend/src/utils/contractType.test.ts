import { describe, expect, it } from 'vitest';
import {
  CONTRACT_TYPE_BANKING,
  CONTRACT_TYPE_ORDINARY,
  CONTRACT_TYPE_PRECAUTIONARY,
  PRECAUTIONARY_TYPE_BANKING,
  PRECAUTIONARY_TYPE_ORDINARY,
  contractTypeDisplayLabel,
  isBankingContract,
  isOrdinaryContract,
  isOrdinaryLikeContract,
  isPrecautionaryContract,
  normalizeContractType,
  normalizePrecautionaryType,
} from './contractType';

describe('contractType', () => {
  it('يعرّف القيم القياسية كما في الخلفية', () => {
    expect(CONTRACT_TYPE_BANKING).toBe('مصرفي');
    expect(CONTRACT_TYPE_ORDINARY).toBe('عادي');
  });

  it.each([
    ['عادي', true],
    [' عادي ', true],
    ['عادي\u00A0', true], // NBSP
    ['عادي\t', true],
    ['\u2000عادي', true], // EN QUAD
    ['عادي\u2028', true], // LINE SEPARATOR
    ['\u0085عادي', true], // NEL: لا يشمله \s في JS فنُضيفه صراحةً (يشذّبه Trim() في .NET)
    ['\uFEFFعادي', true], // BOM: يشذّبه trim() في JS وصار التشذيب موحّدًا في الخلفية
    ['عادي\uFEFF', true],
    ['مصرفي', false],
    ['مصرفي\u00A0', false],
    ['', false],
    ['   ', false],
    ['تسليف', false],
    [null, false],
    [undefined, false],
  ])('isOrdinaryContract(%p) = %p', (selector, expected) => {
    expect(isOrdinaryContract(selector)).toBe(expected);
  });

  it.each([
    ['عادي', false],
    [' عادي ', false],
    ['\u0085عادي', false],
    ['\uFEFFعادي', false],
    ['مصرفي', true],
    ['', true],
    ['تسليف', true],
    [null, true],
    [undefined, true],
  ])('isBankingContract(%p) = %p', (selector, expected) => {
    expect(isBankingContract(selector)).toBe(expected);
  });

  it.each([
    ['عادي', 'عادي'],
    [' عادي ', 'عادي'],
    ['عادي\u00A0', 'عادي'],
    ['\u0085عادي', 'عادي'],
    ['\uFEFFعادي', 'عادي'],
    ['مصرفي', 'مصرفي'],
    ['\u0085', CONTRACT_TYPE_BANKING],
    ['\uFEFF', CONTRACT_TYPE_BANKING],
    ['', CONTRACT_TYPE_BANKING],
    ['   ', CONTRACT_TYPE_BANKING],
    [null, CONTRACT_TYPE_BANKING],
    [undefined, CONTRACT_TYPE_BANKING],
  ])('normalizeContractType(%p) = %p', (selector, expected) => {
    expect(normalizeContractType(selector)).toBe(expected);
  });

  it('يعرّف القيمة الجديدة «احتياطي» وقيمتي نوع الحجز', () => {
    expect(CONTRACT_TYPE_PRECAUTIONARY).toBe('احتياطي');
    expect(PRECAUTIONARY_TYPE_ORDINARY).toBe('عادي');
    expect(PRECAUTIONARY_TYPE_BANKING).toBe('مصرفي');
  });

  it.each([
    ['احتياطي', true],
    [' احتياطي ', true],
    ['احتياطي\u00A0', true],
    ['\uFEFFاحتياطي', true],
    ['احتياطي\u0085', true],
    ['عادي', false],
    ['مصرفي', false],
    ['', false],
    [null, false],
    [undefined, false],
  ])('isPrecautionaryContract(%p) = %p', (selector, expected) => {
    expect(isPrecautionaryContract(selector)).toBe(expected);
  });

  it.each([
    ['احتياطي', true],
    ['عادي', true],
    ['مصرفي', false],
    ['', false],
    [null, false],
  ])('isOrdinaryLikeContract(%p) = %p', (selector, expected) => {
    expect(isOrdinaryLikeContract(selector)).toBe(expected);
  });

  it.each([
    ['احتياطي', false],
    [' احتياطي ', false],
    ['مصرفي', true],
    ['', true],
    [null, true],
  ])('isBankingContract يعامل الاحتياطي غير مصرفي (%p) = %p', (selector, expected) => {
    expect(isBankingContract(selector)).toBe(expected);
  });

  it.each([
    ['احتياطي', 'قرار حجز احتياطي'],
    [' احتياطي ', 'قرار حجز احتياطي'],
    ['عادي', 'عادي'],
    ['مصرفي', 'مصرفي'],
    ['مجهول', 'مصرفي'],
    ['', 'مصرفي'],
    [null, 'مصرفي'],
  ])('contractTypeDisplayLabel(%p) = %p', (selector, expected) => {
    expect(contractTypeDisplayLabel(selector)).toBe(expected);
  });

  it.each([
    ['عادي', 'عادي'],
    [' مصرفي ', 'مصرفي'],
    ['\uFEFFعادي', 'عادي'],
    ['\u0085', ''],
    ['', ''],
    [null, ''],
    [undefined, ''],
  ])('normalizePrecautionaryType(%p) = %p', (value, expected) => {
    expect(normalizePrecautionaryType(value)).toBe(expected);
  });
});
