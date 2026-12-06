import { describe, expect, it } from 'vitest';
import { buildAppellantOptions, buildAllParties } from './appealOptions';
import { APPEAL_DIRECTION_AGAINST_US, APPEAL_DIRECTION_APPELLANTS } from '../../utils/appealStatus';
import { makeDocument } from '../../test/factories';
import type { DocumentResponse } from '../../types';

describe('buildAppellantOptions', () => {
  it('في وضع «طالبة تنفيذ» ومستأنِفين: الجهات العامة الطالبة فقط', () => {
    const doc = {
      ...makeDocument(),
      generalEntitySide: 'applicant',
      applicantPublicEntities: [
        { id: 11, name: 'جهة أ' },
        { id: 12, name: 'جهة ب' },
      ],
    } as unknown as DocumentResponse;

    const options = buildAppellantOptions(doc, APPEAL_DIRECTION_APPELLANTS);
    expect(options.map((o) => `${o.kind}:${o.partyId}`)).toEqual(['applicant-entity:11', 'applicant-entity:12']);
    expect(options[0].name).toBe('جهة أ');
  });

  it('في وضع «طالبة ترميم»: نفس أطراف «طالبة تنفيذ» حرفيًا (جهات طالبة + مقترض/كفلاء/ورثة)', () => {
    const doc = {
      ...makeDocument({
        borrowerName: 'أحمد',
        borrowerFather: 'خالد',
        borrowerFamily: 'الخطيب',
      }),
      generalEntitySide: 'restoration',
      applicantPublicEntities: [{ id: 21, name: 'جهة الترميم' }],
      guarantors: [{ id: 5, name: 'كفيل', father: 'أ', family: 'ب' }],
    } as unknown as DocumentResponse;

    const appellants = buildAppellantOptions(doc, APPEAL_DIRECTION_APPELLANTS);
    expect(appellants.map((o) => `${o.kind}:${o.partyId}`)).toEqual(['applicant-entity:21']);

    const appellees = buildAppellantOptions(doc, APPEAL_DIRECTION_AGAINST_US);
    expect(appellees.map((o) => o.kind)).toEqual(['borrower', 'guarantor']);
  });

  it('في وضع «طالبة تنفيذ» ومستأنف علينا: الكفيل وورثة المقترض (المقترض المتوفى لا يظهر)', () => {
    const doc = {
      ...makeDocument({
        borrowerName: 'أحمد',
        borrowerFather: 'خالد',
        borrowerFamily: 'الخطيب',
      }),
      generalEntitySide: 'applicant',
      guarantors: [{ id: 5, name: 'كفيل', father: 'أ', family: 'ب' }],
      borrowerHeirs: [{ id: 7, name: 'وارث', father: 'أحمد', family: 'الخطيب' }],
    } as unknown as DocumentResponse;

    const options = buildAppellantOptions(doc, APPEAL_DIRECTION_AGAINST_US);
    expect(options.map((o) => o.kind)).toEqual(['guarantor', 'heir']);
    expect(options[0].name).toBe('كفيل أ ب');
    expect(options[1].name).toBe('وارث أحمد الخطيب');
  });

  it('في وضع «منفذ عليه»: الجهات ثم الأشخاص الطبيعيون كلهم كأطراف', () => {
    const doc = {
      ...makeDocument(),
      generalEntitySide: 'executed',
      executedNaturalPersons: [
        {
          id: 21,
          name: 'سامر',
          father: 'نبيل',
          family: 'الحلبي',
          representationType: 'إضافة لتركة',
          deceasedName: 'المورث',
        },
      ],
      executedPublicEntities: [{ id: 41, entityName: 'شركة المياه' }],
      executionApplicants: [
        {
          id: 61,
          name: 'طالب',
          father: 'تنفيذ',
          family: 'عام',
          representationType: 'إضافة لتركة',
          deceasedName: 'المورث',
        },
      ],
    } as unknown as DocumentResponse;

    const options = buildAppellantOptions(doc, APPEAL_DIRECTION_AGAINST_US);
    expect(options.map((o) => o.kind)).toEqual(['executed-natural', 'executed-public']);
    expect(options.map((o) => o.partyId)).toEqual([21, 41]);
  });

  it('يبقي «أصالة وإضافة» كطرف حيّ (الوارث هو الطرف)', () => {
    const doc = {
      ...makeDocument(),
      generalEntitySide: 'executed',
      executedNaturalPersons: [
        {
          id: 21,
          name: 'سامر',
          father: 'نبيل',
          family: 'الحلبي',
          representationType: 'أصالة وإضافة',
          deceasedName: 'المورث',
        },
      ],
    } as unknown as DocumentResponse;

    const options = buildAppellantOptions(doc, APPEAL_DIRECTION_AGAINST_US);
    expect(options.some((o) => o.kind === 'executed-natural' && o.partyId === 21)).toBe(true);
  });

  it('في وضع «منفذ عليه» ومستأنِفين: طالبو التنفيذ', () => {
    const doc = {
      ...makeDocument(),
      generalEntitySide: 'deposit',
      executionApplicants: [{ id: 51, name: 'طالب', father: 'تنفيذ', family: 'عام' }],
    } as unknown as DocumentResponse;

    const options = buildAppellantOptions(doc, APPEAL_DIRECTION_APPELLANTS);
    expect(options.map((o) => o.kind)).toEqual(['execution-applicant']);
    expect(options[0].name).toBe('طالب تنفيذ عام');
  });

  it('يضيف المتدخلين وأوراثهم في الاتجاهين وفي قائمة المستأنف عليهم', () => {
    const doc = {
      ...makeDocument(),
      generalEntitySide: 'executed',
      executionApplicants: [{ id: 51, name: 'طالب', father: 'تنفيذ', family: 'عام' }],
      interventions: [
        { id: 9, nature: 'legal', entityName: 'شركة المتدخلة' },
        {
          id: 10,
          nature: 'natural',
          name: 'متدخل',
          father: 'متوفى',
          family: 'الأول',
          heirs: [{ id: 8, name: 'وريث', father: 'المتدخل', family: 'الأول' }],
        },
      ],
    } as unknown as DocumentResponse;

    const appellants = buildAppellantOptions(doc, APPEAL_DIRECTION_APPELLANTS);
    expect(appellants.map((o) => `${o.kind}:${o.partyId}`)).toEqual([
      'execution-applicant:51',
      'intervention:9',
      'intervention-heir:8',
    ]);
    expect(appellants[1].name).toBe('شركة المتدخلة');
    expect(appellants.some((o) => o.kind === 'intervention' && o.partyId === 10)).toBe(false);

    const againstUs = buildAppellantOptions(doc, APPEAL_DIRECTION_AGAINST_US);
    expect(againstUs.some((o) => `${o.kind}:${o.partyId}` === 'intervention:9')).toBe(true);

    const all = buildAllParties(doc);
    expect(all).toEqual(expect.arrayContaining([
      expect.objectContaining({ kind: 'intervention', partyId: 9, name: 'شركة المتدخلة' }),
      expect.objectContaining({ kind: 'intervention-heir', partyId: 8, name: 'وريث المتدخل الأول' }),
    ]));
  });

  it('يستبدل المقترض/الكفيل المتوفى بورثته في أطراف الاستئناف', () => {
    const doc = {
      ...makeDocument(),
      generalEntitySide: 'applicant',
      borrowerHeirs: [{ id: 81, name: 'وريث المقترض', father: 'أحمد', family: 'الخطيب' }],
      guarantors: [
        { id: 5, name: 'كفيل', father: 'أ', family: 'ب', heirs: [{ id: 91, name: 'وريث الكفيل' }] },
      ],
    } as unknown as DocumentResponse;

    const all = buildAllParties(doc);
    expect(all.some((o) => o.kind === 'borrower')).toBe(false);
    expect(all.some((o) => o.kind === 'guarantor')).toBe(false);
    expect(all).toEqual(expect.arrayContaining([
      expect.objectContaining({ kind: 'heir', partyId: 81, name: 'وريث المقترض أحمد الخطيب' }),
      expect.objectContaining({ kind: 'heir', partyId: 91, name: 'وريث الكفيل' }),
    ]));
  });
});
