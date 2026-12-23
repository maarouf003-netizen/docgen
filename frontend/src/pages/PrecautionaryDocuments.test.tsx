import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, within } from '@testing-library/react';
import type { ReactNode } from 'react';
import { renderWithQueryClient } from '../test/queryClient';
import PrecautionaryDocuments from './PrecautionaryDocuments';
import { makeDocument } from '../test/factories';
import { formatDate } from '../utils/dates';
import type { DocumentResponse } from '../types';

vi.mock('react-router-dom', () => ({
  Link: ({ children, to }: { children: ReactNode; to: string }) => <a href={to}>{children}</a>,
}));

const isMobileMock = vi.hoisted(() => vi.fn());

vi.mock('../api/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../api/client')>();
  return { ...actual, api: { get: vi.fn(), post: vi.fn() } };
});

vi.mock('../hooks/useMediaQuery', () => ({ useIsMobile: () => isMobileMock() }));

import { api } from '../api/client';

function mockPage(items: DocumentResponse[]) {
  (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
    data: { page: 1, perPage: 20, totalCount: items.length, totalPages: 1, items },
  });
}

type ListItemFixture = DocumentResponse & {
  contractTypeSelector?: string | null;
  precautionaryType?: string | null;
  precautionaryExecutionDate?: string | null;
  registrationDate?: string | null;
};

function anItem(overrides: Partial<ListItemFixture> = {}): ListItemFixture {
  return makeDocument({
    id: 7,
    contractTypeSelector: 'احتياطي',
    precautionaryType: 'مصرفي',
    execStatus: 'منفذ',
    displayStatus: 'منفذ',
    registrationDate: '2026-06-01T00:00:00Z',
    precautionaryExecutionDate: '2026-08-15',
    ...overrides,
  });
}

beforeEach(() => {
  vi.clearAllMocks();
  isMobileMock.mockReturnValue(false);
});

describe('PrecautionaryDocuments', () => {
  it('يعرض العنوان وطلب contractTypeSelector=احتياطي والصف مع النوع وشارة الحالة', async () => {
    mockPage([anItem()]);
    renderWithQueryClient(<PrecautionaryDocuments />);

    expect(await screen.findByRole('heading', { name: 'الحجوز الاحتياطية' })).toBeInTheDocument();
    const table = await screen.findByRole('table');
    expect(within(table).getByText('تاريخ التسجيل')).toBeInTheDocument();
    expect(within(table).getByText('أحمد خالد الخطيب')).toBeInTheDocument();
    expect(within(table).getByText('مصرفي')).toBeInTheDocument();
    expect(within(table).getByText('منفذ')).toBeInTheDocument();
    expect(within(table).getByText(/تاريخ التنفيذ:/)).toHaveTextContent(formatDate('2026-08-15', '—'));
    expect(within(table).getByText(formatDate('2026-06-01T00:00:00Z', '—'))).toBeInTheDocument();

    const listCall = vi.mocked(api.get).mock.calls
      .map(([url]) => String(url))
      .find((url) => url.startsWith('/documents/list?'));
    expect(listCall).toBeDefined();
    const params = new URLSearchParams(listCall!.split('?')[1] ?? '');
    expect(params.get('contractTypeSelector')).toBe('احتياطي');
  });

  it('يعرض بطاقة الجوال بسطر نوع السند ونوع الحجز وتاريخ التنفيذ للمنفذ', async () => {
    isMobileMock.mockReturnValue(true);
    mockPage([anItem({ precautionaryType: 'عادي' })]);
    renderWithQueryClient(<PrecautionaryDocuments />);

    expect(await screen.findByText('أحمد خالد الخطيب')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.getByText('منفذ')).toBeInTheDocument();
    expect(
      screen.getByText('نوع السند: قرار حجز احتياطي — نوع الحجز: عادي'),
    ).toBeInTheDocument();
    expect(screen.getByText(/تاريخ التنفيذ:/)).toBeInTheDocument();
  });

  it('يعرض الحالة الفارغة عند عدم وجود حجوز احتياطية', async () => {
    mockPage([]);
    isMobileMock.mockReturnValue(true);
    renderWithQueryClient(<PrecautionaryDocuments />);
    expect(await screen.findByText('لا توجد حجوز احتياطية')).toBeInTheDocument();
  });
});
