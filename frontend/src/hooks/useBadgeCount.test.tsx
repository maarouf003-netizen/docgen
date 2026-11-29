import type { ReactNode } from 'react';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, act, waitFor } from '@testing-library/react';
import { QueryClientProvider } from '@tanstack/react-query';
import { api } from '../api/client';
import { badgeCountQueryKey, useBadgeCount, type UseBadgeCountOptions } from './useBadgeCount';
import { createTestQueryClient } from '../test/queryClient';

vi.mock('../api/client', () => ({
  api: { get: vi.fn() },
  getApiErrorMessage: () => 'تعذر تنفيذ الطلب، حاول مجدداً',
}));

const apiGet = api.get as unknown as ReturnType<typeof vi.fn>;

let latest = 0;

function Probe({
  endpoint,
  options,
}: {
  endpoint: string;
  options: UseBadgeCountOptions;
}): ReactNode {
  latest = useBadgeCount(endpoint, options);
  return null;
}

function renderProbe(
  endpoint: string,
  options: UseBadgeCountOptions,
  queryClient = createTestQueryClient(),
) {
  const Wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
  return {
    queryClient,
    ...render(<Probe endpoint={endpoint} options={options} />, { wrapper: Wrapper }),
  };
}

describe('useBadgeCount', () => {
  beforeEach(() => {
    latest = 0;
    apiGet.mockReset();
  });

  it('يجلب `{ count }` عند التركيب ويبقى على آخر قيمة عند الفشل', async () => {
    // النداء الثاني فقط يفشل — البقية تنجح (بلا `undefined` الذي يُسقط الفاصل بخطأ غير مُلتقط).
    let calls = 0;
    apiGet.mockImplementation(() =>
      ++calls === 2 ? Promise.reject(new Error('boom')) : Promise.resolve({ data: { count: 4 } }),
    );
    const { unmount } = renderProbe('/review-letters/pending-count', {
      enabled: true,
      intervalMs: 30,
      shape: 'count',
    });
    await waitFor(() => expect(latest).toBe(4));
    // الاستطلاع الثاني يفشل — العدّاد يبقى على آخر قيمة معروفة.
    await waitFor(() => expect(apiGet.mock.calls.length).toBeGreaterThanOrEqual(2));
    expect(latest).toBe(4);
    unmount();
  });

  it('يحتسب طول القائمة ويعيد الجلب عند الحدث المخصص', async () => {
    apiGet.mockResolvedValue({ data: [{ id: 1 }, { id: 2 }, { id: 3 }] });
    const { unmount } = renderProbe('/delegations/pending', {
      enabled: true,
      intervalMs: 60_000,
      eventName: 'test:refresh',
      shape: 'list',
    });
    await waitFor(() => expect(latest).toBe(3));

    await act(async () => {
      window.dispatchEvent(new Event('test:refresh'));
    });
    await waitFor(() => expect(apiGet).toHaveBeenCalledTimes(2));
    unmount();
  });

  it('لا يجلب شيئًا عند التعطيل ويبقى صفرًا', () => {
    const { unmount, queryClient } = renderProbe('/review-letters/pending-count', {
      enabled: false,
      shape: 'count',
    });
    expect(apiGet).not.toHaveBeenCalled();
    expect(latest).toBe(0);
    expect(queryClient.getQueryData(badgeCountQueryKey('/review-letters/pending-count', 'count'))).toBeUndefined();
    unmount();
  });

  it('يتجاهل الاستجابات غير الصالحة بلا كسر', async () => {
    apiGet.mockResolvedValueOnce({ data: { count: -1 } });
    const { unmount } = renderProbe('/review-letters/pending-count', {
      enabled: true,
      shape: 'count',
    });
    await act(async () => {
      await Promise.resolve();
    });
    expect(latest).toBe(0);
    unmount();
  });

  it('يعيد الصفر عند التعطيل بعد تفعيل سابق (لا قيمة مصدر سابق)', async () => {
    apiGet.mockResolvedValue({ data: { count: 5 } });
    const { rerender, unmount, queryClient } = renderProbe('/review-letters/pending-count', {
      enabled: true,
      intervalMs: 60_000,
      shape: 'count',
    });
    await waitFor(() => expect(latest).toBe(5));

    const Wrapper = ({ children }: { children: ReactNode }) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );
    rerender(
      <Wrapper>
        <Probe
          endpoint="/review-letters/pending-count"
          options={{ enabled: false, intervalMs: 60_000, shape: 'count' }}
        />
      </Wrapper>,
    );
    // المخزَّن قد يبقى، لكن العقد المعروض `0` عند التعطيل.
    expect(latest).toBe(0);
    unmount();
  });

  it('الاستجابة غير الصالحة لا تمحو آخر عدّاد ناجح', async () => {
    let calls = 0;
    apiGet.mockImplementation(() => {
      calls += 1;
      return calls === 1
        ? Promise.resolve({ data: { count: 4 } })
        : Promise.resolve({ data: { count: -1 } });
    });
    const { unmount } = renderProbe('/review-letters/pending-count', {
      enabled: true,
      intervalMs: 60_000,
      eventName: 'test:bad-refresh',
      shape: 'count',
    });
    await waitFor(() => expect(latest).toBe(4));

    await act(async () => {
      window.dispatchEvent(new Event('test:bad-refresh'));
    });
    await waitFor(() => expect(apiGet).toHaveBeenCalledTimes(2));
    // آخر قيمة ناجحة تبقى معروضة، لا صفر ولا `null` مخزَّن.
    expect(latest).toBe(4);
    unmount();
  });

  it('يزيل مستمع الحدث عند الفك فلا يجلب بعده', async () => {
    apiGet.mockResolvedValue({ data: { count: 1 } });
    const { unmount } = renderProbe('/review-letters/pending-count', {
      enabled: true,
      intervalMs: 60_000,
      eventName: 'test:gone',
      shape: 'count',
    });
    await waitFor(() => expect(latest).toBe(1));
    expect(apiGet).toHaveBeenCalledTimes(1);

    unmount();
    await act(async () => {
      window.dispatchEvent(new Event('test:gone'));
    });
    expect(apiGet).toHaveBeenCalledTimes(1);
  });

  it('يصفّر العدّاد عند تغيّر المصدر ولا يُبقي قيمة المصدر القديم', async () => {
    apiGet.mockImplementation((url: string) => {
      if (url === '/a') return Promise.resolve({ data: { count: 5 } });
      // المصدر الجديد معلّق — نتحقق أن القديم لا يبقى ظاهرًا أثناء الانتظار.
      return new Promise(() => {});
    });
    const { rerender, unmount, queryClient } = renderProbe('/a', {
      enabled: true,
      intervalMs: 60_000,
      shape: 'count',
    });
    await waitFor(() => expect(latest).toBe(5));

    const Wrapper = ({ children }: { children: ReactNode }) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );
    rerender(
      <Wrapper>
        <Probe endpoint="/b" options={{ enabled: true, intervalMs: 60_000, shape: 'count' }} />
      </Wrapper>,
    );
    await waitFor(() => expect(latest).toBe(0));
    unmount();
  });

  it('يوقف الاستطلاع عند الفك (بلا اعتماد على الاستجابة)', async () => {
    apiGet.mockResolvedValue({ data: { count: 1 } });
    const { unmount } = renderProbe('/x', {
      enabled: true,
      intervalMs: 20,
      shape: 'count',
    });
    await waitFor(() => expect(latest).toBe(1));

    unmount();
    const callsAfterUnmount = apiGet.mock.calls.length;
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 80));
    });
    expect(apiGet.mock.calls.length).toBe(callsAfterUnmount);
  });

  it('يخزّن تحت مفتاح يحمل المصدر والشكل', async () => {
    apiGet.mockResolvedValue({ data: { count: 7 } });
    const { unmount, queryClient } = renderProbe('/forum/unread-count', {
      enabled: true,
      intervalMs: 60_000,
      shape: 'count',
    });
    await waitFor(() => expect(latest).toBe(7));
    expect(queryClient.getQueryData(badgeCountQueryKey('/forum/unread-count', 'count'))).toBe(7);
    unmount();
  });

  describe('pauseWhenHidden', () => {
    const realVisibility = Object.getOwnPropertyDescriptor(document, 'visibilityState');
    const setVisibility = (value: DocumentVisibilityState) => {
      Object.defineProperty(document, 'visibilityState', { value, configurable: true });
    };

    beforeEach(() => {
      if (realVisibility) Object.defineProperty(document, 'visibilityState', realVisibility);
    });

    it('يجمد الاستطلاع بخفاء التبويب ويستأنف فور الظهور', async () => {
      apiGet.mockResolvedValue({ data: { count: 2 } });
      setVisibility('hidden');
      const { unmount } = renderProbe('/forum/unread-count', {
        enabled: true,
        intervalMs: 60_000,
        shape: 'count',
        pauseWhenHidden: true,
      });
      await act(async () => {});
      expect(apiGet).not.toHaveBeenCalled();

      setVisibility('visible');
      await act(async () => {
        document.dispatchEvent(new Event('visibilitychange'));
      });
      await waitFor(() => expect(latest).toBe(2));
      unmount();
    });

    it('بلا المعامل يبقى السلوك القائم (يجلب حتى بخفاء التبويب)', async () => {
      apiGet.mockResolvedValue({ data: { count: 3 } });
      setVisibility('hidden');
      const { unmount } = renderProbe('/forum/unread-count', {
        enabled: true,
        shape: 'count',
      });
      await waitFor(() => expect(latest).toBe(3));
      unmount();
    });
  });
});
