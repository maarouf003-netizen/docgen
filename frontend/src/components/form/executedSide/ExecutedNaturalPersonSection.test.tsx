import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ExecutedNaturalPersonSection } from './ExecutedNaturalPersonSection';
import { emptyExecutedHeir, emptyExecutedNaturalPerson } from '../documentFormConstants';

describe('ExecutedNaturalPersonSection · صف قديم «أصالة» + ورثة', () => {
  it('يعرض حقول المورث والورثة عند وجود ورثة حتى لو كانت الصفة «أصالة»', () => {
    const person = {
      ...emptyExecutedNaturalPerson(),
      name: 'سامر',
      representationType: 'أصالة',
      heirs: [{ ...emptyExecutedHeir(), heirName: 'وريث' }],
    };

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

    // بدون إصلاح hasEstate كانت هذه الحقول مخفية، فلا يرى المستخدم الورثة التي تسبب الرفض.
    expect(screen.getByText('اسم المورث المتوفى')).toBeInTheDocument();
    expect(screen.getByDisplayValue('وريث')).toBeInTheDocument();
  });
});
