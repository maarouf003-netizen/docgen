import { describe, expectTypeOf, it } from 'vitest';
import type { CurrencyAmountDto, ManagerStatsDto } from './index';

/**
 * `P6-06e` — حارس عقد: حقلا مبالغ التنفيذ في `ManagerStatsDto` **مطلوبان** لأن
 * `List<CurrencyAmountDto>` في `ManagerStatsDto` الخلفي غير قابل للفراغ. أي رجوع
 * إلى `?` في النوع يُفشل تحقق `tsc -b` (وهذا الملف جزء منه) قبل الاختبارات.
 */
describe('ManagerStatsDto contract', () => {
  it('يحافظ على إلزامية مبالغي «منفذ للضد» و«عرض وايداع»', () => {
    expectTypeOf<ManagerStatsDto['executedAgainstAmounts']>().toEqualTypeOf<CurrencyAmountDto[]>();
    expectTypeOf<ManagerStatsDto['depositExecutedAmounts']>().toEqualTypeOf<CurrencyAmountDto[]>();
    expectTypeOf<ManagerStatsDto['executedAgainstAmounts']>().not.toBeUndefined();
    expectTypeOf<ManagerStatsDto['depositExecutedAmounts']>().not.toBeUndefined();
  });
});
