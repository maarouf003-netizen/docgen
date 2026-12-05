import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ExecutedNaturalPersonSection } from './ExecutedNaturalPersonSection';
import { emptyExecutedHeir, emptyExecutedNaturalPerson } from '../documentFormConstants';
import type { ExecutedNaturalPersonDto } from '../../../types';

function renderPerson(person: ExecutedNaturalPersonDto) {
  render(
    <ExecutedNaturalPersonSection
      isMirror={false}
      partyRepLocked={() => false}
      executedNaturalPersons={[person]}
      onPersonSet={vi.fn()}
      onPersonRemove={vi.fn()}
      onPersonHeirSet={vi.fn()}
      onPersonHeirAdd={vi.fn()}
      onPersonHeirRemove={vi.fn()}
      onPersonRepActivate={vi.fn()}
      onPersonRepRemove={vi.fn()}
    />,
  );
}

describe('ExecutedNaturalPersonSection · عرض حالة التركة', () => {
  it('صف قديم «أصالة» + ورثة: يعرض الحقول رغم الصفة', () => {
    renderPerson({
      ...emptyExecutedNaturalPerson(),
      name: 'سامر',
      representationType: 'أصالة',
      heirs: [{ ...emptyExecutedHeir(), heirName: 'وريث' }],
    });

    expect(screen.getByText('اسم المورث المتوفى')).toBeInTheDocument();
    expect(screen.getByDisplayValue('وريث')).toBeInTheDocument();
  });

  it('صف «أصالة وإضافة»: يعرض الحقول (M-2c)', () => {
    renderPerson({
      ...emptyExecutedNaturalPerson(),
      name: 'سامر',
      representationType: 'أصالة وإضافة',
    });

    expect(screen.getByText('اسم المورث المتوفى')).toBeInTheDocument();
  });
});
