import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import { renderWithQueryClient } from '../test/queryClient';
import userEvent from '@testing-library/user-event';
import ExecutionCircuitsPage from './ExecutionCircuitsPage';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() },
  getApiErrorMessage: (e: unknown) => {
    const err = e as { response?: { data?: { message?: string } } };
    return err?.response?.data?.message ?? 'حدث خطأ غير متوقع';
  },
}));

import { api } from '../api/client';

function circuit(id: number, name: string, fileCount = 0, deletedFileCount = 0) {
  return { id, branchId: 1, name, isActive: true, fileCount, pendingCount: 0, version: 3, deletedFileCount };
}

describe('ExecutionCircuitsPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    useAuthMock.mockReturnValue({ isHead: true });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/execution-circuits/mine') {
        return Promise.resolve({ data: [circuit(1, 'دائرة أ', 2, 41), circuit(2, 'دائرة ب', 0, 7)] });
      }
      if (url === '/documents') {
        return Promise.resolve({ data: { items: [] } });
      }
      if (url === '/users/lawyers') {
        return Promise.resolve({ data: [] });
      }
      return Promise.reject(new Error('unknown'));
    });
  });

  it('يعرض الجدول مع زر الإدخال ويُدخل دائرة جديدة', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<ExecutionCircuitsPage />);

    expect(await screen.findByRole('heading', { name: 'إدارة دوائر التنفيذ' })).toBeInTheDocument();
    expect(await screen.findByText('دائرة أ')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '➕ إدخال دائرة' }));
    await user.type(screen.getByLabelText('اسم الدائرة'), 'دائرة جديدة');
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    await user.click(screen.getByRole('button', { name: 'إدخال' }));
    await waitFor(() =>
      expect(api.post).toHaveBeenCalledWith('/execution-circuits', { name: 'دائرة جديدة' }),
    );
    // `load` بعد الفعل إعادة جلب فعلية (لا اكتفاء بالحالة المحلية).
    await waitFor(() =>
      expect(
        (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.filter(
          ([url]) => url === '/execution-circuits/mine',
        ).length,
      ).toBeGreaterThanOrEqual(2),
    );
  });

  it('فشل جلب الدوائر يُعلن خطأً ولا يعرض «لا توجد دوائر»', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockRejectedValueOnce({
      response: { data: { message: 'تعذر جلب الدوائر' } },
    });
    renderWithQueryClient(<ExecutionCircuitsPage />);

    expect(await screen.findByText('تعذر جلب الدوائر')).toBeInTheDocument();
    expect(screen.queryByText(/لا توجد دوائر مسجلة/)).not.toBeInTheDocument();
  });

  it('يعرض «إفراغ ونقل» للدائرة المشغولة و«حذف» للفارغة (تصميميًا لا زر حذف مع ملفات)', async () => {
    renderWithQueryClient(<ExecutionCircuitsPage />);
    await screen.findByText('دائرة أ');
    expect(screen.getByRole('button', { name: 'إفراغ دائرة أ' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'حذف دائرة أ' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'حذف دائرة ب' })).toBeInTheDocument();
  });

  it('يعرض عدد محذوفات الدائرة بجانب عدّاد الملفات (شفافية قبل الحذف)', async () => {
    renderWithQueryClient(<ExecutionCircuitsPage />);
    await screen.findByText('دائرة ب');
    expect(screen.getByText('(41 محذوف)')).toBeInTheDocument();
    expect(screen.getByText('(7 محذوف)')).toBeInTheDocument();
  });

  it('تأكيد الحذف يصرّح بعدد الملفات القابلة للتطهير النهائي ويُلغي عند الرفض', async () => {
    const user = userEvent.setup();
    const confirmSpy = vi.spyOn(window, 'confirm').mockReturnValue(false);
    renderWithQueryClient(<ExecutionCircuitsPage />);
    await screen.findByText('دائرة ب');
    await user.click(screen.getByRole('button', { name: 'حذف دائرة ب' }));
    expect(confirmSpy).toHaveBeenCalledWith(
      'حذف دائرة «دائرة ب» نهائيًا؟ سيُحذف نهائيًا معها 7 ملفًا من سلة محذوفاتها.',
    );
    expect(api.delete).not.toHaveBeenCalled();
    confirmSpy.mockRestore();
  });

  it('يعرض لرئيس القسم توضيح أن الإدخال لدوائر القسم فقط', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<ExecutionCircuitsPage />);
    await screen.findByText('دائرة أ');
    await user.click(screen.getByRole('button', { name: '➕ إدخال دائرة' }));
    expect(screen.getByText(/أدخل دوائر القسم فقط/)).toBeInTheDocument();
  });

  it('يعرض لرئيس الشعبة توضيح أن الإدخال لدوائر شعبتك فقط', async () => {
    useAuthMock.mockReturnValue({ isHead: false });
    const user = userEvent.setup();
    renderWithQueryClient(<ExecutionCircuitsPage />);
    await screen.findByText('دائرة أ');
    await user.click(screen.getByRole('button', { name: '➕ إدخال دائرة' }));
    expect(screen.getByText(/أدخل دوائر شعبتك فقط/)).toBeInTheDocument();
  });

  it('يعرض تنبيه فرادة الاسم داخل الفرع في نافذة إعادة التسمية', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<ExecutionCircuitsPage />);
    await screen.findByText('دائرة أ');
    await user.click(screen.getByRole('button', { name: 'تعديل دائرة أ' }));
    expect(screen.getByText(/الاسم فريد داخل الفرع/)).toBeInTheDocument();
  });
});
