import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ExecutedNaturalPersonSection } from './ExecutedNaturalPersonSection';
import { emptyExecutedNaturalPerson } from '../documentFormConstants';
import type { ExecutedNaturalPersonDto } from '../../../types';

function renderPerson(person: ExecutedNaturalPersonDto) {
  render(
    <ExecutedNaturalPersonSection
      isMirror={false}
      partyRepLocked={() => false}
      executedNaturalPersons={[person]}
      onPersonSet={vi.fn()}
      onPersonRemove={vi.fn()}
      onPersonRepActivate={vi.fn()}
      onPersonRepRemove={vi.fn()}
    />,
  );
}

describe('ExecutedNaturalPersonSection · عرض حالة التركة', () => {
  it('«أصالة»: لا يعرض حقول المورث (الطرف حيٌّ بلا تركة)', () => {
    renderPerson({
      ...emptyExecutedNaturalPerson(),
      name: 'سامر',
      representationType: 'أصالة',
    });

    expect(screen.queryByText('اسم المورث المتوفى')).not.toBeInTheDocument();
  });

  it('«أصالة وإضافة»: يعرض حقول المورث المتوفى', () => {
    renderPerson({
      ...emptyExecutedNaturalPerson(),
      name: 'سامر',
      representationType: 'أصالة وإضافة',
    });

    expect(screen.getByText('اسم المورث المتوفى')).toBeInTheDocument();
  });

  it('«إضافة لتركة»: يعرض حقول المورث المتوفى', () => {
    renderPerson({
      ...emptyExecutedNaturalPerson(),
      name: 'سامر',
      representationType: 'إضافة لتركة',
    });

    expect(screen.getByText('اسم المورث المتوفى')).toBeInTheDocument();
  });
});
