import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { isHeadOrSubHeadRole } from '../auth/roles';
import { formatDate } from '../utils/dates';
import type { PagedResult, ReviewLetterListItemDto } from '../types';
import CreateReviewLetterModal from '../components/review/CreateReviewLetterModal';
import ReviewStatusBadge from '../components/review/ReviewStatusBadge';
import { reviewLetterTitle } from '../components/review/reviewDisplay';

const PER_PAGE = 20;

export default function ReviewsList() {
  const { user, hasFullAccess } = useAuth();
  const isHeadOrSubHead = isHeadOrSubHeadRole(user?.role);
  const queryClient = useQueryClient();
  const [page, setPage] = useState(1);
  const [q, setQ] = useState('');
  const [createOpen, setCreateOpen] = useState(false);

  const canSeeAdministrativeBranch = hasFullAccess;
  const [administrativeBranch, setAdministrativeBranch] = useState('');

  const isLawyer = user?.role === 'lawyer';
  const branchRequired = canSeeAdministrativeBranch && !administrativeBranch.trim();

  // خيارات فلتر الفرع — طلب واحد مخزَّن للمدير/المشرف فقط (P6-01f).
  const filterOptionsQuery = useQuery({
    queryKey: ['review-letters', 'filter-options'],
    queryFn: async ({ signal }) => {
      const { data } = await api.get<{ administrativeBranches: string[] }>(
        '/review-letters/filter-options',
        { signal },
      );
      return Array.isArray(data.administrativeBranches) ? data.administrativeBranches : [];
    },
    enabled: canSeeAdministrativeBranch,
  });

  // القائمة لا تُطلب قبل اختيار الفرع للمدير/المشرف، و`keepPreviousData` يبقي
  // الصفوف السابقة أثناء تغيير الصفحة/البحث بدل وميض «لا توجد بيانات».
  const listQuery = useQuery({
    queryKey: ['review-letters', 'list', page, q.trim(), administrativeBranch.trim()],
    queryFn: async ({ signal }) => {
      const params = new URLSearchParams();
      if (q.trim()) params.set('q', q.trim());
      if (administrativeBranch.trim())
        params.set('administrativeBranch', administrativeBranch.trim());
      params.set('page', String(page));
      params.set('perPage', String(PER_PAGE));
      const { data } = await api.get<PagedResult<ReviewLetterListItemDto>>(
        `/review-letters?${params.toString()}`,
        { signal },
      );
      return data;
    },
    enabled: !branchRequired,
    // إبقاء الصفوف عند تغيير الصفحة فقط؛ عند تغيير البحث/الفرع نُظهر تحميلًا
    // بدل صفوف تنتمي إلى فلتر سابق (مخاطرة تضليل مثبتة في المراجعة).
    placeholderData: (previousData, previousQuery) => {
      const previousKey = previousQuery?.queryKey;
      if (!previousKey) return undefined;
      const [, , previousPage, previousQueryText, previousBranch] = previousKey;
      if (previousQueryText !== q.trim() || previousBranch !== administrativeBranch.trim()) {
        return undefined;
      }
      // نفس الفلتر وصفحة مختلفة ⇒ احتفظ بالصفوف حتى يصل الجديد.
      return previousPage === page ? undefined : previousData;
    },
  });

  const items = listQuery.data?.items ?? [];
  const totalCount = listQuery.data?.totalCount ?? 0;
  const loading = listQuery.isPending;
  const fetching = listQuery.isFetching;
  // خطأ إعادة الجلب لا يُخفي آخر صفوف ناجحة؛ وخطأ الجلب الأول وحده يعني «لا بيانات».
  const error = listQuery.isError ? getApiErrorMessage(listQuery.error) : '';
  const hasRows = items.length > 0;
  const administrativeBranches = filterOptionsQuery.data ?? [];
  const totalPages = Math.max(1, Math.ceil(totalCount / PER_PAGE));

  return (
    <div>
      <div className="flex items-center justify-between flex-wrap gap-3 mb-6">
        <h2 className="text-xl sm:text-2xl font-bold text-gray-900">
          {isLawyer ? 'المطالعات' : 'كتب المطالعات'}
        </h2>
        {isLawyer && (
          <button
            onClick={() => setCreateOpen(true)}
            className="bg-[#800000] hover:bg-[#9e0e0e] text-white rounded-lg px-4 py-2 text-sm min-h-11 focus:outline-none focus-visible:ring-2 focus-visible:ring-[#800000]"
          >
            + تسطير مطالعة
          </button>
        )}
      </div>

      <div className="bg-white rounded-xl shadow p-4 mb-6">
        {canSeeAdministrativeBranch && (
          <div className="mb-3">
            <label
              htmlFor="reviews-branch-filter"
              className="block text-xs font-medium text-gray-500 mb-1"
            >
              فرع الإدارة
            </label>
            <select
              id="reviews-branch-filter"
              name="reviews-branch-filter"
              aria-label="فلتر فرع الإدارة"
              value={administrativeBranch}
              onChange={(e) => {
                setAdministrativeBranch(e.target.value);
                setPage(1);
              }}
              className="w-full border border-gray-300 rounded-lg px-3 py-2 text-sm min-h-11 focus:outline-none focus:ring-2 focus:ring-emerald-500"
            >
              <option value="">اختر فرع الإدارة…</option>
              {administrativeBranches.map((b) => (
                <option key={b} value={b}>
                  {b}
                </option>
              ))}
            </select>
          </div>
        )}
        <label htmlFor="reviews-search" className="sr-only">
          بحث في كتب المطالعة
        </label>
        <input
          id="reviews-search"
          name="reviews-search"
          type="search"
          autoComplete="off"
          value={q}
          onChange={(e) => {
            setQ(e.target.value);
            setPage(1);
          }}
          placeholder="بحث برقم الكتاب، اسم المنفذ عليه، أو نص المطالعة…"
          className="w-full min-w-0 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-emerald-500"
        />
      </div>

      {error && (
        <p className="text-red-600 text-sm mb-4" role="alert">
          {hasRows ? `تعذّر تحديث القائمة: ${error}` : error}
        </p>
      )}
      {fetching && !loading && hasRows && (
        <p className="text-gray-500 text-xs mb-3" role="status">
          جارِ تحديث القائمة…
        </p>
      )}

      {branchRequired ? (
        <div className="bg-white rounded-xl shadow-sm border border-gray-100 p-8 text-center">
          <p className="text-gray-500 text-sm">
            اختر فرع الإدارة لعرض كتب المطالعات…
          </p>
        </div>
      ) : loading ? (
        <div className="text-gray-500 text-sm">جارِ التحميل…</div>
      ) : !hasRows ? (
        error ? null : (
          <div className="bg-white rounded-xl shadow-sm border border-gray-100 p-8 text-center">
            <p className="text-gray-500 text-sm">
              {q.trim() ? 'لا توجد كتب مطالعة مطابقة للبحث' : 'لا توجد كتب مطالعة بعد'}
            </p>
          </div>
        )
      ) : (
        <ul className="space-y-3">
          {items.map((item) => (
            <li key={item.id}>
              <Link
                to={`/reviews/${item.id}`}
                className="block bg-white rounded-xl border border-gray-200 shadow-sm hover:shadow-md transition-shadow p-4 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
              >
                <div className="flex items-start justify-between gap-3 flex-wrap mb-1.5">
                  <div className="flex items-center gap-2 flex-wrap min-w-0">
                    <span className="font-mono text-sm font-semibold text-emerald-800 tabular-nums" dir="ltr">
                      {item.letterNumber}
                    </span>
                    <span className="text-xs text-gray-400" aria-hidden="true">•</span>
                    <time dateTime={item.letterDate} className="text-xs text-gray-500 tabular-nums">
                      {formatDate(item.letterDate)}
                    </time>
                  </div>
                  <div className="flex items-center gap-2 flex-wrap">
                    {isLawyer && item.hasUnseenReply && (
                      <span className="inline-flex items-center gap-1 rounded-full bg-red-600 text-white px-2.5 py-0.5 text-[11px] font-bold whitespace-nowrap">
                        <span className="w-1.5 h-1.5 rounded-full bg-white motion-safe:animate-pulse" aria-hidden="true" />
                        رد جديد
                      </span>
                    )}
                    <ReviewStatusBadge isAnswered={item.isAnswered} />
                  </div>
                </div>
                <h3 className="font-semibold text-gray-800 text-sm leading-relaxed break-words">
                  {reviewLetterTitle(item.fileContext)}
                </h3>
                {!hasFullAccess && !isHeadOrSubHead && item.snippet && (
                  <p className="text-xs text-gray-500 mt-1 truncate">{item.snippet}</p>
                )}
                {(hasFullAccess || isHeadOrSubHead) && (
                  <p className="text-xs text-gray-500 mt-1">
                    سطّره: <span className="font-medium text-gray-700">{item.lawyerName}</span>
                    {' · '}
                    {item.messagesCount} رسالة
                  </p>
                )}
                {hasFullAccess && (
                  <p className="text-xs text-gray-500 mt-0.5">
                    فرع الإدارة: <span className="font-medium text-gray-700">{item.administrativeBranchName || '—'}</span>
                  </p>
                )}
              </Link>
            </li>
          ))}
        </ul>
      )}

      {totalPages > 1 && (
        <div className="flex items-center justify-center gap-4 mt-6">
          <button
            onClick={() => setPage((p) => Math.max(1, p - 1))}
            disabled={page <= 1 || fetching}
            className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 disabled:opacity-40 min-h-11"
            aria-label="الصفحة السابقة"
          >
            السابق
          </button>
          <span className="text-sm text-gray-600 tabular-nums">
            {page} / {totalPages}
          </span>
          <button
            onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
            disabled={page >= totalPages || fetching}
            className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 disabled:opacity-40 min-h-11"
            aria-label="الصفحة التالية"
          >
            التالي
          </button>
        </div>
      )}

      {createOpen && (
        <CreateReviewLetterModal
          onClose={() => setCreateOpen(false)}
          onCreated={() => {
            setPage(1);
            void queryClient.invalidateQueries({ queryKey: ['review-letters', 'list'] });
          }}
        />
      )}
    </div>
  );
}
