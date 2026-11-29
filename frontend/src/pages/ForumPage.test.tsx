import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { QueryClientProvider } from '@tanstack/react-query';
import ForumPage from './ForumPage';
import { createTestQueryClient, renderWithQueryClient } from '../test/queryClient';
import type { ForumMessageDto } from '../types';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../api/client')>();
  return {
    ...original,
    api: {
      get: vi.fn(),
      post: vi.fn(),
      put: vi.fn(),
      delete: vi.fn(),
    },
  };
});

import { api } from '../api/client';

const apiGet = api.get as unknown as ReturnType<typeof vi.fn>;
const apiPost = api.post as unknown as ReturnType<typeof vi.fn>;
const apiPut = api.put as unknown as ReturnType<typeof vi.fn>;

function message(overrides: Partial<ForumMessageDto> = {}): ForumMessageDto {
  return {
    id: 1,
    body: 'مرحبا بالمنتدى',
    authorId: 3,
    authorName: 'المحامي الأول',
    authorRole: 'lawyer',
    authorLocation: 'اللاذقية',
    authorSection: null,
    isPinned: false,
    quotedMessageId: null,
    quotedAuthorName: null,
    quotedExcerpt: null,
    createdAt: new Date(Date.now() - 5 * 60_000).toISOString(),
    editedById: null,
    editedAtUtc: null,
    readCount: 0,
    version: 2,
    ...overrides,
  };
}

function mockStream(items: ForumMessageDto[] = [message()], pinned: ForumMessageDto | '' = '') {
  apiGet.mockImplementation((url: string) => {
    if (url === '/forum/messages') return Promise.resolve({ data: { items, hasOlder: false } });
    if (url === '/forum/pinned') return Promise.resolve({ data: pinned });
    if (url.includes('/readers'))
      return Promise.resolve({ data: [{ userId: 9, userName: 'القارئ', readAtUtc: new Date().toISOString() }] });
    return Promise.reject(new Error(`unexpected GET ${url}`));
  });
  apiPost.mockImplementation((url: string) => {
    if (url === '/forum/read') return Promise.resolve({ data: { maxReadMessageId: 1 } });
    return Promise.reject(new Error(`unexpected POST ${url}`));
  });
}

function renderPage() {
  return render(
    <QueryClientProvider client={createTestQueryClient()}>
      <MemoryRouter>
        <ForumPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  localStorage.clear();
  useAuthMock.mockReturnValue({ user: { id: 3, role: 'lawyer', fullName: 'المحامي الأول' } });
  window.scrollTo = vi.fn() as unknown as typeof window.scrollTo;
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
});

/**
 * تنبيه ترتيب: `userEvent.setup()` يزرع `navigator.clipboard` خاصًا به عند غيابه،
 * فيُزرع المزيف بعده لا في `beforeEach` — وإلا استُبدل بغير جاسوس.
 */
function mockClipboard() {
  const writeText = vi.fn().mockResolvedValue(undefined);
  Object.defineProperty(window.navigator, 'clipboard', {
    value: { writeText },
    configurable: true,
  });
  return writeText;
}

