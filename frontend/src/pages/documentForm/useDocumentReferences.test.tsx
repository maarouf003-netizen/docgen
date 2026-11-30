import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { renderHook, waitFor } from '@testing-library/react';
import { QueryClientProvider } from '@tanstack/react-query';
import { api } from '../../api/client';
import { useDocumentReferences } from './useDocumentReferences';
import { createTestQueryClient } from '../../test/queryClient';
import type { AssetDto, DelegationDto } from '../../types';

vi.mock('../../api/client', () => ({
  api: { get: vi.fn() },
}));

const get = api.get as unknown as ReturnType<typeof vi.fn>;

function asset(id: number): AssetDto {
  return {
    id,
    assetKind: 'عقار',
    assetLabel: `عقار ${id}`,
    snapshotAdjusted: false,
  } as AssetDto;
}

function delegation(idAsset: number): DelegationDto {
  return {
    id: 3,
    sourceDocumentId: 1,
    assets: [
      {
        id: idAsset,
        assetKind: 'عقار',
        assetLabel: `عقار ${idAsset}`,
        snapshotAdjusted: false,
      },
    ],
  } as unknown as DelegationDto;
}

function wrapperClient() {
  const queryClient = createTestQueryClient();
  const Wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
  return Wrapper;
}

describe('useDocumentReferences — الهوية عند تبديل الملف', () => {
  beforeEach(() => {
    get.mockReset();
    get.mockImplementation((url: string) => {
      if (url === '/execution-circuits/for-lawyer') return Promise.resolve({ data: [] });
      if (url === '/documents/1/delegations') return Promise.resolve({ data: [delegation(100)] });
      if (url === '/documents/2/delegations') return Promise.resolve({ data: [] });
      if (url.endsWith('/appeals')) return Promise.resolve({ data: [] });
      return Promise.resolve({ data: [] });
    });
  });

  it('تبديل المعرّف يجلب إنابات الملف الجديد ويحدّث القفل', async () => {
    const { result, rerender } = renderHook(
      ({ id }: { id: string }) =>
        useDocumentReferences({ id, isEdit: true, assets: [asset(100)], isMirror: false }),
      { wrapper: wrapperClient(), initialProps: { id: '1' } },
    );

    await waitFor(() => expect(result.current.delegationsKnown).toBe(true));
    expect(result.current.hasLinkedMatter).toBe(true);
    expect(get).toHaveBeenCalledWith('/documents/1/delegations', expect.anything());

    rerender({ id: '2' });

    await waitFor(() =>
      expect(get).toHaveBeenCalledWith('/documents/2/delegations', expect.anything()),
    );
    await waitFor(() => expect(result.current.hasLinkedMatter).toBe(false));
  });
});
