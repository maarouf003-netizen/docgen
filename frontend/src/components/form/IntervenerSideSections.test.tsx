import { useState } from 'react';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, it, expect } from 'vitest';
import type { DocumentUpsertRequest, IntervenerPartyDto } from '../../types';
import { createEmptyUpsertForm } from '../../pages/documentForm/documentFormPayload';
import { IntervenerSideSections } from './IntervenerSideSections';

function buildForm(
  parties: IntervenerPartyDto[],
  overrides: Partial<DocumentUpsertRequest> = {},
): DocumentUpsertRequest {
  return {
    ...createEmptyUpsertForm(2026, 'دمشق'),
    generalEntitySide: 'intervener',
    intervenerPublicEntities: [{ name: 'وزارة', branch: 'دمشق', governorate: 'دمشق', registryId: 7 }],
    intervenerParties: parties,
    ...overrides,
  };
}

function Harness({ initial }: { initial: DocumentUpsertRequest }) {
  const [form, setForm] = useState(initial);
  return (
    <IntervenerSideSections
      form={form}
      set={(key, value) => setForm((f) => ({ ...f, [key]: value }))}
    />
  );
}

const naturalApplicant = (overrides: Partial<IntervenerPartyDto> = {}): IntervenerPartyDto => ({
  role: 'applicant',
  nature: 'natural',
  name: 'طالب',
  ...overrides,
});

describe('IntervenerSideSections · نوع العنوان والممثل الشرعي والمبالغ', () => {
  it('يعرض «موطن مختار» في نوع عنوان الطرف الأصلي، ويخفي الممثل حتى الضغط', async () => {
    const user = userEvent.setup();
    render(<Harness initial={buildForm([naturalApplicant()])} />);

    expect(screen.getAllByRole('option', { name: 'موطن مختار' }).length).toBeGreaterThan(0);
    expect(screen.queryByLabelText('اسم الممثل الشرعي')).toBeNull();

    await user.click(screen.getAllByRole('button', { name: /إضافة ممثل شرعي/ })[0]);
    expect(await screen.findByLabelText('اسم الممثل الشرعي')).toBeTruthy();
    expect(screen.getByRole('option', { name: 'وصي' })).toBeTruthy();
    expect(screen.getByRole('option', { name: 'وكيل قانوني' })).toBeTruthy();
  });

  it('تغيّر تسمية حقل العنوان مع نوع العنوان (الطرف والممثل)', async () => {
    const user = userEvent.setup();
    render(<Harness initial={buildForm([naturalApplicant()])} />);

    await user.selectOptions(screen.getByLabelText('نوع العنوان'), 'موطن مختار');
    expect(screen.getByLabelText('الموطن المختار')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: /إضافة ممثل شرعي/ }));
    const repTypes = screen.getAllByLabelText('نوع العنوان');
    await user.selectOptions(repTypes[repTypes.length - 1], 'وكيل قانوني');
    expect(screen.getByLabelText('الوكيل القانوني')).toBeTruthy();
  });

  it('يظهر الممثل المحمّل ويُزال فيعود زر الإضافة', async () => {
    const user = userEvent.setup();
    render(
      <Harness
        initial={buildForm([naturalApplicant({ representativeName: 'ممثل', representativeCapacity: 'ولي' })])}
      />,
    );

    expect(screen.getByLabelText('اسم الممثل الشرعي')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: /حذف الممثل/ }));
    expect(screen.queryByLabelText('اسم الممثل الشرعي')).toBeNull();
    expect(screen.getByRole('button', { name: /إضافة ممثل شرعي/ })).toBeTruthy();
  });

  it('يسمّي المبالغ ويستبعد العملة المستعملة ويعزل مفاتيح مصرفي/عادي', async () => {
    const user = userEvent.setup();
    // بذرة amountNumeric: تكشف عكس المفاتيح حرفيًا (القيمة تظهر في «مصرفي» لا «عادي»).
    render(<Harness initial={buildForm([naturalApplicant()], { amountNumeric: 111 })} />);

    expect(screen.getByText('المبلغ المطالب به')).toBeTruthy();
    const amountField = () => screen.getByLabelText('المبلغ المطالب به') as HTMLInputElement;
    expect(amountField().value).toBe('111');

    // لا تكرار للعملة: الخانة الثانية لا تعرض «ليرة سورية» (المستعملة في الأولى).
    await user.click(screen.getByRole('button', { name: /مبلغ آخر/ }));
    expect(screen.getByText('المبلغ الثاني')).toBeTruthy();
    const currencies = screen.getAllByLabelText('العملة');
    const secondOptions = within(currencies[1] as HTMLElement)
      .getAllByRole('option')
      .map((o) => o.textContent);
    expect(secondOptions).not.toContain('ليرة سورية');
    expect(secondOptions).toContain('دولار أمريكي');

    // اقتران المفاتيح: مبلغ «مصرفي» يغيب في «عادي» ويعود في «مصرفي».
    await user.selectOptions(screen.getByLabelText('نوع السند'), 'عادي');
    expect(amountField().value).toBe('');
    await user.selectOptions(screen.getByLabelText('نوع السند'), 'مصرفي');
    expect(amountField().value).toBe('111');
  });

  it('يعرض الخانات المحفوظة عند التعديل (الثانية/الثالثة) بلا إخفاء', () => {
    render(
      <Harness initial={buildForm([naturalApplicant()], { amountNumeric: 100, amount3Numeric: 300 })} />,
    );

    expect(screen.getByText('المبلغ الثاني')).toBeTruthy();
    expect(screen.getByText('المبلغ الثالث')).toBeTruthy();
    expect((screen.getByLabelText('المبلغ الثالث') as HTMLInputElement).value).toBe('300');
  });
});
