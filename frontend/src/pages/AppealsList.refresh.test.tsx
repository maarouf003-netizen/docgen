import { describe, expect, it, vi, beforeEach } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import AppealsList from './AppealsList';
import { makeDocument } from '../test/factories';
import { renderWithQueryClient } from '../test/queryClient';
import { stubMobile } from '../test/stubMobile';
import type { AppealDto } from '../types';

const { apiMock, authMock } = vi.hoisted(() => ({
  apiMock: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() },
  authMock: vi.fn(),
}));

vi.mock('../api/client', () => ({
  api: apiMock,
  getApiErrorMessage: () => 'خطأ في الخادم',
}));
vi.mock('../auth/useAuth', () => ({ useAuth: () => authMock() }));

vi.mock('react-router-dom', async (importOriginal) => {
  const original = await importOriginal<typeof import('react-router-dom')>();
  return { ...original, Link: ({ to, children, ...rest }: any) => <a href={to} {...rest}>{children}</a> };
});

/**
 * نافذة تعديل القيد مختصرة إلى زر «حفظ» ينادي `onSaved` — الهدف اختبار عقد
 * «حفظ نافذة يعيد جلب القائمة»، لا نموذج النافذة نفسه (له اختباراته).
 */
vi.mock('../components/appeal/AppealRegistrationModal', () => ({
  default: ({ onSaved }: { onSaved: () => void }) => (
    <div role="dialog" aria-label="تعديل القيد">
      <button type="button" onClick={onSaved}>حفظ القيد</button>
    </div>
  ),
}));

function makeAppeal(overrides: Partial<AppealDto> = {}): AppealDto {
  const doc = makeDocument();
  return {
    id: 1,
    documentId: doc.id,
    documentLabel: 'أحمد خالد الخطيب',
    fileNumber: doc.fileNumber,
    fileType: doc.fileType,
    fileYear: doc.fileYear,
    court: doc.court,
    direction: 'appellants',
    directionLabel: 'مستأنِفين',
    status: 'pending',
    statusLabel: 'منظور',
    appellants: [{ kind: 'applicant-entity', partyId: 1, name: 'المؤسسة العامة للكهرباء' }],
    appellees: [],
    needsRotation: false,
    partiesDegraded: false,
    createdAt: '2026-08-01T00:00:00Z',
    createdById: 55,
    ...overrides,
  };
}

beforeEach(() => {
  stubMobile(false);
  vi.clearAllMocks();
  authMock.mockReturnValue({ user: { id: 7, role: 'lawyer' } });
  apiMock.get.mockResolvedValue({
    data: { items: [makeAppeal({ assignedLawyerId: 7 })], totalCount: 1, totalPages: 1 },
  });
});

describe('AppealsList — إبطال الاستعلام بعد حفظ نافذة', () => {
  it('حفظ نافذة تعديل القيد يعيد جلب القائمة (إبطال المفتاح لا تجاهلًا)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<AppealsList />);
    await screen.findByRole('table');
    const callsBefore = apiMock.get.mock.calls.filter(([url]) => url === '/appeals').length;

    await user.click(screen.getByRole('button', { name: 'تعديل القيد' }));
    await user.click(await screen.findByRole('button', { name: 'حفظ القيد' }));

    await vi.waitFor(() => {
      const callsAfter = apiMock.get.mock.calls.filter(([url]) => url === '/appeals').length;
      expect(callsAfter).toBe(callsBefore + 1);
    });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });
});
