import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';

export interface UseBadgeCountOptions {
  /** تفعيل الجلب (يُربط بالدور عادةً) — عند التعطيل يبقى العدّاد صفرًا. */
  enabled: boolean;
  /** إيقاع الاستطلاع بالميلي ثانية — الافتراضي 60 ثانية (إيقاع الأجراس الحالية). */
  intervalMs?: number;
  /** حدث نافذة اختياري يعيد الجلب فورًا (الحدث بلا حمولة — يُعاد الجلب فقط). */
  eventName?: string;
  /** شكل الاستجابة: `{ count }` أو قائمة يُحتسب طولها (بلا سقف ترقيم في نقطتي الرئيس). */
  shape: 'count' | 'list';
  /**
   * إيقاف الاستطلاع بخفاء التبويب (يُستأنف فور الظهور) — افتراضيًا مغلق عمدًا
   * لعزل سلوك الدعوات القائمة؛ فعّله للعدادات الجديدة فقط.
   */
  pauseWhenHidden?: boolean;
}

/** مفتاح مستقل لكل مصدر وشكل — لا يتشارك عدّادان قيمة أحدهما. */
export function badgeCountQueryKey(endpoint: string, shape: 'count' | 'list') {
  return ['badge-count', endpoint, shape] as const;
}

/**
 * عدّاد شارة لوحات التحكم: جلب عند التركيب + استطلاع دوري + تحديث حدثي
 * اختياري، مع الاحتفاظ بآخر قيمة معروفة عند فشل التحديث (لا كسر للوحة أبدًا).
 *
 * `P6-01g/17`: مبني على `useQuery` بدل المؤقت اليدوي، مع الحفاظ الحرفي على:
 * - قيمة `0` عند التعطيل أو تبديل المصدر (لا قيمة مصدر سابق ولو لحظة).
 * - إيقاع `intervalMs` نفسه، والاستطلاع مستمر بخفاء التبويب إلا مع
 *   `pauseWhenHidden` (فيُجمَّد ولا يُصفَّر، ويُستأنف فور الظهور).
 * - بقاء آخر قيمة ناجحة عند فشل التحديث (مخزَّن الاستعلام لا يُمحى بالفشل).
 * - الاستجابة غير الصالحة (`count` سالب أو جسم ليس مصفوفة) لا تُعرض.
 */
export function useBadgeCount(endpoint: string, options: UseBadgeCountOptions): number {
  const { enabled, intervalMs = 60_000, eventName, shape, pauseWhenHidden = false } = options;
  const [hidden, setHidden] = useState(
    () =>
      pauseWhenHidden &&
      typeof document !== 'undefined' &&
      document.visibilityState === 'hidden',
  );

  useEffect(() => {
    if (!pauseWhenHidden) {
      setHidden(false);
      return undefined;
    }
    const sync = () => setHidden(document.visibilityState === 'hidden');
    sync();
    document.addEventListener('visibilitychange', sync);
    return () => document.removeEventListener('visibilitychange', sync);
  }, [pauseWhenHidden]);

  // الخفاء يجمّد الاستطلاع (لا يصفّر الشارة)؛ عودة الظهور تُفعّل الاستعلام
  // فيجلب فورًا ثم يستأنف الإيقاع — نفس سلوك المستمع اليدوي السابق.
  const active = enabled && !hidden;

  const query = useQuery({
    queryKey: badgeCountQueryKey(endpoint, shape),
    enabled: active,
    staleTime: 0,
    queryFn: async ({ signal }) => {
      if (shape === 'count') {
        const { data } = await api.get<{ count: number }>(endpoint, { signal });
        const count = data?.count;
        // الرمي لا إرجاع `null`: قيمة `null` تُخزَّن فتمحو آخر عدّاد ناجح وتُظهر
        // صفرًا كاذبًا. الرمي يُبقي البيانات السابقة في المخزَّن (نفس سلوك الخطّاف
        // القديم: «الشارة تبقى على آخر قيمة معروفة»).
        if (typeof count !== 'number' || count < 0) throw new Error('badge-count: شكل استجابة غير صالح');
        return count;
      }
      const { data } = await api.get<unknown[]>(endpoint, { signal });
      if (!Array.isArray(data)) throw new Error('badge-count: شكل استجابة غير صالح');
      return data.length;
    },
    // الاستطلاع مسؤوليتنا أعلاه (مع مراعاة الخفاء) لا `focusManager`، فحتى
    // العدادات التي تُستطلع في الخلفية تحافظ على سلوكها القديم.
    refetchInterval: intervalMs,
    refetchIntervalInBackground: true,
  });

  const { refetch } = query;
  useEffect(() => {
    if (!eventName || !active) return undefined;
    const handler = () => {
      void refetch();
    };
    window.addEventListener(eventName, handler);
    return () => window.removeEventListener(eventName, handler);
  }, [active, eventName, refetch]);

  // التعطيل الصريح يعيد الصفر حتى لو بقي مخزَّن من تفعيل سابق؛ أما الخفاء مع
  // `pauseWhenHidden` فلا يصفّر (الشارة تُجمَّد على آخر قيمة ثم تُستأنف).
  return enabled && typeof query.data === 'number' ? query.data : 0;
}
