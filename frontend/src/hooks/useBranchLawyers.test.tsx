import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, renderHook, waitFor } from '@testing-library/react';
import { QueryClientProvider } from '@tanstack/react-query';
import { api } from '../api/client';
import type { LawyerListItem } from '../types';
import {
  BRANCH_LAWYERS_QUERY_KEY,
  useBranchLawyers,
} from './useBranchLawyers';
import { createTestQueryClient } from '../test/queryClient';

vi.mock('../api/client', () => ({
  api: { get: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

const apiGet = api.get as unknown as ReturnType<typeof vi.fn>;

function lawyer(id: number): LawyerListItem {
  return {
    id,
    username: `lawyer${id}`,
    fullName: `محامٍ ${id}`,
    isActive: true,
    branchId: 1,
    branchName: 'دمشق',
  };
}

function renderLawyersHook(enabled = true, queryClient = createTestQueryClient()) {
  const Wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
  return {
    queryClient,
    ...renderHook(() => useBranchLawyers(enabled), { wrapper: Wrapper }),
  };
}

describe('useBranchLawyers', () => {
  beforeEach(() => {
    apiGet.mockReset();
  });

  it('يطلب محامي الفرع مرة واحدة ويشترك المفتاح بين مستهلكين', async () => {
    apiGet.mockResolvedValue({ data: [lawyer(2)] });
    const queryClient = createTestQueryClient();
    const Wrapper = ({ children }: { children: ReactNode }) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );

    const first = renderHook(() => useBranchLawyers(), { wrapper: Wrapper });
    await waitFor(() => expect(first.result.current.lawyers).toHaveLength(1));
    const second = renderHook(() => useBranchLawyers(), { wrapper: Wrapper });
    await waitFor(() => expect(second.result.current.lawyers).toHaveLength(1));

    expect(apiGet).toHaveBeenCalledTimes(1);
    expect(apiGet).toHaveBeenCalledWith(
      '/users/lawyers',
      expect.objectContaining({ params: { mode: 'branch' } }),
    );
    expect(queryClient.getQueryData(BRANCH_LAWYERS_QUERY_KEY)).toHaveLength(1);
  });

  it('لا يطلب شيئًا عند التعطيل', () => {
    const { result } = renderLawyersHook(false);
    expect(apiGet).not.toHaveBeenCalled();
    expect(result.current.lawyers).toEqual([]);
    expect(result.current.error).toBeNull();
  });

  it('يعرض خطأً نصيًا وإعادة المحاولة تجلب من جديد', async () => {
    apiGet
      .mockRejectedValueOnce(new Error('تعذر الجلب'))
      .mockResolvedValueOnce({ data: [lawyer(3)] });
    const { result } = renderLawyersHook();
    await waitFor(() => expect(result.current.error).toBe('تعذر الجلب'));
    expect(result.current.lawyers).toEqual([]);

    act(() => result.current.refetch());
    await waitFor(() => expect(result.current.lawyers.map((l) => l.id)).toEqual([3]));
    expect(result.current.error).toBeNull();
    expect(apiGet).toHaveBeenCalledTimes(2);
  });

  it('جسم غير مصفوفة يُعامل قائمة فارغة لا كسرًا', async () => {
    apiGet.mockResolvedValue({ data: { unexpected: true } });
    const { result } = renderLawyersHook();
    await waitFor(() => expect(apiGet).toHaveBeenCalledTimes(1));
    expect(result.current.lawyers).toEqual([]);
    expect(result.current.error).toBeNull();
  });
});
