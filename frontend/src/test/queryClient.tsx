import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import type { ReactElement } from 'react';

/** عميل اختبار معزول لكل حالة: بلا إعادة محاولة، ومخزَّن يبقى طوال الحالة. */
export function createTestQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: {
        retry: false,
        refetchOnWindowFocus: false,
        staleTime: 30_000,
        gcTime: Infinity,
      },
    },
  });
}

/**
 * يرسم مكوّنًا داخل مزوّد استعلامات معزول، ويعيد العميل للتحقق من المخزَّن/الطلبات.
 */
export function renderWithQueryClient(ui: ReactElement, queryClient = createTestQueryClient()) {
  return {
    queryClient,
    ...render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>),
  };
}

/**
 * يلفّ عنصرًا لإعادة الرسم (`rerender`) على العميل نفسه — `rerender` لا يعيد
 * تطبيق `wrapper` الممرَّر إلى `render`، فيلزم اللفّ الصريح وإلا فقد المزوّد.
 */
export function withQueryClient(queryClient: QueryClient, ui: ReactElement) {
  return <QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>;
}
