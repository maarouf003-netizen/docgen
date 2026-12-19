import { useEffect } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api } from '../../api/client';
import { useAuth } from '../../auth/useAuth';
import { MessageBellIcon } from '../MessageBellIcon';
import {
  CORRESPONDENCE_UNSEEN_COUNT_SUFFIX,
  CORRESPONDENCE_UNSEEN_EVENT,
} from './correspondenceDisplay';

interface CorrespondenceBellProps {
  /** مسار البوابة للمندوب (يبدأ بـ /api/portal) أم المسار الرئيسي. */
  portal?: boolean;
  className?: string;
  /**
   * عدد مُغذَّى من الأب (Layout يستطلع مرة واحدة للشارة والجرس معًا) —
   * عند تمريره يتوقف الجرس عن الاستطلاع الذاتي؛ بلا تمرير يستطلع بنفسه.
   */
  count?: number;
}

/**
 * مؤشر المراسلات غير المؤكَّدة المشاهدة (أيقونة رسالة حديثة): أحمر مع عدد
 * المراسلات التي وصلت للمستخدم ولم يؤكد مشاهدتها (بأي أهمية)، ويُحدَّث كل دقيقة
 * وفورًا عند تأكيد المشاهدة أو الرد. للمحامي ورئيس القسم/الشعبة والمندوب —
 * لا يظهر للمدير/المشرف.
 */
export default function CorrespondenceBell({ portal = false, className = '', count: fedCount }: CorrespondenceBellProps) {
  const { user } = useAuth();
  const canHaveUnseen =
    user?.role === 'lawyer' || user?.role === 'head' || user?.role === 'subhead' || user?.role === 'entitymanager';
  const base = portal ? '/portal/correspondence' : '/correspondence';
  const selfPolling = canHaveUnseen && fedCount === undefined;

  // `P6-01g/20`: العدّاد الذاتي عبر `useQuery` بنفس الإيقاع (60s) والحدث،
  // ويبقى على آخر قيمة ناجحة عند فشل التحديث (مخزَّن الاستعلام لا يُمحى).
  const countQuery = useQuery({
    queryKey: ['correspondence', 'unseen-count', base],
    enabled: selfPolling,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<{ count: number }>(
        `${base}${CORRESPONDENCE_UNSEEN_COUNT_SUFFIX}`,
        { signal },
      );
      return Number(data?.count) || 0;
    },
    refetchInterval: 60_000,
  });
  const { refetch } = countQuery;
  useEffect(() => {
    if (!selfPolling) return undefined;
    const onSeenChanged = () => {
      void refetch();
    };
    window.addEventListener(CORRESPONDENCE_UNSEEN_EVENT, onSeenChanged);
    return () => window.removeEventListener(CORRESPONDENCE_UNSEEN_EVENT, onSeenChanged);
  }, [refetch, selfPolling]);

  if (!canHaveUnseen) return null;

  const count = fedCount ?? countQuery.data ?? 0;
  const hasUnseen = count > 0;
  const to = portal ? '/portal/correspondence' : '/correspondence';

  return (
    <Link
      to={to}
      aria-label={hasUnseen ? `مراسلات غير مقروءة: ${count}` : 'لا توجد مراسلات غير مقروءة'}
      className={`relative inline-flex items-center justify-center min-h-11 min-w-11 rounded-lg transition-colors ${className}`}
    >
      <MessageBellIcon className={hasUnseen ? 'w-6 h-6 text-danger-500' : 'w-6 h-6 text-brand-300'} />
      {hasUnseen && (
        <span className="absolute -top-0.5 -left-0.5 min-w-5 h-5 px-1 rounded-full bg-danger-600 border-2 border-brand-900 text-white text-[11px] font-bold flex items-center justify-center tabular-nums">
          {count > 99 ? '+99' : count}
        </span>
      )}
    </Link>
  );
}
