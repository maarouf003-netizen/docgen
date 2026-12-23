import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, within, waitFor, fireEvent, act } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import DocumentsList from './DocumentsList';
import { createTestQueryClient, renderWithQueryClient, withQueryClient } from '../test/queryClient';
import type { DocumentResponse, PagedResult } from '../types';
import { makeDocument } from '../test/factories';
import { saveLastViewedDocumentId } from '../utils/listSession';

const searchQueryMock = vi.hoisted(() => ({ value: '' }));

vi.mock('react-router-dom', () => ({
  Link: ({ children, to, ...rest }: { children: ReactNode; to: string } & Record<string, unknown>) => (
    <a href={to} {...rest}>
      {children}
    </a>
  ),
  useSearchParams: () => [new URLSearchParams(searchQueryMock.value)],
}));

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'خطأ من الخادم',
  getDownloadErrorMessage: async (error: unknown) => {
    const data = (error as { response?: { data?: unknown } })?.response?.data;
    if (data instanceof Blob) {
      try {
        const parsed = JSON.parse(await data.text()) as { message?: unknown };
        if (typeof parsed?.message === 'string' && parsed.message.trim().length > 0) {
          return parsed.message;
        }
      } catch {
        // يسقط للرسالة العامة أدناه.
      }
    }
    return 'خطأ من الخادم';
  },
}));

import { api } from '../api/client';
import { stubMobile } from '../test/stubMobile';

function mockPage(items: DocumentResponse[]) {
  (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
    if (url.startsWith('/documents/filter-options')) {
      return Promise.resolve({
        data: {
          applicants: ['المدعي'],
          courts: ['دمشق'],
          lawyers: ['المحامي سامر'],
          administrativeBranches: ['الفرع الرئيسي - دمشق'],
          branches: ['فرع المزة'],
          publicEntityBranches: ['فرع المزة'],
        },
      });
    }
    return Promise.resolve({
      data: {
        page: 1,
        perPage: 20,
        totalCount: items.length,
        totalPages: Math.ceil(items.length / 20),
        items,
      },
    });
  });
}

/** تحميل القائمة مع تصدير إكسل عبر axios (blob) كما يفعل المكوّن الفعلي. */
function mockPageWithExport(items: DocumentResponse[]) {
  (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
    if (url.startsWith('/documents/export')) {
      return Promise.resolve({ data: new Blob(['xlsx']) });
    }
    if (url.startsWith('/documents/filter-options')) {
      return Promise.resolve({
        data: {
          applicants: ['المدعي'],
          courts: ['دمشق'],
          lawyers: ['المحامي سامر'],
          administrativeBranches: ['الفرع الرئيسي - دمشق'],
          branches: ['فرع المزة'],
          publicEntityBranches: ['فرع المزة'],
        },
      });
    }
    return Promise.resolve({
      data: {
        page: 1,
        perPage: 20,
        totalCount: items.length,
        totalPages: Math.ceil(items.length / 20),
        items,
      },
    });
  });
}

function expectExportRequestedWithStatus() {
  expect(api.get).toHaveBeenCalledWith(
    '/documents/export',
    expect.objectContaining({
      params: expect.objectContaining({ status: 'متداول' }),
      responseType: 'blob',
    }),
  );
}

function renderList(queryClient?: ReturnType<typeof createTestQueryClient>) {
  return renderWithQueryClient(<DocumentsList />, queryClient);
}

function stubDesktop() {
  Object.defineProperty(window, 'matchMedia', {
    writable: true,
    value: vi.fn().mockImplementation((query: string) => ({
      matches: false,
      media: query,
      onchange: null,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      addListener: vi.fn(),
      removeListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })),
  });
}

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  searchQueryMock.value = '';
  stubDesktop();
  Element.prototype.scrollIntoView = vi.fn();
  useAuthMock.mockReturnValue({
    hasFullAccess: true,
    isHead: false,
    user: { role: 'manager', id: 1 },
  });
});

