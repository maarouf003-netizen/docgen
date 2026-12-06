import { useState } from 'react';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, it, expect } from 'vitest';
import type { DocumentUpsertRequest, IntervenerPartyDto } from '../../types';
import { createEmptyUpsertForm } from '../../pages/documentForm/documentFormPayload';
import { IntervenerSideSections } from './IntervenerSideSections';

function buildForm(parties: IntervenerPartyDto[]): DocumentUpsertRequest {
  return {
    ...createEmptyUpsertForm(2026, 'دمشق'),
    generalEntitySide: 'intervener',
    intervenerPublicEntities: [{ name: 'وزارة', branch: 'دمشق', governorate: 'دمشق', registryId: 7 }],
    intervenerParties: parties,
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

describe('IntervenerSideSections · نوع العنوان والممثل الشرعي والمبالغ', () => {
  it('يعرض «موطن مختار» في نوع عنوان الطرف الأصلي، ويخفي الممثل حتى الضغط', async () => {
    const user = userEvent.setup();
    render(
      <Harness
        initial={buildForm([
          { role: 'applicant', nature: 'natural', name: 'طالب', addressType: 'عنوان' },
          { role: 'executed', nature: 'natural', name: 'منفذ عليه' },
        ])}
      />,
    );

    // نوع عنوان الطرف الأصلي يضم «موطن مختار».
    expect(screen.getAllByRole('option', { name: 'موطن مختار' }).length).toBeGreaterThan(0);

    // حقول الممثل مخفية افتراضيًا.
    expect(screen.queryByLabelText('اسم الممثل الشرعي')).toBeNull();

    // زر الإضافة يظهر محرر الممثل الشرعي (صفة منسدلة + نوع عنوان قانوني).
    await user.click(screen.getAllByRole('button', { name: /إضافة ممثل شرعي/ })[0]);
    expect(await screen.findByLabelText('اسم الممثل الشرعي')).toBeTruthy();
    expect(screen.getByRole('option', { name: 'وصي' })).toBeTruthy();
    expect(screen.getByRole('option', { name: 'وكيل قانوني' })).toBeTruthy();
  });

  it('يسمّي خانة المبلغ الأولى «المبلغ المطالب به» ثم الثاني/الثالث', async () => {
    const user = userEvent.setup();
    render(
      <Harness
        initial={buildForm([{ role: 'applicant', nature: 'natural', name: 'طالب' }])}
      />,
    );

    expect(screen.getByText('المبلغ المطالب به')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: /مبلغ آخر/ }));
    expect(screen.getByText('المبلغ الثاني')).toBeTruthy();
  });
});
