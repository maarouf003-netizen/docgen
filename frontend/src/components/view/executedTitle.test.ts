import { describe, expect, it } from 'vitest';
import { makeDocument } from '../../test/factories';
import { executedTitle } from './viewFormat';

function executedDoc(overrides: Parameters<typeof makeDocument>[0] = {}) {
  return makeDocument({
    generalEntitySide: 'executed',
    generalEntitySideLabel: 'الجهة العامة منفذ عليها',
    ...overrides,
  });
}

describe('executedTitle — صفة «الجهة العامة منفذ عليها»', () => {
  it('يعرض الجهة العامة قبل الشخص الطبيعي افتراضيًا (عنوان البوابة)', () => {
    const doc = executedDoc({
      executedPublicEntities: [{ id: 1, entityName: 'المصرف العقاري', nature: 'public' }],
      executedNaturalPersons: [{ id: 1, name: 'سامر', father: 'حسن', family: 'علي' }],
    });

    expect(executedTitle(doc)).toBe('المصرف العقاري');
  });

  it('يعرض طالب التنفيذ أولًا في عنوان التفاصيل الداخلية (preferApplicant)', () => {
    const doc = executedDoc({
      executedPublicEntities: [{ id: 1, entityName: 'المصرف العقاري', nature: 'public' }],
      executedNaturalPersons: [{ id: 1, name: 'سامر', father: 'حسن', family: 'علي' }],
      executionApplicants: [{ id: 1, name: 'أحمد', father: 'خالد', family: 'الخطيب' }],
    });

    expect(executedTitle(doc, true)).toBe('أحمد خالد الخطيب');
    expect(executedTitle(doc)).toBe('المصرف العقاري');
  });

  it('يعيد الجهة العامة حتى لو سبقها شخص اعتباري في السجل', () => {
    const doc = executedDoc({
      executedPublicEntities: [
        { id: 1, entityName: 'شركة الهدى', nature: 'legal' },
        { id: 2, entityName: 'المصرف العقاري', nature: 'public' },
      ],
    });

    expect(executedTitle(doc)).toBe('المصرف العقاري');
  });

  it('يستخدم طالب التنفيذ بديلًا عند غياب الجهة والشخص', () => {
    const doc = executedDoc({
      applicant: '',
      executionApplicants: [{ id: 1, name: 'أحمد', father: 'خالد', family: 'الخطيب' }],
    });

    expect(executedTitle(doc)).toBe('أحمد خالد الخطيب');
  });
});
