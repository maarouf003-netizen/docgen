import { useCallback, useMemo } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';

/**
 * النطاق الشخصي الموحّد لعدّاد غير المقروء: `user` يعني «غير المقروء لي» لكل الأدوار.
 * حُسم 2026-11-02 بعد اعتراض المالك في الاستخدام الحيّ: `received` للرئيس/الشعبة
 * كان يجمع غير المقروء لدى كل مستلمي التنبيهات، فيبقى الرقم بعد قراءة صاحب
 * الحساب لكل تنبيهاته. المجموع التجميعي يبقى ظاهرًا في عدّاد كل صف داخل «مرسلة».
 */
export const ALERTS_UNREAD_SCOPE = 'user' as const;

/**
 * مفتاح عدّاد غير المقروء — مفرد وثابت عبر اللوحة والحساب والتنبيهات، فلا
 * تكرر الصفحات الثلاث طلبًا واحدًا (`staleTime` المشترك). لا يحمل الهوية لأن
 * النطاق `user` شخصي دائمًا، والتبديل بين المستخدمين يمرّ بتسجيل خروج كامل.
 */
export const UNREAD_ALERT_COUNT_QUERY_KEY = ['alerts', 'unread-count', ALERTS_UNREAD_SCOPE] as const;

export interface UnreadAlertCount {
  count: number;
}

/** نتيجة الخطّاف: تبقى `error` نصًا جاهزًا للعرض كما كان العقد السابق. */
export interface UnreadAlertCountResult {
  data: UnreadAlertCount | null;
  error: string | null;
  refetch: () => void;
}

/**
 * عدّاد التنبيهات غير المقروءة للفاعل نفسه — hook واحد لصفحات اللوحة والحساب
 * والتنبيهات بدل تكرار الجلب في كل صفحة.
 *
 * `P6-01g/17`: مبني على `useQuery` بمفتاح مشترك. التفعيل يبقى مسؤولية كل صفحة
 * (`enabled`) لأن شروطه تختلف بحسب الدور والفرع. تعديل العدّاد فور تعليم
 * المقروء يتم عبر `queryClient.setQueryData` في صفحة التنبيهات على المفتاح
 * نفسه، بلا إعادة جلب. الفشل يُبقي آخر قيمة ناجحة في المخزَّن (لا صفر كاذب)،
 * و`error` يُترجم إلى نص العرض هنا حتى لا تتكرر الترجمة في كل مستهلك.
 */
export function useUnreadAlertCount(enabled: boolean): UnreadAlertCountResult {
  const query = useQuery({
    queryKey: UNREAD_ALERT_COUNT_QUERY_KEY,
    enabled,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<UnreadAlertCount>('/alerts/unread-count', {
        signal,
        params: { scope: ALERTS_UNREAD_SCOPE },
      });
      return data;
    },
  });
  const { refetch: queryRefetch } = query;
  const refetch = useCallback(() => {
    void queryRefetch();
  }, [queryRefetch]);
  return useMemo(
    () => ({
      data: query.data ?? null,
      error: query.isError ? getApiErrorMessage(query.error) : null,
      refetch,
    }),
    [query.data, query.isError, query.error, refetch],
  );
}
