import { useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useBadgeCount } from '../hooks/useBadgeCount';
import { api, getApiErrorMessage } from '../api/client';
import {
  SUGGESTIONS_UNREAD_ENDPOINT,
  SUGGESTIONS_UNREAD_EVENT,
} from '../components/suggestions/suggestionsDisplay';
import type { AppSuggestionDto, PagedResult } from '../types';

/** حجم صفحة صندوق المشرف — يطابق افتراضي الخلفية. */
const PER_PAGE = 20;

/**
 * صندوق اقتراحات التطوير للمشرف (`/suggestions` — دنيا لكن كاملة):
 * مرقّم الصفحات (الأحدث أولًا) مع المرسل، وتعليم المقروء.
 */
export default function SuggestionsPage() {
  const [page, setPage] = useState(1);
  const queryClient = useQueryClient();

  // `P6-01g/11` — صندوق الاقتراحات عبر `useQuery` بمفتاح يحمل الصفحة، و`keepPreviousData`
  // يُبقي الصفحة السابقة معروضة أثناء تنقّل الصفحات. التعليم عبر `useMutation` يحدّث
  // مخزَّن كل صفحات القائمة بـ`setQueriesData` (بلا إعادة جلب كاملة).
  const suggestionsQuery = useQuery({
    queryKey: ['app-suggestions', 'list', page],
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PagedResult<AppSuggestionDto>>('/app-suggestions', {
        params: { page, perPage: PER_PAGE },
        signal,
      });
      return data;
    },
    placeholderData: keepPreviousData,
  });
  const suggestions = suggestionsQuery.data?.items ?? [];
  const totalPages = suggestionsQuery.data?.totalPages ?? 0;
  const currentPage = suggestionsQuery.data?.page ?? page;
  // عدّاد إجمالي غير المقروء من الخادم (لا الصفحة المعروضة وحدها) — يُحدَّث فور
  // التعليم عبر حدث `SUGGESTIONS_UNREAD_EVENT` بدل إعادة عدّ محلي ناقص.
  const unread = useBadgeCount(SUGGESTIONS_UNREAD_ENDPOINT, {
    enabled: true,
    intervalMs: 60_000,
    eventName: SUGGESTIONS_UNREAD_EVENT,
    shape: 'count',
    pauseWhenHidden: true,
  });

  const markReadMutation = useMutation({
    mutationFn: async (id: number) => {
      await api.patch(`/app-suggestions/${id}/read`);
    },
    onSuccess: (_data, id) => {
      // كل صفحات القائمة: الصف نفسه يُعلَّم مقروءًا في أي مخزَّن يحويه.
      queryClient.setQueriesData<PagedResult<AppSuggestionDto>>(
        { queryKey: ['app-suggestions', 'list'] },
        (prev) =>
          prev
            ? { ...prev, items: prev.items.map((s) => (s.id === id ? { ...s, isRead: true } : s)) }
            : prev,
      );
      window.dispatchEvent(new Event(SUGGESTIONS_UNREAD_EVENT));
    },
  });
  const markingId = markReadMutation.isPending ? markReadMutation.variables ?? null : null;
  const error = markReadMutation.isError ? getApiErrorMessage(markReadMutation.error) : '';

  const markRead = (id: number) => markReadMutation.mutate(id);

  return (
    <div className="max-w-3xl mx-auto">
      <div className="flex items-center gap-2 mb-6">
        <h2 className="text-xl sm:text-2xl font-bold text-gray-900 text-balance">اقتراحات التطوير</h2>
        {unread > 0 ? (
          <span className="text-xs bg-danger-100 text-danger-800 rounded-full px-2 py-0.5 font-medium tabular-nums">
            {unread} غير مقروء
          </span>
        ) : null}
      </div>

      {error ? (
        <p role="alert" className="text-danger-700 text-sm bg-danger-50 border border-danger-100 rounded-xl px-3 py-2 mb-4">
          {error}
        </p>
      ) : null}

      {suggestionsQuery.isPending ? (
        <p className="text-gray-500">جارِ التحميل...</p>
      ) : suggestionsQuery.isError ? (
        <p role="alert" className="text-danger-700 text-sm">
          {getApiErrorMessage(suggestionsQuery.error)}
        </p>
      ) : suggestions.length === 0 ? (
        <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-10 text-center">
          <p className="text-gray-400 text-sm">لا اقتراحات بعد.</p>
        </div>
      ) : (
        <>
          <ul className="bg-white rounded-2xl shadow-sm border border-gray-100 divide-y divide-gray-100 overflow-hidden">
          {suggestions.map((s) => (
            <li key={s.id} className="px-4 sm:px-5 py-3.5">
              <p className="text-sm text-gray-800 break-words">{s.message}</p>
              <p className="flex flex-wrap items-center gap-x-2 gap-y-1 mt-1.5 text-xs text-gray-400">
                <span className="font-medium text-gray-600">{s.senderName ?? '—'}</span>
                <span className="tabular-nums" dir="ltr">
                  {s.createdAt.slice(0, 10)}
                </span>
                {s.isRead ? (
                  <span className="rounded-full px-2 py-0.5 font-medium bg-gray-100 text-gray-700">
                    مقروء
                  </span>
                ) : (
                  <button
                    type="button"
                    onClick={() => markRead(s.id)}
                    disabled={markingId === s.id}
                    className="min-h-11 px-3 rounded-lg border border-gray-200 hover:bg-gray-50 disabled:opacity-50 focus-visible:ring-2 focus-visible:ring-brand-600 font-medium text-gray-700"
                  >
                    {markingId === s.id ? 'جارٍ التعليم…' : 'تعليم كمقروء'}
                  </button>
                )}
              </p>
            </li>
          ))}
          </ul>
          {totalPages > 1 ? (
            <nav aria-label="صفحات الاقتراحات" className="flex items-center justify-center gap-3 mt-4">
              <button
                type="button"
                onClick={() => setPage((p) => Math.max(1, p - 1))}
                disabled={currentPage <= 1 || suggestionsQuery.isFetching}
                className="min-h-11 px-4 rounded-lg border border-gray-200 bg-white text-sm hover:bg-gray-50 disabled:opacity-50 focus-visible:ring-2 focus-visible:ring-brand-600"
              >
                السابق
              </button>
              <span className="text-sm text-gray-600 tabular-nums">
                صفحة {currentPage} من {totalPages}
              </span>
              <button
                type="button"
                onClick={() => setPage((p) => p + 1)}
                disabled={currentPage >= totalPages || suggestionsQuery.isFetching}
                className="min-h-11 px-4 rounded-lg border border-gray-200 bg-white text-sm hover:bg-gray-50 disabled:opacity-50 focus-visible:ring-2 focus-visible:ring-brand-600"
              >
                التالي
              </button>
            </nav>
          ) : null}
        </>
      )}
    </div>
  );
}
