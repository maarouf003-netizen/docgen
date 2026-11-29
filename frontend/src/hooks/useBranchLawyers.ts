import { useCallback, useMemo } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import type { LawyerListItem } from '../types';

/**
 * مفتاح محامي فرع الفاعل — مشترك بين صفحة التنبيهات ونوافذ الإسناد/النقل،
 * ففتح نافذة ثم أخرى خلال `staleTime` لا يكرر الطلب. الطلب نفسه `mode=branch`
 * وخلفيًا يُقيَّد بفرع الفاعل ودوره، فالمفتاح بلا هوية إضافية لا يخلط فروعًا.
 */
export const BRANCH_LAWYERS_QUERY_KEY = ['users', 'lawyers', 'branch'] as const;

const EMPTY_LAWYERS: LawyerListItem[] = [];

export interface BranchLawyersResult {
  lawyers: LawyerListItem[];
  isLoading: boolean;
  /** خطأ جاهز للعرض (نص) — لا صمت عند فشل الجلب. */
  error: string | null;
  refetch: () => void;
}

/**
 * `P6-01g/18`: قائمة محامي الفرع عبر `TanStack Query` بدل جلب يدوي في كل نافذة
 * على حدة. `enabled` يبقى بيد المستدعي (نافذة لا تُركَّب إلا عند
 * الفتح، وصفحة التنبيهات تُفعّلها لرئيس الفرع/الشعبة فقط).
 */
export function useBranchLawyers(enabled = true): BranchLawyersResult {
  const query = useQuery({
    queryKey: BRANCH_LAWYERS_QUERY_KEY,
    enabled,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<LawyerListItem[]>('/users/lawyers', {
        signal,
        params: { mode: 'branch' },
      });
      return Array.isArray(data) ? data : [];
    },
  });
  const { refetch: queryRefetch } = query;
  const refetch = useCallback(() => {
    void queryRefetch();
  }, [queryRefetch]);
  return useMemo(
    () => ({
      lawyers: query.data ?? EMPTY_LAWYERS,
      isLoading: query.isLoading,
      error: query.isError ? getApiErrorMessage(query.error) : null,
      refetch,
    }),
    [query.data, query.isLoading, query.isError, query.error, refetch],
  );
}