describe('DocumentsList', () => {
  it('يطلب عشرين نتيجة للصفحة الأولى (عقد الترقيم مع الخلفية)', async () => {
    mockPage([]);
    renderList();

    await waitFor(() => {
      const listCalls = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls
        .filter(([url]) => String(url).startsWith('/documents/list'));
      expect(listCalls.length).toBeGreaterThan(0);
      expect(String(listCalls[0][0])).toContain('perPage=20');
    });
  });

  it('يعرض الأعمدة الجديدة بالترتيب المعتمد: فرع الإدارة، الحالة، طالب التنفيذ، فرع الجهة العامة، المنفذ عليه، دائرة التنفيذ، رقم الملف، المحامي المختص، الإجراءات والملاحظات', async () => {
    const page: PagedResult<DocumentResponse> = {
      page: 1,
      perPage: 20,
      totalCount: 1,
      totalPages: 1,
      items: [
        makeDocument({ id: 1, isDraft: true, execStatus: '', documentType: 'تحت رفع - س' }),
      ],
    };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: page });

    renderList();

    const table = await screen.findByRole('table');
    const headers = within(table).getAllByRole('columnheader').map((h) => h.textContent ?? '');
    const expected = [
      'فرع الإدارة',
      'الحالة',
      'طالب التنفيذ',
      'فرع الجهة العامة',
      'المنفذ عليه',
      'دائرة التنفيذ',
      'رقم الملف',
      'المحامي المختص',
      'الإجراءات والملاحظات',
    ];
    expect(headers.length).toBe(expected.length);
    expected.forEach((label, i) => {
      expect(headers[i]).toContain(label);
    });
    expect(within(table).getByRole('button', { name: 'فلترة الحالة' })).toBeInTheDocument();
    expect(within(table).getByRole('button', { name: 'فلترة طالب التنفيذ' })).toBeInTheDocument();
    expect(within(table).getByRole('button', { name: 'فلترة دائرة التنفيذ' })).toBeInTheDocument();
    expect(within(table).queryByText('النوع')).not.toBeInTheDocument();
    expect(within(table).queryByText('المقترض')).not.toBeInTheDocument();
  });

  it('جدول الملفات المكتبي مرن ضد تراكب رؤوس الأعمدة: table-auto + عرض أدنى + تمرير أفقي والتفاف عناوين الفلاتر', async () => {
    mockPage([makeDocument({ id: 1 })]);
    renderList();

    const table = await screen.findByRole('table');
    expect(table.className).not.toContain('table-fixed');
    expect(table.className).toContain('table-auto');
    expect(table.className).toContain('min-w-[940px]');
    expect(table.parentElement?.className).toContain('overflow-x-auto');

    const filterButtons = [
      'فلترة فرع الإدارة',
      'فلترة الحالة',
      'فلترة طالب التنفيذ',
      'فلترة فرع الجهة العامة',
      'فلترة الجهة العامة المنفذ عليها',
      'فلترة دائرة التنفيذ',
      'فلترة المحامي المختص',
    ];
    for (const name of filterButtons) {
      const button = within(table).getByRole('button', { name });
      expect(button.className).not.toContain('whitespace-nowrap');
      expect(button.className).toContain('min-w-0');
      const labelWrap = button.querySelector('span');
      expect(labelWrap?.className).toContain('whitespace-normal');
      expect(labelWrap?.className).toContain('break-words');
    }

    for (const header of within(table).getAllByRole('columnheader')) {
      expect(header.className).toContain('text-start');
      expect(header.className).not.toContain('whitespace-nowrap');
    }
  });

  it('يعرض اسم أول «طالب تنفيذ» (الاسم الثلاثي) في عمود طالب التنفيذ لملف وضع «منفذ عليه»', async () => {
    const page: PagedResult<DocumentResponse> = {
      page: 1,
      perPage: 20,
      totalCount: 1,
      totalPages: 1,
      items: [
        makeDocument({
          id: 9,
          generalEntitySide: 'executed',
          applicant: '',
          executionApplicants: [{ id: 1, name: 'سليم', father: 'حسن', family: 'علي' }],
          executedNaturalPersons: [{ name: 'محمود', father: 'علي', family: 'حسن' }],
        }),
      ],
    };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: page });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).getByText('سليم حسن علي')).toBeInTheDocument();
    expect(within(table).getByText('محمود علي حسن')).toBeInTheDocument();
  });

  it('يعرض الجهة العامة المتدخلة في عمود طالب التنفيذ والمنفذ عليه الأصلي في عمود المنفذ عليه', async () => {
    const page: PagedResult<DocumentResponse> = {
      page: 1,
      perPage: 20,
      totalCount: 1,
      totalPages: 1,
      items: [
        {
          ...makeDocument({
            id: 12,
            generalEntitySide: 'intervener',
            intervenerEntityName: 'وزارة العدل',
            applicant: '',
          }),
          intervenerExecutedName: 'سامر حسن علي',
        } as unknown as DocumentResponse,
      ],
    };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: page });

    renderList();

    const table = await screen.findByRole('table');
    // عمود «طالب التنفيذ» = الجهة العامة المتدخلة.
    expect(within(table).getByText('وزارة العدل')).toBeInTheDocument();
    // عمود «المنفذ عليه» = المنفذ عليه الأصلي (رابط التفاصيل).
    expect(within(table).getByText('سامر حسن علي')).toBeInTheDocument();
  });

  it('بطاقة الجوال: تعرض المتدخلة في السطر الفرعي والمنفذ عليه الأصلي في العنوان', async () => {
    stubMobile();
    const page: PagedResult<DocumentResponse> = {
      page: 1,
      perPage: 20,
      totalCount: 1,
      totalPages: 1,
      items: [
        {
          ...makeDocument({
            id: 13,
            generalEntitySide: 'intervener',
            intervenerEntityName: 'وزارة العدل',
            applicant: '',
          }),
          intervenerExecutedName: 'سامر حسن علي',
        } as unknown as DocumentResponse,
      ],
    };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: page });

    renderList();

    expect(await screen.findByText('سامر حسن علي')).toBeInTheDocument();
    expect(screen.getByText(/وزارة العدل/)).toBeInTheDocument();
  });

  it('يعرض «—» في عمود طالب التنفيذ لملف «منفذ عليه» بلا طالب تنفيذ ولا حقل applicant', async () => {
    const page: PagedResult<DocumentResponse> = {
      page: 1,
      perPage: 20,
      totalCount: 1,
      totalPages: 1,
      items: [
        makeDocument({
          id: 10,
          generalEntitySide: 'executed',
          applicant: '',
          executionApplicants: [],
          executedNaturalPersons: [{ name: 'محمود', father: 'علي', family: 'حسن' }],
        }),
      ],
    };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: page });

    renderList();

    const table = await screen.findByRole('table');
    const rows = within(table).getAllByRole('row');
    expect(rows[1].textContent).toContain('محمود علي حسن');
    expect(rows[1].textContent).not.toContain('سليم');
  });

  it('يعرض الحالة بأحد أشكالها الأربعة دون «بدون حالة»', async () => {
    const page: PagedResult<DocumentResponse> = {
      page: 1,
      perPage: 20,
      totalCount: 4,
      totalPages: 1,
      items: [
        makeDocument({ id: 1, isDraft: true, execStatus: '', documentType: 'تحت رفع - س' }),
        makeDocument({ id: 2, isDraft: false, execStatus: '', documentType: 'متداول - ص' }),
        makeDocument({ id: 3, isDraft: false, execStatus: 'منفذ بالتسوية', documentType: 'متداول - ق' }),
        makeDocument({ id: 4, isDraft: true, execStatus: 'تريث', documentType: 'تحت رفع - ر' }),
      ],
    };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: page });

    renderList();

    const table = await screen.findByRole('table');
    const tbody = within(table).getAllByRole('rowgroup').at(-1) as HTMLElement;
    expect(within(tbody).getByText('تحت رفع')).toBeInTheDocument();
    expect(within(tbody).getAllByText('متداول').length).toBeGreaterThan(0);
    expect(within(tbody).getByText('منفذ')).toBeInTheDocument();
    expect(within(tbody).getByText('تريث')).toBeInTheDocument();
    expect(within(tbody).queryByText('بدون حالة')).not.toBeInTheDocument();
  });

  it('يعرض شارة «محال الى البداية» لملفها في القائمة (سلّة مستقلة عن «منفذ»)', async () => {
    mockPage([
      makeDocument({ id: 6, isDraft: false, execStatus: 'محال الى البداية', documentType: 'متداول - ح' }),
    ]);

    renderList();

    const table = await screen.findByRole('table');
    const tbody = within(table).getAllByRole('rowgroup').at(-1) as HTMLElement;
    expect(within(tbody).getByText('محال الى البداية')).toBeInTheDocument();
  });

  it('يرسل فلتر «متداول» إلى الخلفية', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
    });

    renderList();
    const table = await screen.findByRole('table');
    await user.click(within(table).getByRole('button', { name: 'فلترة الحالة' }));
    const menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'متداول' }));

    const [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    expect(url).toContain('status=' + encodeURIComponent('متداول'));
  });

  it('يعرض اسم المنفذ عليه الثلاثي كرابط لصفحة التفاصيل', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 5 })] },
    });

    renderList();

    const link = await screen.findByRole('link', { name: 'أحمد خالد الخطيب' });
    expect(link).toHaveAttribute('href', '/documents/5');
  });

  it('يعرض رقم الملف مع نوعه مثل «99 حقوق»', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ fileNumber: '99', fileType: 'حقوق', isDraft: false })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).getByText('99 حقوق')).toBeInTheDocument();
  });

  it('يعرض رقم أساس السنة الحالية بدل رقم الملف عند وجوده: «1500 حقوق»', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [
          makeDocument({ fileNumber: '99', displayFileNumber: '1500', fileType: 'حقوق', isDraft: false }),
        ],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).getByText('1500 حقوق')).toBeInTheDocument();
    expect(within(table).queryByText('99 حقوق')).not.toBeInTheDocument();
  });

  it('يعرض رقم الملف فقط عند غياب النوع', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ fileNumber: '99', fileType: undefined, isDraft: false })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).getByText('99')).toBeInTheDocument();
  });

  it('يعرض أعمدة المحامي بالترتيب المعتمد: الحالة، طالب التنفيذ، الفرع، المنفذ عليه، دائرة التنفيذ، رقم الملف، الإجراءات', async () => {
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 1, applicantPublicEntities: [{ id: 1, name: 'المصرف', branch: 'فرع 1' }] })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    const cells = within(table).getAllByRole('cell');
    expect(cells[1].textContent).toBe('المدعي');
    expect(cells[2].textContent).toBe('فرع 1');
    expect(cells[3].textContent).toBe('أحمد خالد الخطيب');
    expect(cells[4].textContent).toBe('دمشق');
    expect(within(table).queryByRole('button', { name: 'فلترة الفرع' })).not.toBeInTheDocument();
    expect(within(table).queryByRole('button', { name: 'فلترة فرع الإدارة' })).not.toBeInTheDocument();
  });

  it('يعرض فراغًا في رقم الملف عندما يكون الملف تحت رفع', async () => {
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ fileNumber: undefined, fileYear: undefined, isDraft: true })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    const fileNumberCell = within(table).getAllByRole('cell')[5];
    expect(fileNumberCell.textContent).toBe('');
  });

  it('يعرض فلاتر الحالة وطالب التنفيذ ودائرة التنفيذ بجانب أعمدة الجدول على المكتبي ويُفلتر عند الاختيار', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');

    const applicantButton = within(table).getByRole('button', { name: 'فلترة طالب التنفيذ' });
    expect(applicantButton).toBeInTheDocument();
    await user.click(applicantButton);
    let menu = screen.getByRole('menu', { name: 'فلترة طالب التنفيذ' });
    await user.click(within(menu).getByRole('menuitem', { name: 'المدعي' }));
    let [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    expect(url).toContain('applicant=' + encodeURIComponent('المدعي'));

    const courtButton = within(table).getByRole('button', { name: 'فلترة دائرة التنفيذ' });
    expect(courtButton).toBeInTheDocument();
    await user.click(courtButton);
    menu = screen.getByRole('menu', { name: 'فلترة دائرة التنفيذ' });
    await user.click(within(menu).getByRole('menuitem', { name: 'دمشق' }));
    [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    expect(url).toContain('court=' + encodeURIComponent('دمشق'));

    const statusButton = within(table).getByRole('button', { name: 'فلترة الحالة' });
    expect(statusButton).toBeInTheDocument();
    await user.click(statusButton);
    menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'تريث' }));
    [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    expect(url).toContain('status=' + encodeURIComponent('تريث'));
  });

  it('يستبعد «منفذ» و«محال الى البداية» من فلتر الحالة (صفحتاهما مستقلتان)', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');
    const statusButton = within(table).getByRole('button', { name: 'فلترة الحالة' });
    await user.click(statusButton);

    const menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    expect(within(menu).queryByRole('menuitem', { name: 'منفذ' })).not.toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'محال الى البداية' })).not.toBeInTheDocument();
    for (const option of ['تريث', 'تحت رفع', 'متداول']) {
      expect(within(menu).getByRole('menuitem', { name: option })).toBeInTheDocument();
    }
  });

  it('يعقم حالة الجلسة غير المعتمدة («محال الى البداية») ويعاملها كأنه لا فلتر، ويقرّ المعتمدة', async () => {
    const mainListCall = () =>
      (vi.mocked(api.get).mock.calls.map((c) => c[0] as string).find((u) => u.startsWith('/documents/list?')) ?? '');

    // قيمة لم تعد خيارًا في الفلتر بعد نقل «محال الى البداية» لصفحتها: لا تُرسل للخلفية.
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: 'محال الى البداية',
        applicant: '',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
      }),
    );
    mockPage([makeDocument({ id: 1 })]);
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer', id: 1 } });

    const { unmount } = renderList();
    await screen.findByRole('table');
    expect(mainListCall()).not.toContain('status=');
    unmount();

    // وقيمة معتمدة («متداول») تُستعاد وتُرسل كما كانت.
    vi.clearAllMocks();
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: 'متداول',
        applicant: '',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
      }),
    );
    mockPage([makeDocument({ id: 1 })]);
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer', id: 1 } });

    renderList();
    await screen.findByRole('table');
    expect(mainListCall()).toContain('status=' + encodeURIComponent('متداول'));
  });

  it('الفلتر المطبَّق يظهر كشارة قابلة للإزالة حتى لو تعذّر تحميل خياراته', async () => {
    const user = userEvent.setup();
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: '',
        applicant: 'مستأجر قديم',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
      }),
    );
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            executedEntities: [],
            publicEntityBranches: [],
          },
        });
      }
      if (url.startsWith('/execution-circuits/')) return Promise.resolve({ data: [] });
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
      });
    });

    renderList();
    await screen.findByRole('table');

    // الشارة صريحة وتذكر الاسم المطبَّق…
    expect(screen.getByText(/طالب التنفيذ: مستأجر قديم/)).toBeInTheDocument();
    // …وقائمة العمود تعرض القيمة نفسها رغم غيابها عن الخيارات المحمَّلة.
    await user.click(within(screen.getByRole('table')).getByRole('button', { name: 'فلترة طالب التنفيذ' }));
    const menu = screen.getByRole('menu', { name: 'فلترة طالب التنفيذ' });
    expect(within(menu).getByRole('menuitem', { name: 'مستأجر قديم' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'إزالة فلتر طالب التنفيذ' }));

    await waitFor(() => {
      const listCalls = vi.mocked(api.get).mock.calls
        .map(([url]) => String(url))
        .filter((url) => url.startsWith('/documents/list'));
      const params = new URLSearchParams((listCalls.at(-1) ?? '').split('?')[1] ?? '');
      expect(params.get('applicant')).toBeNull();
    });
    expect(screen.queryByText(/طالب التنفيذ: مستأجر قديم/)).not.toBeInTheDocument();
  });

  it('منتقي الجوال يعرض قيمة فلتر مطبقة حتى لو غابت خياراتها ويسمح بإزالتها', async () => {
    stubMobile(true);
    const user = userEvent.setup();
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: '',
        applicant: 'مستأجر قديم',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
      }),
    );
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            executedEntities: [],
            publicEntityBranches: [],
          },
        });
      }
      if (url.startsWith('/execution-circuits/')) return Promise.resolve({ data: [] });
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
      });
    });

    renderList();

    const select = await screen.findByRole('combobox', { name: 'فلترة طالب التنفيذ' });
    expect(select).toHaveValue('مستأجر قديم');

    await user.selectOptions(select, '');

    await waitFor(() => {
      const listCalls = vi.mocked(api.get).mock.calls
        .map(([url]) => String(url))
        .filter((url) => url.startsWith('/documents/list'));
      const params = new URLSearchParams((listCalls.at(-1) ?? '').split('?')[1] ?? '');
      expect(params.get('applicant')).toBeNull();
    });
    expect(screen.queryByRole('combobox', { name: 'فلترة طالب التنفيذ' })).not.toBeInTheDocument();
  });

  it('يُلغي «عرض الكل» الفلتر النشط ويغلق قائمة العمود ويميز السهم بلون الفلتر النشط', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');
    const statusButton = within(table).getByRole('button', { name: 'فلترة الحالة' });

    await user.click(statusButton);
    let menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'متداول' }));
    let [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    expect(url).toContain('status=' + encodeURIComponent('متداول'));
    const activeButton = within(table).getByRole('button', { name: 'فلترة الحالة' });
    expect(activeButton.className).toContain('text-brand-900');
    expect(activeButton.className).toContain('font-bold');
    expect(activeButton.querySelector('svg')?.getAttribute('class')).toContain('text-danger-600');

    await user.click(within(table).getByRole('button', { name: 'فلترة الحالة' }));
    menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'كل الحالات' }));
    [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    expect(url).not.toContain('status=');
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();
    const clearedButton = within(table).getByRole('button', { name: 'فلترة الحالة' });
    expect(clearedButton.className).toContain('text-brand-900');
    expect(clearedButton.className).toContain('font-bold');
    expect(clearedButton.querySelector('svg')?.getAttribute('class')).toContain('text-gray-400');
  });

  it('يغلق قائمة فلتر العمود بمفتاح Escape دون تطبيق التغيير', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'فلترة الحالة' }));
    expect(screen.getByRole('menu', { name: 'فلترة الحالة' })).toBeInTheDocument();
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();
    const [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    expect(url).not.toContain('status=');
  });

  it('يغلق قائمة فلتر العمود عند النقر خارجها دون تطبيق التغيير', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'فلترة الحالة' }));
    expect(screen.getByRole('menu', { name: 'فلترة الحالة' })).toBeInTheDocument();
    await user.click(screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' }));
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();
    const [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    expect(url).not.toContain('status=');
  });

  it('لا يعرض فلاتر طالب التنفيذ ودائرة التنفيذ في شريط الفلترة على المكتبي (موجودة في رؤوس الأعمدة)', async () => {
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    await screen.findByRole('table');

    const searchInput = screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' });
    // البحث داخل حاوية `min-w-0` داخل شريط الفلترة؛ نصل إلى الشريط نفسه لا للحاوية.
    const topBar = searchInput.parentElement?.parentElement;
    expect(topBar).not.toBeNull();
    expect(within(topBar as HTMLElement).queryByRole('combobox', { name: 'فلترة طالب التنفيذ' })).not.toBeInTheDocument();
    expect(within(topBar as HTMLElement).queryByRole('combobox', { name: 'فلترة دائرة التنفيذ' })).not.toBeInTheDocument();
  });

  it('يعرض فلاتر طالب التنفيذ ودائرة التنفيذ في شريط الفلترة على الجوال', async () => {
    stubMobile(true);
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    await screen.findByRole('link', { name: 'أحمد خالد الخطيب' });

    expect(screen.getByRole('combobox', { name: 'فلترة طالب التنفيذ' })).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'فلترة دائرة التنفيذ' })).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'فلترة الحالة' })).toBeInTheDocument();
  });

  it('يعرض آخر إجراء وتاريخه في عمود الإجراءات والملاحظات', async () => {
    useAuthMock.mockReturnValue({ hasFullAccess: true, isHead: false });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [
          makeDocument({
            executionActions: [
              { id: 2, type: 'action', text: 'الإجراء الأحدث', actionDate: '2/8/2026', createdByName: 'محامي', createdAt: '2026-08-02', version: 0 },
              { id: 1, type: 'action', text: 'إجراء أقدم', actionDate: '1/8/2026', createdByName: 'محامي', createdAt: '2026-08-01', version: 0 },
            ],
          }),
        ],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).getByText('الإجراءات والملاحظات')).toBeInTheDocument();
    expect(within(table).getByText('الإجراء الأحدث')).toBeInTheDocument();
    expect(within(table).getByText('2/8/2026')).toBeInTheDocument();
    expect(within(table).queryByText('الإجراء الأقدم')).not.toBeInTheDocument();
  });

  it('يفتح نافذة الإجراءات والملاحظات عند النقر على العمود', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ hasFullAccess: true, isHead: false });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 5, executionActions: [] })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    await user.click(within(table).getAllByText('لا توجد إجراءات أو ملاحظات')[0]);

    expect((await screen.findAllByText('الإجراءات والملاحظات')).length).toBeGreaterThan(0);
    expect(api.get).toHaveBeenCalledWith('/documents/5/actions', expect.anything());
  });

  it('يعرض بطاقات على شاشة الموبايل بدلاً من الجدول', async () => {
    stubMobile(true);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 5 })],
      },
    });

    renderList();

    expect(await screen.findByRole('link', { name: 'أحمد خالد الخطيب' })).toHaveAttribute(
      'href',
      '/documents/5',
    );
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.getByText(/99 حقوق/)).toBeInTheDocument();
  });

  it('يعرض شارة الاستئناف بجانب شارة الحالة ورقم/نوع الملف في الجهة المقابلة', async () => {
    stubMobile(true);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 5, hasAppeals: true, matchedAppealId: 42 })],
      },
    });

    renderList();

    expect(
      await screen.findByRole('link', { name: /فتح تفاصيل استئناف الملف/ }),
    ).toHaveAttribute('href', '/appeals/42');
    expect(screen.getByText('99 حقوق')).toBeInTheDocument();
    expect(screen.queryByText(/رقم الملف:/)).not.toBeInTheDocument();
  });

  it('يعرض بطاقة الموبايل للمحامي بصيغة «طالب التنفيذ · فرع الجهة العامة · دائرة التنفيذ»', async () => {
    stubMobile(true);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 5, applicantPublicEntities: [{ id: 1, name: 'المصرف', branch: 'فرع المزة' }] })],
      },
    });

    renderList();

    expect(await screen.findByRole('link', { name: 'أحمد خالد الخطيب' })).toBeInTheDocument();
    expect(screen.getByText(/المدعي · فرع المزة · دمشق/)).toBeInTheDocument();
  });

  it('يعرض «لا توجد نتائج» كبطاقة عند عدم وجود ملفات على الموبايل', async () => {
    stubMobile(true);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
    });

    renderList();

    expect(await screen.findByText('لا توجد نتائج')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('يعرض زر «ادخال ملف جديد» للمحامي فقط', async () => {
    useAuthMock.mockReturnValue({
      hasFullAccess: false,
      isHead: false,
      user: { role: 'lawyer' },
    });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
    });

    renderList();

    expect(await screen.findByRole('link', { name: /ادخال ملف جديد/ })).toHaveAttribute(
      'href',
      '/documents/new',
    );
  });

  it('يخفي زر «ادخال ملف جديد» عن المدير والمشرف ورئيس القسم', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
    });

    renderList();

    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /ادخال ملف جديد/ })).not.toBeInTheDocument();
  });

  it('يعرض عمودي «المحامي المختص» و«فرع الإدارة» للمدير بقيمتيهما', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 1, lawyer: 'المحامي سامر', administrativeBranchName: 'الفرع الرئيسي - دمشق' })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).getByText('المحامي المختص')).toBeInTheDocument();
    expect(within(table).getByText('فرع الإدارة')).toBeInTheDocument();
    expect(within(table).getByText('المحامي سامر')).toBeInTheDocument();
    expect(within(table).getByText('الفرع الرئيسي - دمشق')).toBeInTheDocument();
  });

  it('يعرض عمود «المحامي المختص» لرئيس القسم دون «فرع الإدارة»', async () => {
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: true, user: { role: 'head' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 1, lawyer: 'المحامي سامر', administrativeBranchName: 'الفرع الرئيسي - دمشق' })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).getByText('المحامي المختص')).toBeInTheDocument();
    expect(within(table).getByText('المحامي سامر')).toBeInTheDocument();
    expect(within(table).queryByText('فرع الإدارة')).not.toBeInTheDocument();
  });

  it('يخفي عمودي «فرع الإدارة» و«المحامي المختص» عن المحامي', async () => {
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1 })] },
    });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).queryByText('فرع الإدارة')).not.toBeInTheDocument();
    expect(within(table).queryByText('المحامي المختص')).not.toBeInTheDocument();
  });

  it('يُفلتر باسم المحامي عند الاختيار من عمود «المحامي المختص»', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'فلترة المحامي المختص' }));
    const menu = screen.getByRole('menu', { name: 'فلترة المحامي المختص' });
    await user.click(within(menu).getByRole('menuitem', { name: 'المحامي سامر' }));

    const [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    const params = new URLSearchParams(url.split('?')[1] ?? '');
    expect(params.get('lawyer')).toBe('المحامي سامر');
  });

  it('يعرض فلتر المحامي المختص في شريط الفلترة على الجوال لرئيس القسم والمدير', async () => {
    stubMobile(true);
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    await screen.findByRole('link', { name: 'أحمد خالد الخطيب' });

    expect(screen.getByRole('combobox', { name: 'فلترة المحامي المختص' })).toBeInTheDocument();
  });

  it('يعرض فرع الإدارة والمحامي المختص في بطاقة الموبايل للمدير', async () => {
    stubMobile(true);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 5, lawyer: 'المحامي سامر', administrativeBranchName: 'فرع الرقة' })],
      },
    });

    renderList();

    expect(await screen.findByRole('link', { name: 'أحمد خالد الخطيب' })).toBeInTheDocument();
    expect(screen.getByText(/المحامي المختص: المحامي سامر/)).toBeInTheDocument();
    expect(screen.getByText(/فرع الإدارة: فرع الرقة/)).toBeInTheDocument();
  });

  it('يُفلتر بفرع الإدارة عند الاختيار من عمود «فرع الإدارة» للمدير', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'فلترة فرع الإدارة' }));
    const menu = screen.getByRole('menu', { name: 'فلترة فرع الإدارة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'الفرع الرئيسي - دمشق' }));

    const [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    const params = new URLSearchParams(url.split('?')[1] ?? '');
    expect(params.get('administrativeBranch')).toBe('الفرع الرئيسي - دمشق');
  });

  it('يُفلتر بالجهة العامة المنفذ عليها عند الاختيار من عمود «المنفذ عليه»', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            branches: [],
            executedEntities: ['المصرف العقاري'],
          },
        });
      }
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1 })] },
      });
    });

    renderList();
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'فلترة الجهة العامة المنفذ عليها' }));
    const menu = screen.getByRole('menu', { name: 'فلترة الجهة العامة المنفذ عليها' });
    await user.click(within(menu).getByRole('menuitem', { name: 'المصرف العقاري' }));

    const [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    const params = new URLSearchParams(url.split('?')[1] ?? '');
    expect(params.get('executedEntity')).toBe('المصرف العقاري');
  });

  it('يعرض فلتر الجهة العامة المنفذ عليها في شريط الفلاتر على الموبايل', async () => {
    stubMobile(true);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            branches: [],
            executedEntities: ['المصرف التجاري'],
          },
        });
      }
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1 })] },
      });
    });

    renderList();

    const select = await screen.findByRole('combobox', { name: 'فلترة الجهة العامة المنفذ عليها' });
    expect(select).toBeInTheDocument();
  });

  it('يُفلتر بصفة «مرمم» ويرسل generalEntitySide=restoration', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            branches: [],
            executedEntities: [],
            publicEntityBranches: [],
          },
        });
      }
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1 })] },
      });
    });

    renderList();

    const select = await screen.findByRole('combobox', { name: 'فلترة الملفات' });
    await user.selectOptions(select, 'مرمم');

    await waitFor(() => {
      const [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
      const params = new URLSearchParams(url.split('?')[1] ?? '');
      expect(params.get('generalEntitySide')).toBe('restoration');
    });
  });

  it('يُفلتر «حجوز احتياطية» ويرسل contractTypeSelector=احتياطي في القائمة والخيارات والتصدير', async () => {
    const user = userEvent.setup();
    mockPageWithExport([makeDocument({ id: 1, contractTypeSelector: 'احتياطي', precautionaryType: 'عادي' })]);
    renderList();

    const select = await screen.findByRole('combobox', { name: 'فلترة الملفات' });
    const options = Array.from((select as HTMLSelectElement).options).map((o) => o.textContent);
    expect(options).toEqual(['كل الملفات', 'مرمم', 'حجوز احتياطية']);

    await user.selectOptions(select, 'حجوز احتياطية');
    await waitFor(() => {
      const listCalls = vi.mocked(api.get).mock.calls
        .map(([url]) => String(url))
        .filter((url) => url.startsWith('/documents/list'));
      const params = new URLSearchParams(listCalls.at(-1)!.split('?')[1] ?? '');
      expect(params.get('contractTypeSelector')).toBe('احتياطي');
      expect(params.get('generalEntitySide')).toBeNull();
    });

    URL.createObjectURL = vi.fn(() => 'blob:fake');
    URL.revokeObjectURL = vi.fn();
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    await user.click(within(screen.getByRole('menu', { name: 'المزيد' })).getByRole('menuitem', { name: 'تصدير إكسل' }));
    expect(api.get).toHaveBeenCalledWith(
      '/documents/export',
      expect.objectContaining({
        params: expect.objectContaining({ contractTypeSelector: 'احتياطي' }),
        responseType: 'blob',
      }),
    );
  });

  it('رابط «الحجوز الاحتياطية» موجود في قائمة «المزيد»', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);
    renderList();
    await screen.findByRole('table');
    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    const link = within(screen.getByRole('menu', { name: 'المزيد' }))
      .getByRole('menuitem', { name: 'الحجوز الاحتياطية' });
    expect(link).toHaveAttribute('href', '/documents/precautionary');
  });

  it('يعقّم فلتر الصفة المستعاد من الجلسة: البائد يُهمل وrestoration يُرسل', async () => {
    const position = {
      query: '', status: '', applicant: '', court: '', lawyer: '',
      administrativeBranch: '', executedEntity: '', publicEntityBranch: '', page: 1,
    };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            branches: [],
            executedEntities: [],
            publicEntityBranches: [],
          },
        });
      }
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 0, totalPages: 1, items: [] },
      });
    });

    const sideParamOfLastListCall = () => {
      const calls = vi.mocked(api.get).mock.calls.filter(([url]) =>
        String(url).startsWith('/documents/list'),
      );
      const url = String(calls.at(-1)?.[0] ?? '');
      return new URLSearchParams(url.split('?')[1] ?? '').get('generalEntitySide');
    };

    sessionStorage.setItem('documentsListPosition', JSON.stringify({ ...position, side: 'bogus' }));
    const first = renderList();
    await waitFor(() => expect(sideParamOfLastListCall()).toBeNull());
    first.unmount();

    sessionStorage.setItem('documentsListPosition', JSON.stringify({ ...position, side: 'restoration' }));
    renderList();
    await waitFor(() => expect(sideParamOfLastListCall()).toBe('restoration'));
  });

  it('يعرض شارة «مرمم» في صف ملف «طالبة ترميم» فقط', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            branches: [],
            executedEntities: [],
            publicEntityBranches: [],
          },
        });
      }
      return Promise.resolve({
        data: {
          page: 1,
          perPage: 20,
          totalCount: 2,
          totalPages: 1,
          items: [
            makeDocument({ id: 1, generalEntitySide: 'restoration' }),
            makeDocument({ id: 2, generalEntitySide: 'applicant' }),
          ],
        },
      });
    });

    renderList();

    const table = await screen.findByRole('table');
    expect(within(table).getByText('مرمم')).toBeInTheDocument();
    expect(within(table).getAllByText('مرمم')).toHaveLength(1);
  });

  it('يُفلتر بفرع الجهة العامة عند الاختيار من عمود «فرع الجهة العامة»', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            branches: [],
            executedEntities: ['المصرف العقاري'],
            publicEntityBranches: ['فرع المزة'],
          },
        });
      }
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1 })] },
      });
    });

    renderList();
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'فلترة فرع الجهة العامة' }));
    const menu = screen.getByRole('menu', { name: 'فلترة فرع الجهة العامة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'فرع المزة' }));

    const [url] = vi.mocked(api.get).mock.calls.at(-1) as [string];
    const params = new URLSearchParams(url.split('?')[1] ?? '');
    expect(params.get('publicEntityBranch')).toBe('فرع المزة');
  });

  it('يعرض فلتر فرع الجهة العامة في شريط الفلاتر على الموبايل', async () => {
    stubMobile(true);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            branches: [],
            executedEntities: [],
            publicEntityBranches: ['فرع حلب'],
          },
        });
      }
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1 })] },
      });
    });

    renderList();

    const select = await screen.findByRole('combobox', { name: 'فلترة فرع الجهة العامة' });
    expect(select).toBeInTheDocument();
  });

  it('يعرض عمود «فرع الجهة العامة» للمحامي ويخفي عمود وفلتر «فرع الإدارة» عنه', async () => {
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer' } });
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');

    expect(within(table).getByRole('button', { name: 'فلترة فرع الجهة العامة' })).toBeInTheDocument();
    expect(within(table).queryByText('فرع الإدارة')).not.toBeInTheDocument();
    expect(within(table).queryByRole('button', { name: 'فلترة فرع الإدارة' })).not.toBeInTheDocument();
  });

  it('يعرض زر «تصدير إكسل» للمدير وينزّل الملف بفلاتر الحالية', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ hasFullAccess: true, isHead: false, user: { role: 'manager' } });
    mockPageWithExport([makeDocument({ id: 1 })]);

    URL.createObjectURL = vi.fn(() => 'blob:fake');
    URL.revokeObjectURL = vi.fn();
    const clickSpy = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});

    renderList();
    const table = await screen.findByRole('table');

    const statusButton = within(table).getByRole('button', { name: 'فلترة الحالة' });
    await user.click(statusButton);
    const menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'متداول' }));

    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    const moreMenu = screen.getByRole('menu', { name: 'المزيد' });
    const exportItem = within(moreMenu).getByRole('menuitem', { name: 'تصدير إكسل' });
    expect(exportItem).toBeEnabled();
    expect(screen.queryByText('طبّق فلترًا واحدًا على الأقل قبل التصدير')).not.toBeInTheDocument();
    await user.click(exportItem);

    expectExportRequestedWithStatus();

    clickSpy.mockRestore();
    vi.unstubAllGlobals();
  });

  it('يعرض رسالة ولا يرسل طلب تصدير عند النقر دون تطبيق أي فلتر', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    await screen.findByRole('table');

    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    const exportItem = within(screen.getByRole('menu', { name: 'المزيد' })).getByRole('menuitem', {
      name: 'تصدير إكسل',
    });
    expect(exportItem).toBeEnabled();

    await user.click(exportItem);

    expect(screen.getByRole('alert')).toHaveTextContent('طبّق فلترًا واحدًا على الأقل قبل التصدير');
    expect(api.get).not.toHaveBeenCalledWith('/documents/export', expect.anything());
  });

  it('يُصدر بعد تطبيق فلتر ويعيد الرسالة بعد إلغائه', async () => {
    const user = userEvent.setup();
    mockPageWithExport([makeDocument({ id: 1 })]);

    URL.createObjectURL = vi.fn(() => 'blob:fake');
    URL.revokeObjectURL = vi.fn();
    const clickSpy = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});

    renderList();
    const table = await screen.findByRole('table');

    const statusButton = within(table).getByRole('button', { name: 'فلترة الحالة' });
    await user.click(statusButton);
    let menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'متداول' }));

    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    await user.click(
      within(screen.getByRole('menu', { name: 'المزيد' })).getByRole('menuitem', { name: 'تصدير إكسل' }),
    );

    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expectExportRequestedWithStatus();

    await user.click(within(table).getByRole('button', { name: 'فلترة الحالة' }));
    menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'كل الحالات' }));

    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    await user.click(
      within(screen.getByRole('menu', { name: 'المزيد' })).getByRole('menuitem', { name: 'تصدير إكسل' }),
    );

    expect(screen.getByRole('alert')).toHaveTextContent('طبّق فلترًا واحدًا على الأقل قبل التصدير');
    const exportCalls = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.filter(
      (call: unknown[]) => call[0] === '/documents/export',
    );
    expect(exportCalls).toHaveLength(1);

    clickSpy.mockRestore();
    vi.unstubAllGlobals();
  });

  it('يعرض الرسالة على الجوال عند النقر دون فلتر ويُصدر بعد اختيار فلتر الحالة', async () => {
    const user = userEvent.setup();
    stubMobile(true);
    mockPageWithExport([makeDocument({ id: 1 })]);

    renderList();
    await screen.findByRole('combobox', { name: 'فلترة الحالة' });

    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    await user.click(
      within(screen.getByRole('menu', { name: 'المزيد' })).getByRole('menuitem', { name: 'تصدير إكسل' }),
    );

    expect(screen.getByRole('alert')).toHaveTextContent('طبّق فلترًا واحدًا على الأقل قبل التصدير');
    expect(api.get).not.toHaveBeenCalledWith('/documents/export', expect.anything());

    await user.selectOptions(screen.getByRole('combobox', { name: 'فلترة الحالة' }), 'متداول');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    await user.click(
      within(screen.getByRole('menu', { name: 'المزيد' })).getByRole('menuitem', { name: 'تصدير إكسل' }),
    );

    expectExportRequestedWithStatus();

    vi.unstubAllGlobals();
  });

  it('يعرض زر «الملفات المحذوفة» للمحامي ورئيس القسم والمشرف والمدير (`BQ-001`)', async () => {
    const user = userEvent.setup();
    mockPage([]);

    // `BQ-001` (`RF-004`): المدير يرى المحذوفات كالمشرف (كان مستبعدًا).
    const roles = ['lawyer', 'head', 'admin', 'manager'];
    for (const role of roles) {
      useAuthMock.mockReturnValue({
        hasFullAccess: role === 'admin' || role === 'manager',
        isHead: role === 'head',
        user: { role },
      });
      const { unmount } = renderList();
      await screen.findByRole('table');
      await user.click(screen.getByRole('button', { name: 'المزيد' }));
      const moreMenu = screen.getByRole('menu', { name: 'المزيد' });
      expect(within(moreMenu).getByRole('menuitem', { name: 'الملفات المحذوفة' })).toHaveAttribute(
        'href',
        '/documents/deleted',
      );
      unmount();
    }
  });

  it('يعرض زر «تدوير أرقام الأساس» للمحامي فقط', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer' } });
    mockPage([]);

    renderList();
    await screen.findByRole('table');
    await user.click(screen.getByRole('button', { name: 'المزيد' }));

    expect(
      within(screen.getByRole('menu', { name: 'المزيد' })).getByRole('menuitem', {
        name: 'تدوير أرقام الأساس',
      }),
    ).toHaveAttribute('href', '/documents/rotate');
  });

  it('يخفي زر «تدوير أرقام الأساس» عن المدير ورئيس القسم والمشرف', async () => {
    const user = userEvent.setup();
    mockPage([]);

    const roles = ['manager', 'head', 'admin'];
    for (const role of roles) {
      useAuthMock.mockReturnValue({
        hasFullAccess: role !== 'head',
        isHead: role === 'head',
        user: { role },
      });
      const { unmount } = renderList();
      await screen.findByRole('table');
      await user.click(screen.getByRole('button', { name: 'المزيد' }));
      expect(
        within(screen.getByRole('menu', { name: 'المزيد' })).queryByRole('menuitem', {
          name: 'تدوير أرقام الأساس',
        }),
      ).not.toBeInTheDocument();
      unmount();
    }
  });

  it('يعرض زر «المزيد» ويجمع الإجراءات الأربعة للمحامي في قائمة منسدلة ويغلقها بمفتاح Escape', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer' } });
    mockPage([]);

    renderList();
    await screen.findByRole('table');

    const moreBtn = screen.getByRole('button', { name: 'المزيد' });
    expect(screen.queryByRole('menu', { name: 'المزيد' })).not.toBeInTheDocument();

    await user.click(moreBtn);
    const menu = screen.getByRole('menu', { name: 'المزيد' });
    expect(within(menu).getByRole('menuitem', { name: 'الملفات المحذوفة' })).toHaveAttribute(
      'href',
      '/documents/deleted',
    );
    expect(within(menu).getByRole('menuitem', { name: 'الملفات المشطوبة' })).toHaveAttribute(
      'href',
      '/documents/struck-off',
    );
    expect(within(menu).getByRole('menuitem', { name: 'الملفات المحالة الى البداية' })).toHaveAttribute(
      'href',
      '/documents/referred-to-start',
    );
    expect(within(menu).getByRole('menuitem', { name: 'تدوير أرقام الأساس' })).toHaveAttribute(
      'href',
      '/documents/rotate',
    );
    expect(within(menu).getByRole('menuitem', { name: 'تصدير إكسل' })).toBeInTheDocument();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('menu', { name: 'المزيد' })).not.toBeInTheDocument();
  });

  it('يغلق قائمة «المزيد» عند النقر خارجها دون تنفيذ أي إجراء', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ hasFullAccess: false, isHead: false, user: { role: 'lawyer' } });
    mockPage([]);

    renderList();
    await screen.findByRole('table');

    await user.click(screen.getByRole('button', { name: 'المزيد' }));
    expect(screen.getByRole('menu', { name: 'المزيد' })).toBeInTheDocument();

    await user.click(screen.getByText('الملفات التنفيذية'));
    expect(screen.queryByRole('menu', { name: 'المزيد' })).not.toBeInTheDocument();
    expect(api.get).not.toHaveBeenCalledWith('/documents/export', expect.anything());
  });

  it('يعرض رقم الملف بالأحمر في الجدول عندما يحتاج الملف التدوير', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 9, needsRotation: true })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    const fileNumber = within(table).getByText('99 حقوق');
    expect(fileNumber.className).toContain('text-danger-600');
    expect(fileNumber.className).toContain('font-bold');
  });

  it('يعرض رقم الملف بالأحمر في بطاقة الموبايل عندما يحتاج الملف التدوير', async () => {
    stubMobile(true);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 9, needsRotation: true })],
      },
    });

    renderList();

    const fileNumber = await screen.findByText('99 حقوق');
    expect(fileNumber.className).toContain('text-danger-600');
    expect(fileNumber.className).toContain('font-bold');
  });

  it('لا يلوّن رقم الملف بالأحمر عندما لا يحتاج الملف التدوير', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: {
        page: 1,
        perPage: 20,
        totalCount: 1,
        totalPages: 1,
        items: [makeDocument({ id: 9, needsRotation: false })],
      },
    });

    renderList();

    const table = await screen.findByRole('table');
    const fileNumber = within(table).getByText('99 حقوق');
    expect(fileNumber.className).not.toContain('text-danger-600');
  });

  it('يستعيد موضع القائمة المحفوظ (بحث وسلسلة مؤشرات) عند العودة من صفحة ملف', async () => {
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: 'محمود',
        status: 'منفذ',
        applicant: '',
        court: 'دمشق',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
        cursors: ['cursor-p2'],
      }),
    );
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (String(url).includes('cursor=cursor-p2')) {
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: null,
            items: [makeDocument({ id: 2 })],
          },
        });
      }
      return Promise.resolve({
        data: {
          page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: 'cursor-p2',
          items: [makeDocument({ id: 1 })],
        },
      });
    });

    renderList();
    await waitFor(() => expect(
      get.mock.calls.some(([url]) => String(url).includes('cursor=cursor-p2')),
    ).toBe(true));
    // الاستعادة تنتظر استقرار البحث المؤجّل: طلب المؤشر يحمل `q` المحفوظ.
    const cursorCall = get.mock.calls.map(([url]) => String(url)).find((url) => url.includes('cursor=cursor-p2'));
    expect(cursorCall).toContain('q=');
    expect(screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' })).toHaveValue('محمود');
  });

  it('«تحميل المزيد» بعد استعادة الموضع يبدأ من الصفحات المستعادة ولا يفقدها', async () => {
    const user = userEvent.setup();
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: '',
        applicant: '',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
        cursors: ['cursor-p2'],
      }),
    );
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (String(url).includes('cursor=cursor-p3')) {
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: null,
            items: [makeDocument({ id: 3, fileNumber: '101' })],
          },
        });
      }
      if (String(url).includes('cursor=cursor-p2')) {
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: 'cursor-p3',
            items: [makeDocument({ id: 2, fileNumber: '100' })],
          },
        });
      }
      return Promise.resolve({
        data: {
          page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: 'cursor-p2',
          items: [makeDocument({ id: 1, fileNumber: '99' })],
        },
      });
    });

    renderList();
    // الاستعادة جلبت الصفحة الثانية فعلًا.
    expect(await screen.findByText('100 حقوق')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'تحميل المزيد' }));

    expect(await screen.findByText('101 حقوق')).toBeInTheDocument();
    // الصفحة الأولى والمستعادة باقيتان بلا فقد أو تكرار.
    expect(screen.getByText('99 حقوق')).toBeInTheDocument();
    expect(screen.getAllByText('100 حقوق')).toHaveLength(1);
    expect(screen.queryByRole('button', { name: 'تحميل المزيد' })).not.toBeInTheDocument();
  });

  it('إعادة التركيب بعد تغيّر مؤشر الصفحة الأولى لا تعرض صفحات استعادة مخزَّنة', async () => {
    const queryClient = createTestQueryClient();
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: '',
        applicant: '',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
        cursors: ['cursor-p2'],
      }),
    );
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    let phase: 'first' | 'changed' = 'first';
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (String(url).includes('cursor=cursor-p2')) {
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: null,
            items: [makeDocument({ id: 2, fileNumber: '100' })],
          },
        });
      }
      return Promise.resolve({
        data: phase === 'first'
          ? {
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: 'cursor-p2',
            items: [makeDocument({ id: 1, fileNumber: '99' })],
          }
          : {
            // القائمة تغيّرت (عنصر انتقل للصفحة الأولى) ومؤشرها الأول تغيّر أيضًا.
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: 'cursor-new',
            items: [makeDocument({ id: 1, fileNumber: '99' }), makeDocument({ id: 2, fileNumber: '100' })],
          },
      });
    });

    const first = renderList(queryClient);
    expect(await screen.findByText('100 حقوق')).toBeInTheDocument();
    first.unmount();

    phase = 'changed';
    renderList(queryClient);
    expect(await screen.findByText('99 حقوق')).toBeInTheDocument();
    // الصفحة الأولى الجديدة فيها عنصران من أصل 3؛ لا تُضاف الصفحة المخزَّنة [100].
    await waitFor(() => expect(screen.getByText(/عرض 2 من 3 نتيجة/)).toBeInTheDocument());
    expect(screen.getAllByText('100 حقوق')).toHaveLength(1);
  });

  it('إعادة التركيب بمؤشر أول نفسه تُخفي الصفحات المخزَّنة حتى ينتهي جلب الاستعادة', async () => {
    const queryClient = createTestQueryClient();
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: '',
        applicant: '',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
        cursors: ['cursor-p2'],
      }),
    );
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    let phase: 'first' | 'changed' = 'first';
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (String(url).includes('cursor=cursor-p2')) {
        // في التركيب الثاني يبقى جلب الاستعادة معلّقًا: المخزَّن القديم يجب ألا يُعرض.
        if (phase === 'changed') return new Promise(() => {});
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: null,
            items: [makeDocument({ id: 2, fileNumber: '100' })],
          },
        });
      }
      return Promise.resolve({
        data: phase === 'first'
          ? {
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: 'cursor-p2',
            items: [makeDocument({ id: 1, fileNumber: '99' })],
          }
          : {
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: 'cursor-p2',
            items: [makeDocument({ id: 1, fileNumber: '99' }), makeDocument({ id: 2, fileNumber: '100' })],
          },
      });
    });

    const first = renderList(queryClient);
    expect(await screen.findByText('100 حقوق')).toBeInTheDocument();
    first.unmount();

    phase = 'changed';
    renderList(queryClient);
    expect(await screen.findByText('99 حقوق')).toBeInTheDocument();
    // المخزَّن [100] ما زال معلّقًا في التركيب الجديد؛ يجب ألا يُحسب ضمن المعروض.
    await waitFor(() => expect(screen.getByText(/عرض 2 من 3 نتيجة/)).toBeInTheDocument());
    expect(screen.getAllByText('100 حقوق')).toHaveLength(1);
  });

  it('إعادة التركيب تجلب سلسلة الاستعادة من جديد وتعرض الصفحة المحدَّثة', async () => {
    const queryClient = createTestQueryClient();
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: '',
        applicant: '',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
        cursors: ['cursor-p2'],
      }),
    );
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    let phase: 'first' | 'changed' = 'first';
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (String(url).includes('cursor=cursor-p2')) {
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: null,
            items: [makeDocument({
              id: phase === 'first' ? 2 : 3,
              fileNumber: phase === 'first' ? '100' : '101',
            })],
          },
        });
      }
      return Promise.resolve({
        data: {
          page: 1, perPage: 20, totalCount: 3, totalPages: 1, nextCursor: 'cursor-p2',
          items: [makeDocument({ id: 1, fileNumber: '99' })],
        },
      });
    });

    const first = renderList(queryClient);
    expect(await screen.findByText('100 حقوق')).toBeInTheDocument();
    first.unmount();

    phase = 'changed';
    renderList(queryClient);
    // الاستعادة أُعيد جلبها في التركيب الجديد (لا الاعتماد على مخزَّن قديم).
    expect(await screen.findByText('101 حقوق')).toBeInTheDocument();
    expect(screen.queryByText('100 حقوق')).not.toBeInTheDocument();
    await waitFor(() => expect(screen.getByText(/عرض 2 من 3 نتيجة/)).toBeInTheDocument());
  });

  it('استعادة الموضع تُحفظ مع سلسلة المؤشرات المستعادة عند فتح ملف', async () => {
    const user = userEvent.setup();
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({
        query: '',
        status: '',
        applicant: '',
        court: '',
        lawyer: '',
        administrativeBranch: '',
        executedEntity: '',
        publicEntityBranch: '',
        page: 1,
        cursors: ['cursor-p2'],
        // علامة زائدة تُثبت أن الحفظ التلقائي أعاد كتابة الموضع فعلًا.
        marker: 'stale',
      }),
    );
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (String(url).includes('cursor=cursor-p2')) {
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: null,
            items: [makeDocument({ id: 2, fileNumber: '100' })],
          },
        });
      }
      return Promise.resolve({
        data: {
          page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: 'cursor-p2',
          items: [makeDocument({ id: 1, fileNumber: '99' })],
        },
      });
    });

    renderList();
    expect(await screen.findByText('100 حقوق')).toBeInTheDocument();
    // الحفظ التلقائي بعد الاستعادة يحتفظ بالسلسلة المستعادة (لا يكتب موضعًا بلا مؤشرات).
    await waitFor(() => {
      expect(
        JSON.parse(sessionStorage.getItem('documentsListPosition') ?? '{}'),
      ).not.toHaveProperty('marker');
    });
    expect(
      JSON.parse(sessionStorage.getItem('documentsListPosition') ?? '{}').cursors,
    ).toEqual(['cursor-p2']);

    const links = await screen.findAllByRole('link', { name: 'أحمد خالد الخطيب' });
    await user.click(links[0]);

    const saved = JSON.parse(sessionStorage.getItem('documentsListPosition') ?? '{}');
    expect(saved.cursors).toEqual(['cursor-p2']);
  });

  it('لا يستعيد سلسلة المؤشرات قبل استقرار البحث المؤجّل بعد تغييره (q الصحيح فقط)', async () => {
    vi.useFakeTimers();
    try {
      sessionStorage.setItem(
        'documentsListPosition',
        JSON.stringify({
          query: 'محمود',
          status: '',
          applicant: '',
          court: '',
          lawyer: '',
          administrativeBranch: '',
          executedEntity: '',
          publicEntityBranch: '',
          page: 1,
          cursors: ['cursor-p2'],
        }),
      );
      const get = api.get as unknown as ReturnType<typeof vi.fn>;
      const releaseOtherRef: { current: ((value: unknown) => void) | null } = { current: null };
      const otherPending = new Promise((resolve) => { releaseOtherRef.current = resolve; });
      get.mockImplementation((url: string) => {
        if (url.startsWith('/documents/filter-options')) {
          return Promise.resolve({
            data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
          });
        }
        if (String(url).includes('cursor=cursor-p2')) {
          return Promise.resolve({
            data: {
              page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: null,
              items: [makeDocument({ id: 2 })],
            },
          });
        }
        if (String(url).includes(`q=${encodeURIComponent('سامر')}`)) return otherPending;
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: 'cursor-p2',
            items: [makeDocument({ id: 1 })],
          },
        });
      });
      const listCalls = () => get.mock.calls.map(([url]) => String(url));

      renderList();
      const search = screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' });
      // البحث يتغيّر قبل أن تستقر صفحته: لا استعادة بمؤشر محفوظ تحت q جديد.
      fireEvent.change(search, { target: { value: 'سامر' } });
      await act(async () => { await Promise.resolve(); });

      expect(listCalls().filter((url) => url.includes(`q=${encodeURIComponent('سامر')}`))).toHaveLength(0);

      // بعد التأخير يُطلق طلب البحث الجديد (يبقى معلّقًا) — دون أي استعادة مؤشرات.
      await act(async () => { vi.advanceTimersByTime(300); });
      expect(listCalls().filter((url) => url.includes(`q=${encodeURIComponent('سامر')}`))).toHaveLength(1);

      // العودة إلى البحث المحفوظ قبل استقرار الجديد، ثم وصول صفحة البحث الوسيط
      // (بمؤشر يساوي المحفوظ عمدًا): لا يجوز استعادة المؤشر تحت q=سامر.
      fireEvent.change(search, { target: { value: 'محمود' } });
      await act(async () => { await Promise.resolve(); });
      releaseOtherRef.current?.({
        data: {
          page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: 'cursor-p2',
          items: [makeDocument({ id: 3 })],
        },
      });
      await act(async () => { await Promise.resolve(); });
      await act(async () => { await Promise.resolve(); });
      expect(listCalls().some((url) => url.includes('cursor=cursor-p2'))).toBe(false);

      // بعد استقرار البحث على القيمة المحفوظة تُستعاد المؤشرات ومعها q الصحيح.
      await act(async () => { vi.advanceTimersByTime(300); });
      await act(async () => { await Promise.resolve(); });
      await act(async () => { await Promise.resolve(); });

      const cursorCalls = listCalls().filter((url) => url.includes('cursor=cursor-p2'));
      expect(cursorCalls).toHaveLength(1);
      expect(cursorCalls[0]).toContain(`q=${encodeURIComponent('محمود')}`);
      expect(cursorCalls.some((url) => url.includes(encodeURIComponent('سامر')))).toBe(false);
    } finally {
      vi.useRealTimers();
    }
  });

  it('يميّز الملف الذي كان مفتوحًا في الجدول بشارة وخلفية ويمرر إليه', async () => {
    saveLastViewedDocumentId(5, 1);
    mockPage([makeDocument({ id: 5, borrowerName: 'محمود', borrowerFather: 'علي', borrowerFamily: 'حسن' })]);

    renderList();

    const table = await screen.findByRole('table');
    const row = table.querySelector('tr[id="doc-row-5"]');
    expect(row).not.toBeNull();
    expect(row!.className).toContain('bg-brand-50');
    expect(within(table).getByText('آخر ملف تم فتحه')).toBeInTheDocument();
    expect(Element.prototype.scrollIntoView).toHaveBeenCalled();
  });

  it('يميّز بطاقة الجوال للملف الذي كان مفتوحًا', async () => {
    stubMobile(true);
    saveLastViewedDocumentId(5, 1);
    mockPage([makeDocument({ id: 5, borrowerName: 'محمود', borrowerFather: 'علي', borrowerFamily: 'حسن' })]);

    renderList();

    const card = await screen.findByText('محمود علي حسن');
    const article = card.closest('article');
    expect(article).not.toBeNull();
    expect(article!.className).toContain('bg-brand-50');
    expect(screen.getByText('آخر ملف تم فتحه')).toBeInTheDocument();
  });

  it('يعرض شريطًا احتياطيًا يربط بالملف عندما لا يكون الملف المفتوح ظاهرًا في الصفحة', async () => {
    saveLastViewedDocumentId(99, 1);
    mockPage([makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })]);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/documents/99') {
        return Promise.resolve({ data: makeDocument({ id: 99, borrowerName: 'منى', borrowerFather: 'سامر', borrowerFamily: 'نور' }) });
      }
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      return Promise.resolve({ data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })] } });
    });

    renderList();

    expect(await screen.findByText(/كنت تعمل على ملف «منى سامر نور»/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'فتح الملف' })).toHaveAttribute('href', '/documents/99');
  });

  it('يعرض اسم طالب التنفيذ في شريط الاحتياط لملف «منفذ عليها» (الجهة العامة منفذ عليها)', async () => {
    saveLastViewedDocumentId(88, 1);
    mockPage([makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })]);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/documents/88') {
        return Promise.resolve({
          data: makeDocument({
            id: 88,
            generalEntitySide: 'executed',
            applicant: '',
            executionApplicants: [{ id: 1, name: 'وسام', father: 'حسن', family: 'علي' }],
            executedNaturalPersons: [{ name: 'محمود', father: 'علي', family: 'حسن' }],
          }),
        });
      }
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      return Promise.resolve({ data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })] } });
    });

    renderList();

    expect(await screen.findByText(/كنت تعمل على ملف «وسام حسن علي»/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'فتح الملف' })).toHaveAttribute('href', '/documents/88');
  });

  it('يعرض رقم الملف في شريط الاحتياط لملف بلا أسماء أطراف', async () => {
    saveLastViewedDocumentId(77, 1);
    mockPage([makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })]);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/documents/77') {
        return Promise.resolve({
          data: makeDocument({
            id: 77,
            borrowerName: '',
            borrowerFather: '',
            borrowerFamily: '',
            applicant: '',
            fileNumber: '125',
            fileType: 'ج',
            executedNaturalPersons: [],
            executionApplicants: [],
          }),
        });
      }
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      return Promise.resolve({ data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })] } });
    });

    renderList();

    expect(await screen.findByText(/كنت تعمل على ملف «125 ج»/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'فتح الملف' })).toHaveAttribute('href', '/documents/77');
  });

  it('لا يعرض الشريط ويمسح الملف من الجلسة عندما يُرفض جلب اسمه بـ 403 (لا صلاحية)', async () => {
    saveLastViewedDocumentId(99, 1);
    mockPage([makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })]);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/documents/99') {
        return Promise.reject({ isAxiosError: true, response: { status: 403 } });
      }
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      return Promise.resolve({ data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })] } });
    });

    renderList();

    expect(await screen.findByRole('table')).toBeInTheDocument();
    await waitFor(() => expect(sessionStorage.getItem('lastViewedDocument')).toBeNull());
    expect(screen.queryByText(/كنت تعمل على ملف/)).not.toBeInTheDocument();
  });

  it('لا يعرض الشريط ويمسح الملف من الجلسة عندما يغيب جلب اسمه بـ 404', async () => {
    saveLastViewedDocumentId(99, 1);
    mockPage([makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })]);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/documents/99') {
        return Promise.reject({ isAxiosError: true, response: { status: 404 } });
      }
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      return Promise.resolve({ data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })] } });
    });

    renderList();

    expect(await screen.findByRole('table')).toBeInTheDocument();
    await waitFor(() => expect(sessionStorage.getItem('lastViewedDocument')).toBeNull());
    expect(screen.queryByText(/كنت تعمل على ملف/)).not.toBeInTheDocument();
  });

  it('لا يعرض الشريط لسجل مسجّل لمستخدم آخر ولا يحذفه (القراءة بلا أثر جانبي)', async () => {
    saveLastViewedDocumentId(99, 999);
    mockPage([makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })]);

    renderList();

    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.queryByText(/كنت تعمل على ملف/)).not.toBeInTheDocument();
    expect(sessionStorage.getItem('lastViewedDocument')).not.toBeNull();
  });

  it('لا يمسح السجل ولا يعيد جلب اسم الملف عند انقطاع الشبكة (محاولة واحدة لكل تركيب)', async () => {
    const user = userEvent.setup();
    let nameCalls = 0;
    saveLastViewedDocumentId(99, 1);
    mockPage([makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })]);
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/documents/99') {
        nameCalls += 1;
        return Promise.reject(new Error('انقطع الاتصال بالخادم'));
      }
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      return Promise.resolve({ data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1, borrowerName: 'أحمد', borrowerFamily: 'الخطيب' })] } });
    });

    renderList();

    expect(await screen.findByRole('table')).toBeInTheDocument();
    await waitFor(() => expect(nameCalls).toBe(1));
    expect(screen.queryByText(/كنت تعمل على ملف/)).not.toBeInTheDocument();
    expect(sessionStorage.getItem('lastViewedDocument')).not.toBeNull();

    // تغيّر بيانات القائمة (فلتر) يعيد تشغيل التأثير، ومع ذلك يبقى الجلب محاولة واحدة (الحارس).
    await user.type(screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' }), 'س');
    await waitFor(() => expect(nameCalls).toBe(1));
  });

  it('يحفظ موضع القائمة وآخر ملف مفتوح عند النقر على ملف', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 5, borrowerName: 'محمود', borrowerFather: 'علي', borrowerFamily: 'حسن' })]);

    renderList();

    const link = await screen.findByRole('link', { name: 'محمود علي حسن' });
    await user.click(link);

    expect(JSON.parse(sessionStorage.getItem('lastViewedDocument') ?? '{}')).toEqual({
      version: 2,
      userId: 1,
      documentId: 5,
    });
    expect(JSON.parse(sessionStorage.getItem('documentsListPosition') ?? '{}')).toMatchObject({ page: 1, query: '' });
  });

  it('يعرض حالة خطأ كاملة مع إعادة محاولة ناجحة عند فشل الجلب الأول', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      return Promise.reject(new Error('انقطع الاتصال بالخادم'));
    });

    renderList();

    expect(await screen.findByText('انقطع الاتصال بالخادم')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();

    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      return Promise.resolve({ data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 3 })] } });
    });
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));

    expect(await screen.findByRole('link', { name: 'أحمد خالد الخطيب' })).toBeInTheDocument();
    expect(screen.queryByText('انقطع الاتصال بالخادم')).not.toBeInTheDocument();
  });

  it('العودة للقائمة تعيد جلب الصفحة الأولى حتى خلال `staleTime`', async () => {
    mockPage([makeDocument({ id: 1 })]);
    const first = renderList();
    await screen.findByRole('link', { name: 'أحمد خالد الخطيب' });
    const listCalls = () =>
      vi.mocked(api.get).mock.calls.filter(([url]) => String(url).startsWith('/documents/list?')).length;
    expect(listCalls()).toBe(1);

    first.unmount();
    renderList(first.queryClient);
    await screen.findByRole('link', { name: 'أحمد خالد الخطيب' });
    // القائمة تعكس ملكية/حالة قابلة للتغيّر من صفحة الملف؛ العودة تُعيد الجلب.
    expect(listCalls()).toBe(2);
  });

  it('يُعلن «جارِ البحث…» ويُبقي الصفوف السابقة أثناء جلب فلتر جديد', async () => {
    mockPage([makeDocument({ id: 1 })]);
    const user = userEvent.setup();
    renderList();
    await screen.findByRole('link', { name: 'أحمد خالد الخطيب' });

    let resolveNext: ((value: unknown) => void) | undefined;
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            branches: [],
            publicEntityBranches: [],
          },
        });
      }
      if (url.includes('q=')) {
        return new Promise((resolve) => {
          resolveNext = resolve;
        });
      }
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 1 })] },
      });
    });

    await user.type(screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' }), 'س');
    await waitFor(() =>
      expect(api.get).toHaveBeenCalledWith(
        expect.stringContaining('q='),
        expect.anything(),
      ),
    );

    // دلالة «isFetching»: التحميل يُعلن مع بقاء الصفحة السابقة، لا وميض ولا فراغ كاذب.
    expect(screen.getByText('جارِ البحث…')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'أحمد خالد الخطيب' })).toBeInTheDocument();

    resolveNext?.({
      data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
    });
  });

  it('يُبقي الصفوف القديمة ويعرض تنبيه تحديث عند فشل تحديث خلفي، وتزيله إعادة محاولة ناجحة', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    let listShouldFail = false;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({ data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] } });
      }
      if (listShouldFail) return Promise.reject(new Error('فشل التحديث'));
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 1, totalPages: 1, items: [makeDocument({ id: 9 })] },
      });
    });

    renderList();

    await screen.findByRole('link', { name: 'أحمد خالد الخطيب' });

    listShouldFail = true;
    await user.type(screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' }), 'س');

    expect(await screen.findByText('تعذر تحديث القائمة — تُعرض بيانات سابقة.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'أحمد خالد الخطيب' })).toBeInTheDocument();

    listShouldFail = false;
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));

    await waitFor(() =>
      expect(screen.queryByText('تعذر تحديث القائمة — تُعرض بيانات سابقة.')).not.toBeInTheDocument(),
    );
    expect(screen.getByRole('link', { name: 'أحمد خالد الخطيب' })).toBeInTheDocument();
  });
});