describe('ForumPage', () => {
  it('يعرض التيار بسطر الهوية الكامل والطابع النسبي', async () => {
    mockStream();
    renderPage();

    expect(await screen.findByText('المحامي الأول — محامي — اللاذقية')).toBeInTheDocument();
    expect(screen.getByText('مرحبا بالمنتدى')).toBeInTheDocument();
    expect(screen.getByText('منذ 5 دقائق')).toBeInTheDocument();
    // توثيق القراءة حتى الأحدث عند الفتح.
    await waitFor(() => {
      expect(apiPost).toHaveBeenCalledWith('/forum/read', { upToMessageId: 1 });
    });
  });

  it('يعرض حالة فارغة مصممة بلا تيار', async () => {
    mockStream([]);
    renderPage();

    expect(await screen.findByText('لا رسائل بعد — كن أول من يكتب…')).toBeInTheDocument();
  });

  it('يهرب نص الرسالة (لا عناصر HTML حقيقية)', async () => {
    mockStream([message({ body: '<img src=x onerror=alert(1)>نص' })]);
    renderPage();

    const article = await screen.findByRole('article', { name: /رسالة من/ });
    expect(article.textContent).toContain('<img src=x onerror=alert(1)>نص');
    expect(article.querySelector('img')).toBeNull();
  });

  it('يرسل الرسالة ويمسح المسودة ويعطّل الزر أثناء الطلب', async () => {
    const user = userEvent.setup();
    mockStream([]);
    apiPost.mockImplementation((url: string) => {
      if (url === '/forum/read') return Promise.resolve({ data: { maxReadMessageId: 0 } });
      if (url === '/forum/messages')
        return new Promise(() => {
          /* معلّق عمدًا لفحص التعطيل */
        });
      return Promise.reject(new Error(`unexpected POST ${url}`));
    });
    renderPage();
    await screen.findByText('لا رسائل بعد — كن أول من يكتب…');

    await user.type(screen.getByLabelText(/نص الرسالة/), 'رسالة جديدة');
    await user.click(screen.getByRole('button', { name: 'إرسال الرسالة' }));

    expect(screen.getByRole('button', { name: 'إرسال الرسالة' })).toBeDisabled();
    await waitFor(() => {
      expect(apiPost).toHaveBeenCalledWith('/forum/messages', { body: 'رسالة جديدة', quotedMessageId: null });
    });
  });

  it('بعد نجاح الإرسال تُلحق الرسالة الجديدة بالتيار فورًا', async () => {
    const user = userEvent.setup();
    mockStream([]);
    apiPost.mockImplementation((url: string) => {
      if (url === '/forum/read') return Promise.resolve({ data: { maxReadMessageId: 2 } });
      if (url === '/forum/messages')
        return Promise.resolve({ data: message({ id: 2, body: 'رسالة أُرسلت' }) });
      return Promise.reject(new Error(`unexpected POST ${url}`));
    });
    renderPage();
    await screen.findByText('لا رسائل بعد — كن أول من يكتب…');

    await user.type(screen.getByLabelText(/نص الرسالة/), 'رسالة أُرسلت');
    await user.click(screen.getByRole('button', { name: 'إرسال الرسالة' }));

    expect(await screen.findByText('رسالة أُرسلت')).toBeInTheDocument();
  });

  it('ينسخ النص ويعرض تنبيه نجاح', async () => {
    const user = userEvent.setup();
    const writeText = mockClipboard();
    mockStream();
    renderPage();
    await screen.findByText('مرحبا بالمنتدى');

    await user.click(screen.getByRole('button', { name: /إجراءات الرسالة/ }));
    await user.click(screen.getByRole('menuitem', { name: 'نسخ' }));

    expect(writeText).toHaveBeenCalledWith('مرحبا بالمنتدى');
    expect(await screen.findByText('نُسخت الرسالة')).toBeInTheDocument();
  });

  it('يعرض تنبيه فشل عند تعذر النسخ', async () => {
    const user = userEvent.setup();
    const writeText = mockClipboard();
    writeText.mockRejectedValueOnce(new Error('denied'));
    mockStream();
    renderPage();
    await screen.findByText('مرحبا بالمنتدى');

    await user.click(screen.getByRole('button', { name: /إجراءات الرسالة/ }));
    await user.click(screen.getByRole('menuitem', { name: 'نسخ' }));

    expect(await screen.findByText('تعذر النسخ — انسخ النص يدويًا')).toBeInTheDocument();
  });

  it('يعرض علامتي القراءة ✓✓ لرسائلي المقروءة فقط', async () => {
    mockStream([
      message({ id: 1, body: 'مقروءة من اثنين', authorId: 3, readCount: 2 }),
      message({ id: 2, body: 'بلا قرّاء بعد', authorId: 3, readCount: 0 }),
    ]);
    renderPage();
    await screen.findByText('مقروءة من اثنين');
    await screen.findByText('بلا قرّاء بعد');

    const seen = screen.getByLabelText('شوهدت من 2');
    expect(seen).toHaveTextContent('✓✓');
    expect(screen.queryByLabelText('شوهدت من 0')).not.toBeInTheDocument();
  });

  it('يفتح نافذة «شوهدت بواسطة» من القائمة', async () => {
    const user = userEvent.setup();
    mockStream([message({ readCount: 1 })]);
    renderPage();
    await screen.findByText('مرحبا بالمنتدى');

    await user.click(screen.getByRole('button', { name: /إجراءات الرسالة/ }));
    await user.click(screen.getByRole('menuitem', { name: 'شوهدت بواسطة' }));

    expect(await screen.findByRole('dialog', { name: 'شوهدت بواسطة' })).toBeInTheDocument();
    expect(screen.getByText('القارئ')).toBeInTheDocument();
  });

  it('يعدّل الكاتب رسالته ويظهر ختم «عُدّل»', async () => {
    const user = userEvent.setup();
    mockStream();
    apiPut.mockResolvedValue({
      data: message({ body: 'بعد التعديل', editedById: 3, editedAtUtc: new Date().toISOString() }),
    });
    renderPage();
    await screen.findByText('مرحبا بالمنتدى');

    await user.click(screen.getByRole('button', { name: /إجراءات الرسالة/ }));
    await user.click(screen.getByRole('menuitem', { name: 'تعديل' }));
    expect(screen.getByLabelText(/نص الرسالة/)).toHaveValue('مرحبا بالمنتدى');

    await user.clear(screen.getByLabelText(/نص الرسالة/));
    await user.type(screen.getByLabelText(/نص الرسالة/), 'بعد التعديل');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => {
      expect(apiPut).toHaveBeenCalledWith('/forum/messages/1', { body: 'بعد التعديل', version: 2 });
    });
    expect(await screen.findByText('بعد التعديل')).toBeInTheDocument();
    expect(screen.getByText(/عُدّل/)).toBeInTheDocument();
  });

  it('يستعيد المسودة الجارية بعد إلغاء التعديل (لا ضياع صامت)', async () => {
    const user = userEvent.setup();
    mockStream();
    renderPage();
    await screen.findByText('مرحبا بالمنتدى');

    await user.type(screen.getByLabelText(/نص الرسالة/), 'مسودة جارية');
    await user.click(screen.getByRole('button', { name: /إجراءات الرسالة/ }));
    await user.click(screen.getByRole('menuitem', { name: 'تعديل' }));
    expect(screen.getByLabelText(/نص الرسالة/)).toHaveValue('مرحبا بالمنتدى');

    await user.click(screen.getByRole('button', { name: 'إلغاء التعديل' }));
    expect(screen.getByLabelText(/نص الرسالة/)).toHaveValue('مسودة جارية');
  });

  it('يعرض شرائح الذِكر ويبرز ذِكر القارئ نفسه بلون مختلف', async () => {
    mockStream([
      message({ id: 1, body: 'راجع يا @[9:القارئ الثاني] الملف' }),
      message({
        id: 2,
        body: 'وأنت يا @[3:المحامي الأول] تابع',
        authorId: 9,
        authorName: 'القارئ الثاني',
      }),
    ]);
    renderPage();

    expect(await screen.findByLabelText('ذِكر: القارئ الثاني')).toHaveTextContent('@القارئ الثاني');
    const mine = await screen.findByLabelText('ذُكرت: المحامي الأول');
    expect(mine.className).toContain('bg-emerald-700');
  });

  it('يعرض شريط المثبّتة عند وجودها', async () => {
    mockStream([message()], message({ id: 9, body: 'إعلان مهم', isPinned: true }));
    renderPage();

    const banner = await screen.findByRole('button', { name: /الانتقال إلى الرسالة المثبتة/ });
    expect(within(banner).getByText('إعلان مهم')).toBeInTheDocument();
  });

  it('لا يعرض حقل بحث في الرسائل ويُبقي المحرر حاضرًا', async () => {
    mockStream();
    renderPage();
    await screen.findByText('مرحبا بالمنتدى');

    // البحث في رسائل المنتدى أُزيل بقرار المالك (2026-11-05): لا حقل بحث في الصفحة.
    expect(screen.queryByLabelText(/بحث في نص الرسائل/)).not.toBeInTheDocument();
    // والمحرر حاضر دائمًا في نهاية التيار.
    expect(screen.getByLabelText(/نص الرسالة/)).toBeInTheDocument();
  });

  it('يمرّر حاوية التمرير الفعلية حول الصفحة لا نافذة العرض', async () => {
    mockStream();
    const scrollTo = vi.fn();
    const windowScroll = vi.fn();
    window.scrollTo = windowScroll as unknown as typeof window.scrollTo;
    const proto = Element.prototype as unknown as { scrollTo: (...args: unknown[]) => void };
    const original = proto.scrollTo;
    proto.scrollTo = scrollTo;
    try {
      render(
        <QueryClientProvider client={createTestQueryClient()}>
          <div style={{ overflowY: 'auto' }}>
            <MemoryRouter>
              <ForumPage />
            </MemoryRouter>
          </div>
        </QueryClientProvider>,
      );

      await screen.findByText('مرحبا بالمنتدى');
      await waitFor(() => expect(scrollTo).toHaveBeenCalled());
      // `main` في التخطيط هي الممرِّرة؛ لا تُستدعى نافذة العرض (لا تمرّر شيئًا).
      expect(windowScroll).not.toHaveBeenCalled();
    } finally {
      proto.scrollTo = original;
    }
  });

  it('فشل الجلب الأول يعرض الخطأ ولا يدّعي «لا رسائل بعد»، والزر يعيد المحاولة', async () => {
    const user = userEvent.setup();
    let failing = true;
    apiGet.mockImplementation((url: string) => {
      if (url === '/forum/messages') {
        return failing
          ? Promise.reject(new Error('network'))
          : Promise.resolve({ data: { items: [message()], hasOlder: false } });
      }
      if (url === '/forum/pinned') return Promise.resolve({ data: '' });
      return Promise.reject(new Error(`unexpected GET ${url}`));
    });
    apiPost.mockResolvedValue({ data: { maxReadMessageId: 1 } });
    renderPage();

    expect(await screen.findByRole('alert')).toHaveTextContent('حدث خطأ غير متوقع');
    expect(screen.queryByText(/لا رسائل بعد/)).not.toBeInTheDocument();

    failing = false;
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('مرحبا بالمنتدى')).toBeInTheDocument();
  });

  it('استطلاع الظهور يلحق الجديد بالتيار دون فقدان الرسائل الحالية', async () => {
    let afterCalled = false;
    apiGet.mockImplementation((url: string, config?: { params?: { after?: number } }) => {
      if (url === '/forum/messages' && config?.params?.after) {
        afterCalled = true;
        return Promise.resolve({
          data: { items: [message({ id: 2, body: 'رسالة جديدة' })], hasOlder: false },
        });
      }
      if (url === '/forum/messages')
        return Promise.resolve({ data: { items: [message()], hasOlder: false } });
      if (url === '/forum/pinned') return Promise.resolve({ data: '' });
      return Promise.reject(new Error(`unexpected GET ${url}`));
    });
    apiPost.mockResolvedValue({ data: { maxReadMessageId: 2 } });
    // بعيدًا عن الأسفل: الاستطلاع يزيد شارة «الجديد» ولا يمرّر.
    Object.defineProperty(document.documentElement, 'scrollHeight', { value: 5000, configurable: true });
    Object.defineProperty(window, 'innerHeight', { value: 100, configurable: true });
    const { queryClient } = renderWithQueryClient(
      <MemoryRouter>
        <ForumPage />
      </MemoryRouter>,
    );

    expect(await screen.findByText('مرحبا بالمنتدى')).toBeInTheDocument();
    act(() => {
      document.dispatchEvent(new Event('visibilitychange'));
    });

    expect(await screen.findByText('رسالة جديدة')).toBeInTheDocument();
    expect(screen.getByText('مرحبا بالمنتدى')).toBeInTheDocument();
    expect(afterCalled).toBe(true);
    expect(screen.getByRole('button', { name: /1 رسائل جديدة/ })).toBeInTheDocument();

    // حارس «مرة واحدة»: إعادة جلب الذيل لا تصفّر شارة الجديد.
    await queryClient.refetchQueries({ queryKey: ['forum', 'messages'] });
    expect(await screen.findByRole('button', { name: /1 رسائل جديدة/ })).toBeInTheDocument();
  });

  it('تثبيت رسالة يُظهر الشريط وإلغاء التثبيت يُخفيه', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { id: 9, role: 'admin', fullName: 'مشرف' } });
    mockStream();
    let pinned = false;
    apiPost.mockImplementation((url: string) => {
      if (url === '/forum/read') return Promise.resolve({ data: { maxReadMessageId: 1 } });
      if (url.endsWith('/pin')) {
        pinned = !pinned;
        return Promise.resolve({ data: message({ isPinned: pinned }) });
      }
      return Promise.reject(new Error(`unexpected POST ${url}`));
    });
    renderPage();
    await screen.findByText('مرحبا بالمنتدى');

    await user.click(screen.getByRole('button', { name: /إجراءات الرسالة/ }));
    await user.click(screen.getByRole('menuitem', { name: 'تثبيت' }));
    expect(await screen.findByRole('button', { name: /مثبتة/ })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /إجراءات الرسالة/ }));
    await user.click(screen.getByRole('menuitem', { name: 'إسقاط التثبيت' }));
    await waitFor(() =>
      expect(screen.queryByRole('button', { name: /مثبتة/ })).not.toBeInTheDocument(),
    );
  });

  it('إعادة جلب الذيل لا تعيد توثيق القراءة أو التمرير (حارس مرة واحدة)', async () => {
    mockStream();
    const scrollTo = vi.fn();
    window.scrollTo = scrollTo as unknown as typeof window.scrollTo;
    const { queryClient } = renderWithQueryClient(
      <MemoryRouter>
        <ForumPage />
      </MemoryRouter>,
    );
    await screen.findByText('مرحبا بالمنتدى');
    await waitFor(() =>
      expect(
        apiPost.mock.calls.some(([url]) => url === '/forum/read'),
      ).toBe(true),
    );
    const readCallsBefore = apiPost.mock.calls.filter(([url]) => url === '/forum/read').length;
    const scrollCallsBefore = scrollTo.mock.calls.length;

    await queryClient.refetchQueries({ queryKey: ['forum', 'messages'] });
    await screen.findByText('مرحبا بالمنتدى');

    expect(apiPost.mock.calls.filter(([url]) => url === '/forum/read')).toHaveLength(readCallsBefore);
    expect(scrollTo.mock.calls).toHaveLength(scrollCallsBefore);
  });
});
