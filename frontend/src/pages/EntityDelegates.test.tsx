import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import EntityDelegates from './EntityDelegates';
import { renderWithQueryClient } from '../test/queryClient';
import type { DelegateDto } from '../types';

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() },
  getApiErrorMessage: () => 'خطأ من الخادم',
}));

import { api } from '../api/client';

function delegate(overrides: Partial<DelegateDto> = {}): DelegateDto {
  return {
    id: 1,
    username: 'delegate.one',
    fullName: 'مندوب الوزارة',
    isActive: true,
    portalGroupId: 5,
    portalGroupName: 'وزارة التعليم',
    portalEntryId: null,
    portalEntryLabel: null,
    createdAt: '2026-08-24',
    version: 4,
    ...overrides,
  };
}

function renderPage() {
  return renderWithQueryClient(<EntityDelegates />);
}

beforeEach(() => {
  vi.clearAllMocks();
  (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
    if (url === '/entity-portal/delegates') {
      return Promise.resolve({ data: [delegate()] });
    }
    if (url === '/entity-registry/search') {
      return Promise.resolve({
        data: {
          items: [
            { id: 11, groupId: 5, canonicalName: 'وزارة التعليم', entityType: 'ministry', governorate: 'دمشق', branchName: 'الفرع الرئيسي', status: 'final', isActive: true, createdAt: 'x', aliases: [], citationFormula: 'add-to-job' },
          ],
        },
      });
    }
    return Promise.reject(new Error(`unexpected GET ${url}`));
  });
});

