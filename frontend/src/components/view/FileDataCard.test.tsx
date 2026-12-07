import { describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import { FileDataCard } from './FileDataCard';
import type { DocumentOccurrenceDto, DocumentResponse } from '../../types';

function makeDoc(occurrences: DocumentOccurrenceDto[]): DocumentResponse {
  return {
    id: 1,
    court: 'محكمة دمشق',
    fileNumber: '101',
    displayFileYear: '2026',
    occurrences,
  } as unknown as DocumentResponse;
}

function moved(occurrenceType: 'source-file-moved' | 'mirror-file-moved', id: number): DocumentOccurrenceDto {
  return {
    id,
    occurrenceType,
    occurrenceTypeLabel: occurrenceType === 'source-file-moved' ? 'نقل الملف المنيب' : 'نقل الملف المناب',
    fileNumber: '66',
    fileType: 'صلح',
    year: 2026,
    fromCircuitName: 'دائرة المصدر',
    toCircuitName: 'دائرة الوجهة',
  };
}

const baseProps = {
  isLawyer: false,
  showBranch: true,
  showLawyer: false,
  canViewChanges: false,
  onOpenBaseNumbers: vi.fn(),
  onOpenAssignments: vi.fn(),
  onOpenChanges: vi.fn(),
};

describe('FileDataCard (عزل مستهلكي circuit-referred — C2-ب)', () => {
  it('يعرض «الرقم السابق قبل النقل» من وقعة circuit-referred كما هو', () => {
    render(
      <FileDataCard
        {...baseProps}
        doc={makeDoc([
          {
            id: 1,
            occurrenceType: 'circuit-referred',
            occurrenceTypeLabel: 'إحالة نقل دائرة',
            fileNumber: '66',
            fileType: 'صلح',
            year: 2026,
            fromCircuitName: 'دائرة المصدر',
            toCircuitName: 'دائرة الوجهة',
          },
        ])}
      />,
    );
    expect(screen.getByText(/الرقم السابق قبل النقل: 66 صلح/)).toBeInTheDocument();
  });

  it('يعرض حقول «الملف المرمم» لصفة الترميم فقط', () => {
    const { rerender } = render(
      <FileDataCard
        {...baseProps}
        doc={{
          ...makeDoc([]),
          generalEntitySide: 'restoration',
          restoredFileNumber: '900',
          restoredFileType: 'صلح',
          restoredFileYear: '2020',
        }}
      />,
    );
    expect(screen.getByText('رقم الملف المرمم')).toBeInTheDocument();
    expect(screen.getByText('900')).toBeInTheDocument();
    expect(screen.getByText('نوع الملف المرمم')).toBeInTheDocument();
    expect(screen.getByText('صلح')).toBeInTheDocument();
    expect(screen.getByText('سنة الملف المرمم')).toBeInTheDocument();
    expect(screen.getByText('2020')).toBeInTheDocument();

    rerender(<FileDataCard {...baseProps} doc={{ ...makeDoc([]), generalEntitySide: 'applicant' }} />);
    expect(screen.queryByText('رقم الملف المرمم')).not.toBeInTheDocument();

    // الترميم بلا قيم عرضية: تُظهر الخلايا «—» بدل واجهة مكسورة/فارغة صامتة.
    rerender(<FileDataCard {...baseProps} doc={{ ...makeDoc([]), generalEntitySide: 'restoration' }} />);
    for (const label of ['رقم الملف المرمم', 'نوع الملف المرمم', 'سنة الملف المرمم']) {
      const cell = screen.getByText(label).closest('div');
      expect(cell).not.toBeNull();
      expect(within(cell as HTMLElement).getByText('—')).toBeInTheDocument();
    }
  });

  it('لا يعرض «الرقم السابق قبل النقل» بأي من النوعين الجديدين (الفلتر الحرفي لا يتأثر)', () => {
    render(
      <FileDataCard {...baseProps} doc={makeDoc([moved('source-file-moved', 2), moved('mirror-file-moved', 3)])} />,
    );
    expect(screen.queryByText(/الرقم السابق قبل النقل/)).not.toBeInTheDocument();
  });
});
