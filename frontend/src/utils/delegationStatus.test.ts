import { describe, it, expect } from 'vitest';
import { delegationStatusBadge, isDelegationPending, withCourtPrefix } from './delegationStatus';

describe('delegationStatusBadge', () => {
  it('يعطي شارة الحالة العربية المعتمدة لكل حالة', () => {
    expect(delegationStatusBadge('بانتظار رئيس القسم')).toEqual({
      text: 'بانتظار رئيس القسم',
      cls: 'bg-warning-100 text-warning-700',
    });
    expect(delegationStatusBadge('محالة')).toEqual({
      text: 'محالة',
      cls: 'bg-gray-100 text-gray-700',
    });
    expect(delegationStatusBadge('مسجلة أصولًا')).toEqual({
      text: 'مسجلة أصولًا',
      cls: 'bg-gray-100 text-gray-700',
    });
    expect(delegationStatusBadge('منفذ إنابة')).toEqual({
      text: 'منفذ إنابة',
      cls: 'bg-gray-100 text-gray-700',
    });
  });

  it('يعرض الحالة كما هي دون كسر عند قيمة غير معروفة أو فارغة', () => {
    expect(delegationStatusBadge('حالة مستقبلية')).toEqual({
      text: 'حالة مستقبلية',
      cls: 'bg-gray-200 text-gray-700',
    });
    expect(delegationStatusBadge(undefined)).toEqual({
      text: 'غير معروفة',
      cls: 'bg-gray-200 text-gray-700',
    });
    expect(delegationStatusBadge('')).toEqual({
      text: 'غير معروفة',
      cls: 'bg-gray-200 text-gray-700',
    });
  });
});

describe('isDelegationPending', () => {
  it('يرجّع true للمعلّقة فقط', () => {
    expect(isDelegationPending('بانتظار رئيس القسم')).toBe(true);
    expect(isDelegationPending('محالة')).toBe(false);
    expect(isDelegationPending('مسجلة أصولًا')).toBe(false);
    expect(isDelegationPending('منفذ إنابة')).toBe(false);
    expect(isDelegationPending(undefined)).toBe(false);
  });
});

describe('withCourtPrefix', () => {
  it('يُسبق القيمة العارية بـ«دائرة تنفيذ» مرة واحدة', () => {
    expect(withCourtPrefix('حلب')).toBe('دائرة تنفيذ حلب');
    expect(withCourtPrefix('  القرداحة  ')).toBe('دائرة تنفيذ القرداحة');
  });

  it('لا يضاعف البادئة للقيم الجاهزة (دائرة/محكمة/تنفيذ)', () => {
    expect(withCourtPrefix('دائرة تنفيذ حلب')).toBe('دائرة تنفيذ حلب');
    expect(withCourtPrefix('دائرة حلب')).toBe('دائرة حلب');
    expect(withCourtPrefix('محكمة التنفيذ الأولى')).toBe('محكمة التنفيذ الأولى');
    expect(withCourtPrefix('تنفيذ دمشق')).toBe('تنفيذ دمشق');
  });

  it('يرجّع فراغًا للفارغ والمعدوم', () => {
    expect(withCourtPrefix('')).toBe('');
    expect(withCourtPrefix('   ')).toBe('');
    expect(withCourtPrefix(null)).toBe('');
    expect(withCourtPrefix(undefined)).toBe('');
  });
});
