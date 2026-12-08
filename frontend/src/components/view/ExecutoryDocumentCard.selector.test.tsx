import { screen } from '@testing-library/react';
import { expect, it } from 'vitest';
import type { DocumentResponse } from '../../types';
import { renderWithQueryClient } from '../../test/queryClient';
import { ExecutoryDocumentCard } from './ExecutoryDocumentCard';

/**
 * `W8b-F3-R5`: قيمة قديمة تحمل `U+FEFF`/فراغًا عالقًا لا تُعرض خامًّا في «نوع السند»؛
 * تُعرض مطبَّعة كي تطابق تصنيف بقية البطاقة (عادي/مصرفي).
 *
 * **مُطبِّع هوية إلزامي:** المُطبِّع الافتراضي في Testing Library يعتبر `U+FEFF` فراغًا فيزيله
 * من نصّ العنصر قبل المطابقة، فيصير الاختبار أجوف (يمرّ حتى مع عرض القيمة الخام).
 */
it('يعرض «نوع السند» مطبَّعًا لقيمة قديمة تحمل BOM', () => {
  const doc = { contractTypeSelector: '\uFEFFعادي', annexes: [] } as unknown as DocumentResponse;

  const { container } = renderWithQueryClient(<ExecutoryDocumentCard doc={doc} />);

  expect(screen.getByText('عادي', { normalizer: (text) => text })).toBeInTheDocument();
  expect(container.textContent).not.toContain('\uFEFF');
});
