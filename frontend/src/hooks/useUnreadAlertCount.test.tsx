import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, renderHook, waitFor } from '@testing-library/react';
import { QueryClientProvider } from '@tanstack/react-query';
import { api } from '../api/client';
import {
  ALERTS_UNREAD_SCOPE,
  UNREAD_ALERT_COUNT_QUERY_KEY,
  useUnreadAlertCount,
} from './useUnreadAlertCount';
import { createTestQueryClient } from '../test/queryClient';

vi.mock('../api/client', () => ({
  api: { get: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

const apiGet = api.get as unknown as ReturnType<typeof vi.fn>;

function renderUnreadHook(
  enabled = true,
  queryClient = createTestQueryClient(),
) {
  const Wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
  return {
    queryClient,
    ...renderHook(() => useUnreadAlertCount(enabled), { wrapper: Wrapper }),
  };
}

describe('useUnreadAlertCount', () => {
  beforeEach(() => {
    apiGet.mockReset();
  });

  it('يطلب عدّاد النطاق الشخصي `user` عند التفعيل', async () => {
    apiGet.mockResolvedValue({ data: { count: 4 } });

    const { result } = renderUnreadHook();

    await waitFor(() => expect(result.current.data).toEqual({ count: 4 }));
    expect(apiGet).toHaveBeenCalledTimes(1);
    expect(apiGet).toHaveBeenCalledWith(
      '/alerts/unread-count',
      expect.objectContaining({ params: { scope: ALERTS_UNREAD_SCOPE } }),
    );
    expect(ALERTS_UNREAD_SCOPE).toBe('user');
    expect(UNREAD_ALERT_COUNT_QUERY_KEY).toEqual(['alerts', 'unread-count', 'user']);
  });

  it('لا يطلب شيئًا عند التعطيل', () => {
    const { result } = renderUnreadHook(false);

    expect(apiGet).not.toHaveBeenCalled();
    expect(result.current.data).toBeNull();
    expect(result.current.error).toBeNull();
  });

  it('يعرض الخطأ ويُبقي آخر بيانات معروفة عند فشل التحديث', async () => {
    apiGet
      .mockResolvedValueOnce({ data: { count: 6 } })
      .mockRejectedValueOnce(new Error('تعذر الجلب'));

    const { result } = renderUnreadHook();
    await waitFor(() => expect(result.current.data).toEqual({ count: 6 }));

    act(() => result.current.refetch());

    await waitFor(() => expect(result.current.error).toBe('تعذر الجلب'));
    expect(result.current.data).toEqual({ count: 6 });
  });

  it('يشارك المفتاح: عميل واحد لا يكرر الطلب لإعادة تركيب حديثة', async () => {
    apiGet.mockResolvedValue({ data: { count: 3 } });
    const queryClient = createTestQueryClient();
    const Wrapper = ({ children }: { children: ReactNode }) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );

    const first = renderHook(() => useUnreadAlertCount(true), { wrapper: Wrapper });
    await waitFor(() => expect(first.result.current.data).toEqual({ count: 3 }));
    expect(apiGet).toHaveBeenCalledTimes(1);
    first.unmount();

    const second = renderHook(() => useUnreadAlertCount(true), { wrapper: Wrapper });
    await waitFor(() => expect(second.result.current.data).toEqual({ count: 3 }));
    // البيانات حديثة (staleTime المشترك) ⇒ لا طلب مكرر.
    expect(apiGet).toHaveBeenCalledTimes(1);
    expect(queryClient.getQueryData(UNREAD_ALERT_COUNT_QUERY_KEY)).toEqual({ count: 3 });
  });

  it('إنقاص العدّاد بعد التعليم يتم على المفتاح نفسه في المخزَّن', async () => {
    apiGet.mockResolvedValue({ data: { count: 2 } });
    const { result, queryClient } = renderUnreadHook();
    await waitFor(() => expect(result.current.data).toEqual({ count: 2 }));

    act(() => {
      queryClient.setQueryData<{ count: number } | undefined>(
        UNREAD_ALERT_COUNT_QUERY_KEY,
        (prev) => (prev ? { count: Math.max(0, prev.count - 1) } : prev),
      );
    });
    await waitFor(() => expect(result.current.data).toEqual({ count: 1 }));

    act(() => {
      queryClient.setQueryData<{ count: number } | undefined>(
        UNREAD_ALERT_COUNT_QUERY_KEY,
        (prev) => (prev ? { count: Math.max(0, prev.count - 1) } : prev),
      );
    });
    await waitFor(() => expect(result.current.data).toEqual({ count: 0 }));
    expect(apiGet).toHaveBeenCalledTimes(1);
  });
});
