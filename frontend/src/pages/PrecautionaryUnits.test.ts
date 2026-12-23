import { describe, it, expect } from 'vitest';
import {
  emptyApplicantPublicEntity,
  emptyExecutedNaturalPerson,
  emptyExecutedPublicEntity,
  emptyExecutionApplicant,
  emptyGuarantor,
} from '../components/form/documentFormConstants';
import { buildDocumentPayload, createEmptyUpsertForm } from './documentForm/documentFormPayload';
import { validateDocumentForm } from './documentForm/documentFormValidation';
import type { BuildDocumentPayloadInput } from './documentForm/documentFormPayload';
import type { DocumentFormValidationInput } from './documentForm/documentFormValidation';
import type { DocumentUpsertRequest } from '../types';
import { buildStatusSummary, occurrenceLine } from '../components/view/viewFormat';
import { makeDocument } from '../test/factories';
import { formatDate } from '../utils/dates';

function payloadInput(overrides: Partial<BuildDocumentPayloadInput> = {}): BuildDocumentPayloadInput {
  return {
    form: createEmptyUpsertForm(2026, 'دمشق'),
    isEdit: false,
    isOrdinary: false,
    currentYear: 2026,
    guarantors: [emptyGuarantor()],
    borrowerHeirs: [],
    assets: [],
    executionApplicants: [emptyExecutionApplicant()],
    executedPublicEntities: [emptyExecutedPublicEntity()],
    executedNaturalPersons: [emptyExecutedNaturalPerson()],
    applicantPublicEntities: [emptyApplicantPublicEntity()],
    ...overrides,
  };
}

function validationInput(form: Partial<DocumentUpsertRequest>): DocumentFormValidationInput {
  return {
    form: { ...createEmptyUpsertForm(2026, 'دمشق'), ...form },
    isEdit: false,
    isMirror: false,
    currentYear: 2026,
    branchCircuits: [],
    applicantPublicEntities: [],
    executedPublicEntities: [],
    executionApplicants: [],
    executedNaturalPersons: [],
    borrowerHeirs: [],
    guarantors: [],
    wasOriginallyStruckOff: false,
  };
}

describe('قرار الحجز الاحتياطي — الحمولة والتحقق', () => {
  it('يرسل precautionaryType الافتراضي «عادي» عند الاحتياطي ويطبّع القيم', () => {
    const form: DocumentUpsertRequest = {
      ...createEmptyUpsertForm(2026, 'دمشق'),
      contractTypeSelector: ' احتياطي ',
      precautionaryType: '  ',
    };
    const payload = buildDocumentPayload(payloadInput({ form }));
    expect(payload.contractTypeSelector).toBe('احتياطي');
    expect(payload.precautionaryType).toBe('عادي');

    const banking = buildDocumentPayload(
      payloadInput({
        form: { ...form, contractTypeSelector: 'احتياطي', precautionaryType: ' مصرفي ' },
      }),
    );
    expect(banking.precautionaryType).toBe('مصرفي');
  });

  it('لا يرسل precautionaryType عند غير الاحتياطي', () => {
    const payload = buildDocumentPayload(
      payloadInput({
        form: {
          ...createEmptyUpsertForm(2026, 'دمشق'),
          contractTypeSelector: 'عادي',
          precautionaryType: 'عادي',
        },
      }),
    );
    expect(payload.contractTypeSelector).toBe('عادي');
    expect(payload.precautionaryType).toBeUndefined();
  });

  it('يتطلب نوع حجز صالحًا عند اختيار الاحتياطي ويشير للحقل', () => {
    expect(
      validateDocumentForm(validationInput({ contractTypeSelector: 'احتياطي', precautionaryType: '' })),
    ).toEqual({ message: 'اختر نوع الحجز الاحتياطي', focusField: 'precautionaryType' });
    expect(
      validateDocumentForm(
        validationInput({ contractTypeSelector: 'احتياطي', precautionaryType: 'مصرفي' }),
      ),
    ).toBeNull();
  });

  it('يرفض الاحتياطي لغير صفة «طالبة تنفيذ»', () => {
    expect(
      validateDocumentForm(
        validationInput({
          generalEntitySide: 'restoration',
          contractTypeSelector: 'احتياطي',
          precautionaryType: 'عادي',
        }),
      ),
    ).toEqual({
      message: 'نوع السند «احتياطي» متاح فقط لملف «الجهة العامة طالبة التنفيذ»',
      focusField: 'contractTypeSelector',
    });
  });

  it('يعرض ملخص حالة «منفذ» ووقعتها بتاريخ التنفيذ للاحتياطي', () => {
    const doc = makeDocument({
      contractTypeSelector: 'احتياطي',
      precautionaryType: 'عادي',
      execStatus: 'منفذ',
      displayStatus: 'منفذ',
      precautionaryExecutionDate: '2026-08-15',
    });
    expect(buildStatusSummary(doc)).toContain('منفذ');
    expect(buildStatusSummary(doc)).toContain(formatDate('2026-08-15'));
    const line = occurrenceLine({
      id: 1,
      occurrenceType: 'executed',
      occurrenceTypeLabel: 'منفذ',
      details: { precautionaryExecutionDate: '2026-08-15' },
    });
    expect(line).toContain('منفذ');
    expect(line).toContain(formatDate('2026-08-15'));
  });
});