describe('DocumentsList — فلتر الحالة من الـ URL (تعمّق اللوحة)', () => {
  function lastListUrl() {
    const calls = vi.mocked(api.get).mock.calls.map((c) => c[0] as string);
    return calls.filter((u) => u.startsWith('/documents/list?')).at(-1) ?? '';
  }

  function lastListStatus() {
    const url = lastListUrl();
    if (!url) return undefined;
    return new URLSearchParams(url.split('?')[1]).get('status');
  }

  it('يطبّق `status` من الـ URL على أول طلب', async () => {
    searchQueryMock.value = `status=${encodeURIComponent('متداول')}`;
    mockPage([]);

    renderList();
    await waitFor(() => expect(lastListUrl()).not.toBe(''));

    expect(lastListStatus()).toBe('متداول');
  });

  it('يهمل قيمة `status` غريبة من الـ URL (لا فلتر)', async () => {
    searchQueryMock.value = 'status=قيمة-غريبة';
    mockPage([]);

    renderList();
    await waitFor(() => expect(lastListUrl()).not.toBe(''));

    expect(lastListStatus()).toBeNull();
  });

  it('يسبق فلتر الـ URL موضع الجلسة المستعاد', async () => {
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({ query: '', status: 'تريث', page: 1 }),
    );
    searchQueryMock.value = `status=${encodeURIComponent('تحت رفع')}`;
    mockPage([]);

    renderList();
    await waitFor(() => expect(lastListUrl()).not.toBe(''));

    expect(lastListStatus()).toBe('تحت رفع');
  });

  it('لا يحفظ فلتر الـ URL في الجلسة (طبقة مؤقتة حتى اللمس اليدوي)', async () => {
    searchQueryMock.value = `status=${encodeURIComponent('متداول')}`;
    mockPage([]);

    renderList();
    await waitFor(() => expect(lastListUrl()).not.toBe(''));

    const saved = JSON.parse(sessionStorage.getItem('documentsListPosition') ?? '{}');
    expect(saved.status ?? '').toBe('');
  });

  it('يحفظ الحالة في الجلسة بعد لمسها يدويًا', async () => {
    const user = userEvent.setup();
    searchQueryMock.value = `status=${encodeURIComponent('متداول')}`;
    mockPage([makeDocument({ id: 1 })]);

    renderList();
    const table = await screen.findByRole('table');
    await user.click(within(table).getByRole('button', { name: 'فلترة الحالة' }));
    const menu = screen.getByRole('menu', { name: 'فلترة الحالة' });
    await user.click(within(menu).getByRole('menuitem', { name: 'تريث' }));

    await waitFor(() => {
      const saved = JSON.parse(sessionStorage.getItem('documentsListPosition') ?? '{}');
      expect(saved.status).toBe('تريث');
    });
  });

  it('يزامن الفلتر عند تغيّر الـ URL دون إعادة تركيب', async () => {
    searchQueryMock.value = `status=${encodeURIComponent('متداول')}`;
    mockPage([makeDocument({ id: 1 })]);

    const { rerender, queryClient } = renderList();
    await waitFor(() => expect(lastListStatus()).toBe('متداول'));

    searchQueryMock.value = `status=${encodeURIComponent('تريث')}`;
    rerender(withQueryClient(queryClient, <DocumentsList />));
    await waitFor(() => expect(lastListStatus()).toBe('تريث'));
  });

  it('يبدأ رابط التعمّق من الصفحة الأولى لا صفحة الجلسة المحفوظة', async () => {
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({ query: '', status: '', page: 3 }),
    );
    searchQueryMock.value = `status=${encodeURIComponent('متداول')}`;
    mockPage([]);

    renderList();
    await waitFor(() => expect(lastListUrl()).not.toBe(''));

    const params = new URLSearchParams(lastListUrl().split('?')[1]);
    expect(params.get('page')).toBe('1');
  });

  it('يجلب الصفحة التالية بالمؤشر ويُلحقها عند «تحميل المزيد» (P3-05b)', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (url.includes('cursor=cursor-2')) {
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: null,
            items: [makeDocument({ id: 2, fileNumber: '100' })],
          },
        });
      }
      return Promise.resolve({
        data: {
          page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: 'cursor-2',
          items: [makeDocument({ id: 1, fileNumber: '99' })],
        },
      });
    });

    renderList();
    expect(await screen.findByText('99 حقوق')).toBeInTheDocument();
    expect(screen.queryByText('100 حقوق')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'تحميل المزيد' }));

    expect(await screen.findByText('100 حقوق')).toBeInTheDocument();
    expect(screen.getByText('99 حقوق')).toBeInTheDocument();
    expect(screen.getByText(/عرض 2 من 2 نتيجة/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'تحميل المزيد' })).not.toBeInTheDocument();
    expect(screen.getByText('نهاية النتائج')).toBeInTheDocument();
  });

  it('استجابة «تحميل المزيد» القديمة لا تُلحق بقائمة فلتر جديد', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    let releaseStale: (value: unknown) => void = () => {};
    const stalePage = new Promise((resolve) => { releaseStale = resolve; });
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (url.includes('cursor=cursor-2')) return stalePage;
      if (url.includes('q=')) {
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 1, totalPages: 1, nextCursor: null,
            items: [makeDocument({ id: 3, fileNumber: '200' })],
          },
        });
      }
      return Promise.resolve({
        data: {
          page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: 'cursor-2',
          items: [makeDocument({ id: 1, fileNumber: '99' })],
        },
      });
    });

    renderList();
    expect(await screen.findByText('99 حقوق')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'تحميل المزيد' }));
    // الطلب القديم بدأ فعلًا قبل تغيير الفلتر.
    expect(get.mock.calls.some(([url]) => String(url).includes('cursor=cursor-2'))).toBe(true);

    // تغيير الفلتر أثناء الطلب: القائمة الجديدة تحلّ محل القديمة.
    await user.type(screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' }), 'حقوق');
    expect(await screen.findByText('200 حقوق')).toBeInTheDocument();

    releaseStale({
      data: {
        page: 1, perPage: 20, totalCount: 2, totalPages: 1, nextCursor: null,
        items: [makeDocument({ id: 2, fileNumber: '100' })],
      },
    });
    await act(async () => {});
    await waitFor(() => {
      expect(screen.queryByText('100 حقوق')).not.toBeInTheDocument();
    });
    expect(screen.getByText('200 حقوق')).toBeInTheDocument();
  });

  it('يؤجّل البحث النصي فلا يرسل طلب قائمة لكل حرف', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    let listCalls = 0;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      if (url.startsWith('/documents/list')) {
        listCalls += 1;
        return Promise.resolve({
          data: {
            page: 1, perPage: 20, totalCount: 1, totalPages: 1, nextCursor: null,
            items: [makeDocument({ id: 1, fileNumber: '99' })],
          },
        });
      }
      return Promise.resolve({ data: [] });
    });

    renderList();
    await screen.findByText('99 حقوق');
    const before = listCalls;

    await user.type(screen.getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' }), 'حق');
    await waitFor(() => expect(listCalls).toBe(before + 1), { timeout: 2000 });
    // حرفان خلال نافذة التأخير ⇒ طلب واحد بعد التوقف، لا طلبان.
    expect(listCalls).toBe(before + 1);
    const lastListCall = get.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith('/documents/list')).at(-1);
    expect(lastListCall).toContain('q=');
  });

  it('استجابة قائمة مخالفة للعقد تُعلن خطأً ولا تعرض «لا توجد نتائج»', async () => {
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      return Promise.resolve({ data: { items: null, page: 1, perPage: 20, totalCount: 0 } });
    });

    renderList();
    expect(await screen.findByRole('alert')).toHaveTextContent('تعذّر قراءة قائمة الملفات');
    expect(screen.queryByText('لا توجد نتائج')).not.toBeInTheDocument();
  });

  it('يبقي خيارات الفلاتر معروضة أثناء جلب مفتاح فلتر جديد', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    let resolveStatus: ((value: unknown) => void) | undefined;
    const options = {
      applicants: ['المدعي'],
      courts: ['دمشق'],
      lawyers: [],
      administrativeBranches: [],
      executedEntities: [],
      publicEntityBranches: [],
    };
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        if (url.includes('status=')) {
          return new Promise((resolve) => {
            resolveStatus = resolve;
          });
        }
        return Promise.resolve({ data: options });
      }
      if (url === '/execution-circuits/stats') return Promise.resolve({ data: [] });
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
      });
    });

    renderList();
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'فلترة طالب التنفيذ' }));
    expect(
      within(screen.getByRole('menu', { name: 'فلترة طالب التنفيذ' })).getByRole('menuitem', {
        name: 'المدعي',
      }),
    ).toBeInTheDocument();
    await user.keyboard('{Escape}');

    await user.click(within(table).getByRole('button', { name: 'فلترة الحالة' }));
    await user.click(
      within(screen.getByRole('menu', { name: 'فلترة الحالة' })).getByRole('menuitem', {
        name: 'متداول',
      }),
    );

    // مفتاح فلتر جديد معلّق: القوائم القديمة تبقى (لا تُفرَّغ).
    await user.click(within(table).getByRole('button', { name: 'فلترة طالب التنفيذ' }));
    expect(
      within(screen.getByRole('menu', { name: 'فلترة طالب التنفيذ' })).getByRole('menuitem', {
        name: 'المدعي',
      }),
    ).toBeInTheDocument();

    resolveStatus?.({ data: options });
  });

  it('فشل جلب خيارات الفلاتر على أول تحميل لا يمنع عرض القائمة ولا يقدّم خيارات كاذبة', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.reject(new Error('network down'));
      }
      if (url === '/execution-circuits/stats') return Promise.resolve({ data: [] });
      return Promise.resolve({
        data: {
          page: 1, perPage: 20, totalCount: 1, totalPages: 1, nextCursor: null,
          items: [makeDocument({ id: 1, fileNumber: '77' })],
        },
      });
    });

    const { queryClient } = renderList();
    // القائمة نفسها لا تتأثر بفشل الخيارات (لا شاشة خطأ ولا «لا توجد نتائج» مزيفة).
    expect(await screen.findByText('77 حقوق')).toBeInTheDocument();
    await waitFor(() => expect(
      queryClient.getQueryState(['documents', 'filter-options', '', true])?.status,
    ).toBe('error'));

    const table = screen.getByRole('table');
    await user.click(within(table).getByRole('button', { name: 'فلترة طالب التنفيذ' }));
    const menu = screen.getByRole('menu', { name: 'فلترة طالب التنفيذ' });
    expect(within(menu).getByRole('menuitem', { name: 'كل طالبي التنفيذ' })).toBeInTheDocument();
    expect(within(menu).getByText('لا توجد نتائج مطابقة')).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'المدعي' })).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('فشل مفتاح خيارات جديد بعد نجاح سابق يبقي آخر خيارات ناجحة (مرآة آخر خيارات)', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    const options = {
      applicants: ['المدعي'],
      courts: ['دمشق'],
      lawyers: [],
      administrativeBranches: [],
      executedEntities: [],
      publicEntityBranches: [],
    };
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        // فشل مفتاح الفلتر الجديد فقط: المفتاح الأول بلا `status=` ينجح.
        if (url.includes('status=')) return Promise.reject(new Error('options failed'));
        return Promise.resolve({ data: options });
      }
      if (url === '/execution-circuits/stats') return Promise.resolve({ data: [] });
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
      });
    });

    const { queryClient } = renderList();
    const table = await screen.findByRole('table');
    await user.click(within(table).getByRole('button', { name: 'فلترة طالب التنفيذ' }));
    expect(
      within(screen.getByRole('menu', { name: 'فلترة طالب التنفيذ' }))
        .getByRole('menuitem', { name: 'المدعي' }),
    ).toBeInTheDocument();
    await user.keyboard('{Escape}');

    await user.click(within(table).getByRole('button', { name: 'فلترة الحالة' }));
    await user.click(
      within(screen.getByRole('menu', { name: 'فلترة الحالة' })).getByRole('menuitem', {
        name: 'متداول',
      }),
    );

    // انتظر فشل المفتاح الجديد فعلًا (لا مجرد كونه معلّقًا عبر `placeholderData`).
    const failedKey = ['documents', 'filter-options', new URLSearchParams({ status: 'متداول' }).toString(), true];
    await waitFor(() => expect(queryClient.getQueryState(failedKey)?.status).toBe('error'));

    await user.click(within(table).getByRole('button', { name: 'فلترة طالب التنفيذ' }));
    const menu = screen.getByRole('menu', { name: 'فلترة طالب التنفيذ' });
    expect(within(menu).getByRole('menuitem', { name: 'المدعي' })).toBeInTheDocument();
    expect(within(menu).queryByText('لا توجد نتائج مطابقة')).not.toBeInTheDocument();
    // القائمة المعروضة لم تُفرَّغ بفشل الخيارات.
    expect(screen.getByRole('table')).toBeInTheDocument();
  });

  it('يزيل تكرار أسماء دوائر الإحصاءات في فلتر دائرة التنفيذ', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: {
            applicants: [],
            courts: [],
            lawyers: [],
            administrativeBranches: [],
            executedEntities: [],
            publicEntityBranches: [],
          },
        });
      }
      if (url === '/execution-circuits/stats') {
        return Promise.resolve({
          data: [
            { circuitName: 'دائرة أ' },
            { circuitName: 'دائرة أ' },
            { circuitName: 'دائرة ب' },
          ],
        });
      }
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 0, totalPages: 0, items: [] },
      });
    });

    renderList();
    const table = await screen.findByRole('table');
    await user.click(within(table).getByRole('button', { name: 'فلترة دائرة التنفيذ' }));
    const menu = screen.getByRole('menu', { name: 'فلترة دائرة التنفيذ' });
    expect(within(menu).getAllByRole('menuitem', { name: 'دائرة أ' })).toHaveLength(1);
  });

  it('يرفض totalPages المخالف لـ totalCount/perPage بدل إعادة حسابه صامتة', async () => {
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    get.mockImplementation((url: string) => {
      if (url.startsWith('/documents/filter-options')) {
        return Promise.resolve({
          data: { applicants: [], courts: [], lawyers: [], administrativeBranches: [], branches: [], publicEntityBranches: [] },
        });
      }
      return Promise.resolve({
        data: {
          items: [makeDocument({ id: 1 })],
          page: 1,
          perPage: 20,
          totalCount: 45,
          // الصحيح 3 (ceil(45/20)) — القيمة السلكية المخالفة تُرفض.
          totalPages: 1,
        },
      });
    });

    renderList();
    expect(await screen.findByRole('alert')).toHaveTextContent('تعذّر قراءة قائمة الملفات');
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  describe('عقد إمكانية الوصول والجوال (`P6-03a`)', () => {
    it('حقل البحث له اسم مقروء ونوع/اسم دلاليان بلا الاعتماد على placeholder وحده', async () => {
      mockPage([]);
      renderList();

      const search = await screen.findByRole('searchbox', { name: 'بحث في الملفات التنفيذية' });
      expect(search).toHaveAttribute('name', 'q');
      expect(search).toHaveAttribute('type', 'search');
      expect(search).toHaveAttribute('autocomplete', 'off');
      expect(search).toHaveAttribute(
        'placeholder',
        'ابحث بالاسم الثنائي أو الثلاثي أو اسم الوريث، رقم الملف…',
      );
    });

    it('الجدول الواسع ملفوف بحاوية تمرير أفقي والبحث بحاوية قابلة للانكماش (لا تجاوز 375px)', async () => {
      mockPage([makeDocument({ id: 1 })]);
      renderList();

      const table = await screen.findByRole('table');
      const scrollBox = table.parentElement;
      expect(scrollBox).toHaveClass('overflow-x-auto');
      expect(scrollBox).not.toHaveClass('overflow-hidden');

      const searchWrapper = screen
        .getByRole('searchbox', { name: 'بحث في الملفات التنفيذية' })
        .closest('div');
      expect(searchWrapper).toHaveClass('min-w-0');
      expect(searchWrapper).not.toHaveClass('min-w-64');
    });

    it('زر «عرض الإجراءات والملاحظات» نوعه button وله اسم مقروء من نصه', async () => {
      mockPage([
        makeDocument({
          id: 1,
          executionActions: [
            {
              id: 1,
              text: 'إجراء تجريبي',
              actionDate: '2026-01-01',
              type: 'إجراء',
              createdAt: '2026-01-01T00:00:00Z',
              version: 0,
            },
          ],
        }),
      ]);
      renderList();

      const actionButton = await screen.findByRole('button', { name: /إجراء تجريبي/ });
      expect(actionButton).toHaveAttribute('type', 'button');
      expect(actionButton).toHaveAttribute('title', 'عرض الإجراءات والملاحظات');
    });
  });
});
