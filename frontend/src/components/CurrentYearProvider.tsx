import { useMemo, type ReactNode } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { CurrentYearContext, fallbackYear } from '../hooks/useCurrentYear';

/**
 * موفر سنة النظام: يجلب سنة «قرار السنة» الحالية من الخادم مرة واحدة عند التركيب
 * ويعرضها على كل المستهلكين. يبدأ بقيمة احتياطية (سنة المتصفح) فلا تتوقف الواجهة
 * على الجلب، ويُعلن حالةُ التحميل عبر CurrentYearBanner لتجنّب التقديم على سنة غير مؤكدة.
 *
 * `P6-01g/21`: عبر `useQuery` بمفتاح ثابت و`staleTime: Infinity` — يشارك المخزَّن
 * بين كل الموفرين فلا يتكرر الطلب (بديل الوعد المشترك اليدوي).
 */
export default function CurrentYearProvider({ children }: { children: ReactNode }) {
  const yearQuery = useQuery({
    queryKey: ['meta', 'current-year'],
    staleTime: Infinity,
    gcTime: Infinity,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<{ currentYear: number }>('/meta/current-year', { signal });
      return data?.currentYear ?? fallbackYear();
    },
  });

  const currentYear = yearQuery.data ?? fallbackYear();
  const isLoading = yearQuery.isPending;
  const value = useMemo(
    () => ({ currentYear, isLoading }),
    [currentYear, isLoading],
  );
  return (
    <CurrentYearContext.Provider value={value}>
      {children}
    </CurrentYearContext.Provider>
  );
}