describe('EntityDelegates', () => {
  it('يعرض المندوبين مع نطاقهم وحالتهم', async () => {
    renderPage();

    expect(await screen.findByText('مندوب الوزارة')).toBeInTheDocument();
    expect(screen.getByText(/النطاق: وزارة التعليم/)).toBeInTheDocument();
    expect(screen.getByText('مفعّل')).toBeInTheDocument();
  });

  it('يرفض إنشاء مندوب دون تحديد النطاق قبل الإرسال', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: '+ إضافة مندوب' }));
    await user.type(screen.getByLabelText('اسم الدخول'), 'new.delegate');
    await user.type(screen.getByLabelText('الاسم الكامل'), 'مندوب جديد');
    await user.type(screen.getByLabelText('كلمة المرور'), 'TestPass1234');
    // اختيار «قيد بعينه» بلا قيد فعلي → خطأ تحقق محلي.
    const entryRadio = screen.getByRole('radio', { name: /قيد بعينه/ });
    await user.click(entryRadio);
    await user.click(screen.getByRole('button', { name: 'إنشاء المندوب' }));

    expect(await screen.findByText('اختر قيد الجهة')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('ينشئ مندوبًا مربوطًا بهوية أم', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: '+ إضافة مندوب' }));
    await user.type(screen.getByLabelText('اسم الدخول'), 'new.delegate');
    await user.type(screen.getByLabelText('الاسم الكامل'), 'مندوب جديد');
    await user.type(screen.getByLabelText('كلمة المرور'), 'TestPass1234');
    await user.selectOptions(screen.getByLabelText('الهوية الأم'), '5');
    await user.click(screen.getByRole('button', { name: 'إنشاء المندوب' }));

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/entity-portal/delegates', {
        username: 'new.delegate',
        fullName: 'مندوب جديد',
        password: 'TestPass1234',
        portalGroupId: 5,
        portalEntryId: null,
      });
    });
  });

  it('يفتح نافذة التعديل بنطاق الحساب الحالي ويرسل إعادة الربط', async () => {
    (api.put as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: 'تعديل' }));
    const dialog = screen.getByRole('dialog', { name: /تعديل مندوب/ });
    expect((screen.getByLabelText('الهوية الأم') as HTMLSelectElement).value).toBe('5');

    await user.clear(screen.getByLabelText('الاسم الكامل'));
    await user.type(screen.getByLabelText('الاسم الكامل'), 'الاسم بعد التعديل');
    await user.click(withinDialog(dialog).getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => {
      expect(api.put).toHaveBeenCalledWith('/entity-portal/delegates/1', expect.objectContaining({
        fullName: 'الاسم بعد التعديل',
        portalGroupId: 5,
        version: 4,
      }));
    });
  });

  it('صف قديم بالهوية والقيد يبقى على القيد في العرض والتعديل (لا توسّع النطاق)', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/entity-portal/delegates') {
        return Promise.resolve({
          data: [delegate({
            portalGroupId: 5,
            portalGroupName: 'وزارة التعليم',
            portalEntryId: 77,
            portalEntryLabel: 'فرع المزة',
          })],
        });
      }
      if (url === '/entity-registry/search') return Promise.resolve({ data: { items: [] } });
      return Promise.resolve({ data: [] });
    });
    (api.put as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const user = userEvent.setup();
    renderPage();

    expect(await screen.findByText(/النطاق: فرع المزة/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'تعديل' }));
    expect(screen.getByRole('radio', { name: 'قيد بعينه' })).toBeChecked();
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => {
      expect(api.put).toHaveBeenCalledWith('/entity-portal/delegates/1', expect.objectContaining({
        portalGroupId: null,
        portalEntryId: 77,
      }));
    });
  });

  it('فشل الجلب الأول يعرض الخطأ ولا يدّعي «لا يوجد مندوبون»', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockRejectedValue(new Error('network'));
    renderPage();

    expect(await screen.findByText('خطأ من الخادم')).toBeInTheDocument();
    expect(screen.queryByText('لا يوجد مندوبون بعد')).not.toBeInTheDocument();
  });

  it('فشل إعادة الجلب لا يخفي آخر قائمة ناجحة', async () => {
    let calls = 0;
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/entity-portal/delegates') {
        calls += 1;
        if (calls === 1) return Promise.resolve({ data: [delegate()] });
        return Promise.reject(new Error('network'));
      }
      return Promise.resolve({ data: { items: [] } });
    });
    const { queryClient } = renderPage();

    expect(await screen.findByText('مندوب الوزارة')).toBeInTheDocument();
    await queryClient.refetchQueries({ queryKey: ['entity-delegates'] });

    expect(await screen.findByText('خطأ من الخادم')).toBeInTheDocument();
    expect(screen.getByText('مندوب الوزارة')).toBeInTheDocument();
  });

  it('إنشاء مندوب يبطل القائمة ويعيد جلبها', async () => {
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const user = userEvent.setup();
    renderPage();

    await screen.findByText('مندوب الوزارة');
    const callsBefore = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls
      .filter(([url]) => url === '/entity-portal/delegates').length;

    await user.click(screen.getByRole('button', { name: '+ إضافة مندوب' }));
    await user.type(screen.getByLabelText('اسم الدخول'), 'new.delegate');
    await user.type(screen.getByLabelText('الاسم الكامل'), 'مندوب جديد');
    await user.type(screen.getByLabelText('كلمة المرور'), 'TestPass1234');
    await user.selectOptions(screen.getByLabelText('الهوية الأم'), '5');
    await user.click(screen.getByRole('button', { name: 'إنشاء المندوب' }));

    await waitFor(() => expect(api.post).toHaveBeenCalled());
    await waitFor(() => {
      const callsAfter = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls
        .filter(([url]) => url === '/entity-portal/delegates').length;
      expect(callsAfter).toBe(callsBefore + 1);
    });
  });

  it('تعديل مندوب يبطل القائمة ويعيد جلبها', async () => {
    (api.put as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('مندوب الوزارة');

    const callsBefore = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls
      .filter(([url]) => url === '/entity-portal/delegates').length;

    await user.click(screen.getByRole('button', { name: 'تعديل' }));
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => expect(api.put).toHaveBeenCalled());
    await waitFor(() => {
      const callsAfter = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls
        .filter(([url]) => url === '/entity-portal/delegates').length;
      expect(callsAfter).toBe(callsBefore + 1);
    });
  });

  it('نجاح بقائمة فارغة ثم فشل إعادة الجلب لا يعرض «لا يوجد مندوبون»', async () => {
    let calls = 0;
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/entity-portal/delegates') {
        calls += 1;
        if (calls === 1) return Promise.resolve({ data: [] });
        return Promise.reject(new Error('network'));
      }
      return Promise.resolve({ data: { items: [] } });
    });
    const { queryClient } = renderPage();

    expect(await screen.findByText('لا يوجد مندوبون بعد')).toBeInTheDocument();
    await queryClient.refetchQueries({ queryKey: ['entity-delegates'] });

    expect(await screen.findByText('خطأ من الخادم')).toBeInTheDocument();
    expect(screen.queryByText('لا يوجد مندوبون بعد')).not.toBeInTheDocument();
  });
});

function withinDialog(el: HTMLElement) {
  // مساعد صغير يقيّد الاستعلامات داخل نافذة الحوار.
  return {
    getByRole: (role: string, opts?: { name?: RegExp | string }) => {
      const found = Array.from(el.querySelectorAll<HTMLElement>('button')).filter(
        (b) => b.getAttribute('role') === role || role === 'button',
      );
      return found.find((b) =>
        typeof opts?.name === 'string' ? b.textContent?.includes(opts.name) : true,
      ) as HTMLElement;
    },
  };
}
