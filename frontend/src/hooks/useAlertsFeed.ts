import { useCallback, useEffect, useMemo, useState } from 'react';
import { useInfiniteQuery, useQueryClient, type InfiniteData } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { ALERTS_PAGE_SIZE, buildAlertsCursor, readAlertsPage } from '../api/alerts';
import type { HeadAlertSummaryDto, PagedResult } from '../types';

export interface AlertsFeed {
  /** التنبيهات المحمّلة بالترتيب (الأحدث أولًا) — بلا تكرار. */
  items: HeadAlertSummaryDto[];
  /** الإجمالي من الخادم لقائمة النطاق كله (لا لعدد الصفحات المحمّلة). */
  totalCount: number;
  /**
   * آخر صفحة وصلت كانت ممتلئة **ولا نعلم** أن القائمة انتهت: قد يوجد ما بعدها.
   * (`true` لا يعني «مزيد مُثبت»، بل «قد يوجد مزيد» — والقرار النهائي لصفحة غير ممتلئة.)
   */
  hasMore: boolean;
  /**
   * اكتمل التحميل وعدد المحمّل **يتجاوز** إجمالي الخادم: صفوف غادرت الفلتر
   * (أرشفة/تعاقب/حذف) أو غيّرت مفتاح ترتيبها ⇒ قد تكون صفوف تحت المؤشر لم تُجلب.
   * ليست خطأً — إشارة إعادة تحميل. **ولا تُطلق عند نموّ القائمة**: صفوف أحدث فوق
   * المؤشر ليست مفقودة، وإشعارها عند كل تنبيه جديد يصير ضجيجًا يوميًا.
   */
  scopeDrift: boolean;
  /** تحميل الصفحة الأولى (القائمة فارغة حتى تصل). */
  isLoading: boolean;
  /** تحميل صفحة إضافية (القائمة المعروضة تبقى ظاهرة). */
  isLoadingMore: boolean;
  error: string | null;
  /**
   * الإجراء الموحّد للتذييل: يجلب الصفحة التالية عند وجود مزيد، ويعيد محاولة
   * الطلب الفاشل، أو يعيد التحميل من الأولى حين يكون الفشل حتميًا (خرق عقد
   * المؤشر، أو صفحة لم تُضف صفًا).
   */
  loadMore: () => void;
  /** يعيد التحميل من الصفحة الأولى (بعد إصدار تنبيه مثلًا). */
  reload: () => void;
  /** تعديل محلي للعناصر المحمّلة (تعليم مقروء) بلا إعادة جلب. */
  updateItems: (updater: (prev: HeadAlertSummaryDto[]) => HeadAlertSummaryDto[]) => void;
}

/** نطاق تغذية التنبيهات كما يفهمه الخادم — جزء من مفتاح الاستعلام. */
export type AlertsFeedScope = 'received' | 'sent';

/** نطاق/مرشّح الرابط الحالي — المفتاح يحمل الهوية كاملة بلا تصادم بين التبويبات. */
export function parseAlertsFeedUrl(url: string): {
  scope: AlertsFeedScope;
  archived: string;
} {
  const [path, search = ''] = url.split('?');
  const scope: AlertsFeedScope = /(^|\/)sent(\/|$)/.test(path) ? 'sent' : 'received';
  const archived = new URLSearchParams(search).get('archived') ?? 'active';
  return { scope, archived };
}

/**
 * مفتاح تغذية التنبيهات: النطاق والمرشّح فقط — فتبويب «مستلمة» و«مرسلة» لا
 * يتشاركان مخزَّنًا، والعودة لنطاق مخزَّن حديثًا لا تكرر الطلب (`staleTime` المشترك).
 */
export function alertsFeedQueryKey(url: string) {
  const { scope, archived } = parseAlertsFeedUrl(url);
  return ['alerts', 'feed', scope, archived] as const;
}

/** الصفحة الواردة مع المؤشر الذي طلبتها به — يمنع نسبة صفحة إلى نطاق آخر. */
interface LoadedPage {
  url: string;
  cursor: string | null;
  result: PagedResult<HeadAlertSummaryDto>;
}

type AlertsFeedData = InfiniteData<LoadedPage, string | null>;

/** رسالة مرتبطة بنطاقها — فلا يلتصق خطأ نطاق بنطاق آخر بعد تبديل التبويب/التصفية. */
interface ScopedMessage {
  url: string;
  message: string | null;
}

/** التراكم المحلي لنطاق واحد. */
interface FeedState {
  url: string;
  items: HeadAlertSummaryDto[];
  totalCount: number;
  hasMore: boolean;
  /**
   * صفحة مؤشر لم تُضف أي صف جديد: المؤشر لن يتقدّم، فأي محاولة أخرى تعيد نفس
   * النتيجة. تُعلن للمستخدم ويُتاح لها `reload` وحده (حارس التقدّم).
   */
  stuck: boolean;
  /** اكتمل الطلب والمحمّل يتجاوز الإجمالي — إشارة إعادة تحميل لا خطأ (انظر `AlertsFeed`). */
  scopeDrift: boolean;
}

const EMPTY_ITEMS: HeadAlertSummaryDto[] = [];

const EMPTY_FEED: FeedState = {
  url: '',
  items: EMPTY_ITEMS,
  totalCount: 0,
  hasMore: false,
  stuck: false,
  scopeDrift: false,
};

/**
 * نص إعلان توقّف التقدّم. صياغته للعرض المباشر وتذكر المخرج الفعلي (إعادة
 * التحميل) الذي يوفّره زر التذييل — لا رسالة تطلب إجراءً غير معروض.
 */
const STUCK_MESSAGE =
  'توقّف تحميل بقية التنبيهات — أعِد تحميل القائمة، وإن استمر الخطأ فأبلغ الدعم';

/**
 * يُلحق صفحة بالمحمّل ويُسقط المكررات بالمعرّف.
 *
 * التكرار غير متوقع مع مؤشر keyset (الشرط `<` صارم على `(time, id)`)، لكن
 * الإبقاء على الإسقاط يمنع مفاتيح React المكررة وصفوفًا متطابقة لو تغيّر
 * سلوك الخادم مستقبلًا. وإن لم تُضف الصفحة شيئًا تُعاد المصفوفة نفسها
 * (هوية ثابتة) بلا رندر زائد — ويقرأ المستدعي ذلك كـ«توقّف تقدّم».
 */
function appendUniqueRows(
  existing: HeadAlertSummaryDto[],
  incoming: HeadAlertSummaryDto[],
): HeadAlertSummaryDto[] {
  if (incoming.length === 0) return existing;
  const seen = new Set(existing.map((row) => row.id));
  const unique = incoming.filter((row) => {
    if (seen.has(row.id)) return false;
    seen.add(row.id);
    return true;
  });
  return unique.length === 0 ? existing : [...existing, ...unique];
}

/**
 * يطبّق صفحة واحدة على التراكم: الأولى تستبدل، والتالية تُلحق بلا تكرار.
 * دلالات `hasMore`/`stuck`/`scopeDrift` هنا هي نفسها المعتمدة في السابق حرفيًا.
 */
function applyPage(prev: FeedState, page: LoadedPage): FeedState {
  const sameScope = prev.url === page.url;
  const baseItems = sameScope ? prev.items : EMPTY_ITEMS;
  const isFirstPage = page.cursor === null;
  const items = isFirstPage
    ? page.result.items
    : appendUniqueRows(baseItems, page.result.items);
  const pageWasFull = page.result.items.length === page.result.perPage;
  const stuck = !isFirstPage && page.result.items.length > 0 && items === baseItems;
  const hasMore = pageWasFull && !stuck;
  const scopeDrift =
    !isFirstPage && !stuck && !pageWasFull && items.length > page.result.totalCount;
  if (
    sameScope &&
    prev.items === items &&
    prev.totalCount === page.result.totalCount &&
    prev.hasMore === hasMore &&
    prev.stuck === stuck &&
    prev.scopeDrift === scopeDrift
  ) {
    return prev;
  }
  return {
    url: page.url,
    items,
    totalCount: page.result.totalCount,
    hasMore,
    stuck,
    scopeDrift,
  };
}

/**
 * يعيد بناء التراكم من **كل** الصفحات المخزَّنة لنطاق — لا من الصفحة الأخيرة وحدها.
 * ضروري عند العودة إلى نطاق مخزَّن فيه أكثر من صفحة: الاعتماد على الصفحة الأخيرة
 * كان يعرض ذيل السلسلة فقط ويُخفي الصفوف الأحدث بلا إشارة.
 */
function buildFeedFromPages(url: string, pages: LoadedPage[]): FeedState {
  let state: FeedState = { ...EMPTY_FEED, url };
  for (const page of pages) state = applyPage(state, page);
  return state;
}

/** هل تضيف الصفحة صفًا جديدًا فوق الصفحات السابقة؟ (حارس التقدّم في المؤشر.) */
function pageContributes(lastPage: LoadedPage, allPages: LoadedPage[]): boolean {
  if (lastPage.result.items.length === 0) return false;
  const seen = new Set<number>();
  for (const page of allPages.slice(0, -1)) {
    for (const row of page.result.items) seen.add(row.id);
  }
  return lastPage.result.items.some((row) => !seen.has(row.id));
}

/**
 * تغذية قائمة تنبيهات بترقيم **مؤشر** (keyset) بدل الإزاحة (`offset`).
 *
 * **لماذا:** `offset` يفترض قائمة ثابتة بين الجلبين؛ إصدار تنبيه جديد في
 * الأعلى يُزيح النافذة فتعود الصفحة التالية مكررات أو فارغة (جذر `stalled`
 * السابق). المؤشر يثبّت الموضع على **آخر صف معروض فعليًا**
 * (`{lastContentChangedAt}|{id}` — `buildAlertsCursor`)، فلا يتكرر صف **أبدًا**،
 * ولا يُفقد صف لم يتغيّر مفتاح ترتيبه. (صف يُعدَّل محتواه أثناء التصفّح يرتفع
 * فوق المؤشر فيخرج من بقية الجولة حتى إعادة التحميل — فقدان مؤقت معلوم.)
 *
 * **الحالة:**
 * - الصفحة الأولى (مؤشر `null`) تستبدل المحمّل، فهي بداية سلسلة جديدة
 *   (إعادة تحميل/تغيير نطاق) — بلا تفريغ أثناء الجلب (لا وميض «لا توجد تنبيهات»).
 * - `loadMore` يطلب ما بعد آخر صف ويُلحق النتيجة.
 * - `hasMore` يُشتق من **امتلاء الصفحة الأخيرة** وحده (مع حارس التقدّم): صفحة غير
 *   ممتلئة تعني نهاية القائمة حتمًا في keyset، وصفحة ممتلئة تعني «قد يوجد مزيد».
 *   **ولا يُستعمل `totalCount` بوابةً للترقيم** لأنه عدد القائمة كلها بينما `items`
 *   تراكم تحت المؤشر فقط؛ المقارنة كانت تُوقف التحميل مبكرًا عند تقلّص القائمة
 *   (أرشفة/تعاقب/حذف بين الجلبين ⇒ صفوف صالحة لا تُجلب أبدًا) وتطلب صفحة زائدة عند
 *   نموّها. الكلفة المقبولة: طلب واحد زائد عند نهاية عددها مضاعف لحجم الصفحة.
 * - `scopeDrift` يُعلن عند نهاية السلسلة إذا **تجاوز** المحمّل الإجمالي (احتمال صفوف
 *   لم تُجلب بسبب تقلّص القائمة) — إشارة إعادة تحميل صادقة. أما نموّ الإجمالي (صفوف
 *   أحدث فوق المؤشر) فلا إشارة: لا شيء مفقود تحت المؤشر، وإشعار كل تنبيه جديد ضجيج.
 * - فشل صفحة إضافية يُبقي المعروض، ويعيد الزر محاولة **المؤشر نفسه**.
 * - **فشل حتمي** (خرق عقد صف يمنع بناء المؤشر، أو صفحة بلا أي صف جديد) لا
 *   يُعاد معه الطلب نفسه لأنه سيفشل بالنتيجة ذاتها؛ يتحول الزر إلى إعادة
 *   تحميل من الأولى، وهي المخرج الوحيد الذي يصلح الحالة.
 *
 * **لا يوجد انقطاع ترقيم بنيويًا** هنا (المؤشر لا يزيح النافذة)، لكن يبقى
 * حارس **تقدّم** واحد: صفحة بلا صف جديد تُعلن وتوقف الطلبات.
 *
 * **`P6-01g/17`:** النقل إلى `TanStack Query` لا يغيّر أي دلالة أعلاه. المفتاح
 * `['alerts','feed', scope, archived]` يحمل هوية النطاق كاملة، والمؤشر في
 * `pageParam` (صفحة أولى `null`)، والصفحات تتراكم في مخزَّن الاستعلام. التراكم
 * المعروض يبقى محليًا مربوطًا بالنطاق (`FeedState`) حتى تصل الصفحة الأولى الجديدة
 * عند `reload` — فلا تُفرَّغ القائمة أثناء إعادة التحميل.
 */
export function useAlertsFeed(url: string, { enabled }: { enabled: boolean }): AlertsFeed {
  const queryClient = useQueryClient();
  const queryKey = useMemo(() => alertsFeedQueryKey(url), [url]);

  const [feedState, setFeedState] = useState<FeedState>(EMPTY_FEED);
  // بيانات نطاق سابق لا تُعرض على نطاق جديد.
  const feed = feedState.url === url ? feedState : EMPTY_FEED;

  // خطأ المؤشر (خرق عقد الصف) منفصل عن خطأ الطلب حتى لا يمحوه جلب ناجح لاحق
  // قبل إصلاح الصف نفسه — **ومربوط بالنطاق** كبقية الحالات، فلا يظهر خطأ
  // تصفية/تبويب سابق فوق قائمة نطاق جديد سليمة.
  const [cursorErrorState, setCursorErrorState] = useState<ScopedMessage>({ url, message: null });
  const cursorError = cursorErrorState.url === url ? cursorErrorState.message : null;
  // إعادة تحميل جارية: تبقى `isLoading` صادقة حتى لو أفرغ reset المخزَّن قبل
  // بدء الطلب، فلا تومض القائمة القديمة كـ«مكتملة» في تلك اللحظة.
  const [reloading, setReloading] = useState(false);

  const query = useInfiniteQuery({
    queryKey,
    enabled,
    initialPageParam: null as string | null,
    queryFn: async ({ signal, pageParam }): Promise<LoadedPage> => {
      const response = await api.get(url, {
        signal,
        params:
          pageParam === null
            ? { pageSize: ALERTS_PAGE_SIZE }
            : { pageSize: ALERTS_PAGE_SIZE, cursor: pageParam },
      });
      return { url, cursor: pageParam, result: readAlertsPage(response.data) };
    },
    getNextPageParam: (lastPage, allPages) => {
      // البوابة الوحيدة: امتلاء الصفحة، مع حارس تقدّم (صفحة بلا صف جديد
      // تُنهي السلسلة؛ زر التذييل يحوّلها إلى إعادة تحميل معلنة).
      if (lastPage.result.items.length !== lastPage.result.perPage) return undefined;
      if (!pageContributes(lastPage, allPages)) return undefined;
      const tail = lastPage.result.items[lastPage.result.items.length - 1];
      if (!tail) return undefined;
      try {
        return buildAlertsCursor(tail);
      } catch {
        // خرق عقد الصف: يُعلن عبر `loadMore` قبل الطلب، لا مؤشر ملفّق.
        return undefined;
      }
    },
  });

  // تعطيل النطاق أثناء الجلب يُبطل الطلب فعليًا (كما كان `useCancellableRequest`
  // يفعل بإحباط المراقب): `enabled=false` وحده لا يوقف طلبًا جاريًا في TanStack.
  useEffect(() => {
    if (!enabled) void queryClient.cancelQueries({ queryKey, exact: true });
  }, [enabled, queryClient, queryKey]);

  const pages = query.data?.pages;
  const lastPage = pages && pages.length > 0 ? pages[pages.length - 1] : undefined;
  const pageCount = pages?.length ?? 0;

  // الصفحة الأولى تستبدل المحمّل، والصفحات التالية تُلحق. والاستبدال يتم عند
  // وصول الاستجابة فقط، فلا تفرغ القائمة أثناء إعادة التحميل.
  useEffect(() => {
    if (!lastPage) return;
    setFeedState((prev) =>
      prev.url === lastPage.url
        ? applyPage(prev, lastPage)
        : // نطاق جديد/عودة لنطاق مخزَّن: يُعاد البناء من كل صفحاته، وإلا عُرضت
          // الصفحة الأخيرة وحدها عند العودة إلى سلسلة من صفحتين أو أكثر.
          buildFeedFromPages(lastPage.url, pages ?? [lastPage]),
    );
    if (lastPage.cursor === null) setReloading(false);
  }, [lastPage, pages]);

  // فشل إعادة التحميل (أو تعطيل النطاق) يُنهي حالة `isLoading` الصريحة؛ وإلا
  // بقيت «جارٍ تحميل التنبيهات…» أبدًا لقائمة فارغة رغم ظهور الخطأ وزر الإعادة.
  useEffect(() => {
    if (!enabled || query.isError) setReloading(false);
  }, [enabled, query.isError]);

  const items = feed.items;
  const totalCount = feed.totalCount;
  const hasMore = feed.hasMore;
  const scopeDrift = feed.scopeDrift;
  const isLoading = pageCount === 0 && (query.isFetching || reloading);
  const isLoadingMore = pageCount > 0 && query.isFetching;
  const stuck = feed.stuck;
  const queryError =
    query.isError ? getApiErrorMessage(query.error) : null;
  // الأولوية: خرق عقد المؤشر ← فشل طلب (قابل لإعادة المحاولة) ← توقّف تقدّم.
  const error = cursorError ?? queryError ?? (stuck ? STUCK_MESSAGE : null);

  const setCursorError = useCallback(
    (message: string | null) => {
      setCursorErrorState((prev) =>
        prev.url === url && prev.message === message ? prev : { url, message },
      );
    },
    [url],
  );

  const reload = useCallback(() => {
    // لا تفريغ للعناصر هنا: القائمة المعروضة تبقى حتى تصل الصفحة الأولى الجديدة
    // (وإلا وميض «لا توجد تنبيهات» عند إعادة التحميل أمام المستخدم).
    setCursorError(null);
    setReloading(true);
    // إلغاء أي طلب صفحة جارٍ أولًا (وإلا وصلت استجابة مؤشر قديم بعد بدء
    // السلسلة الجديدة)، ثم إسقاط الصفحات المخزَّنة: `refetch` على استعلام
    // لانهائي يعيد جلب كل الصفحات القديمة، والمطلوب بداية سلسلة من الأولى فقط.
    void queryClient.cancelQueries({ queryKey, exact: true });
    void queryClient.resetQueries({ queryKey, exact: true });
  }, [queryClient, queryKey, setCursorError]);

  const loadMore = useCallback(() => {
    if (query.isFetching) return;
    // فشل حتمي (لا يتغيّر بتكرار الطلب نفسه): إعادة التحميل من الأولى هي المخرج.
    if (cursorError || stuck) {
      reload();
      return;
    }
    // فشل طلب عابر: إعادة محاولة **الطلب الحالي** نفسه — المؤشر لم يتغيّر، فلا
    // تخطّي لصفوف لم تُحمّل. بعد فشل الصفحة الأولى (أو إعادة تحميلها) لا صفحات
    // مخزَّنة، فإعادة الجلب من الأولى هي المحاولة الصحيحة نفسها.
    if (queryError) {
      if (pageCount === 0) void query.refetch();
      else void query.fetchNextPage();
      return;
    }
    if (!hasMore) return;
    const tail = items[items.length - 1];
    if (!tail) return;
    try {
      // تحقّق مسبق من عقد الصف: الخطأ هنا حتمي، فلا نرسل طلبًا سيفشل بالنتيجة
      // ذاتها (أو مؤشرًا ملفّقًا يعود 400 بلا سبب مفهوم).
      buildAlertsCursor(tail);
      setCursorError(null);
      void query.fetchNextPage();
    } catch (cause) {
      setCursorError(getApiErrorMessage(cause));
    }
  }, [
    cursorError,
    hasMore,
    items,
    pageCount,
    query,
    queryError,
    reload,
    setCursorError,
    stuck,
  ]);

  const updateItems = useCallback(
    (updater: (prev: HeadAlertSummaryDto[]) => HeadAlertSummaryDto[]) => {
      // التعديل يُكتب في **صفحات المخزَّن** أيضًا، لا في التراكم المعروض وحده:
      // العودة إلى هذا النطاق خلال `staleTime` تعيد البناء من المخزَّن، فلو بقي
      // على نسخة ما قبل `PATCH` لعاد الصف «غير مقروء» بينما شارة العدّاد منقوصة.
      queryClient.setQueryData<AlertsFeedData>(queryKey, (old) => {
        if (!old) return old;
        let changed = false;
        const pages = old.pages.map((page) => {
          if (page.url !== url) return page;
          const items = updater(page.result.items);
          if (items === page.result.items) return page;
          changed = true;
          return { ...page, result: { ...page.result, items } };
        });
        return changed ? { ...old, pages } : old;
      });
      setFeedState((prev) => {
        // تحديث نطاق آخر (تبويب لم يعد ظاهرًا) يُتجاهل: لا تُزرع فيه تعديلات
        // نطاق لم يُقرأ بعد.
        if (prev.url !== url) return prev;
        const next = updater(prev.items);
        return next === prev.items ? prev : { ...prev, items: next };
      });
    },
    [queryClient, queryKey, url],
  );

  return useMemo(
    () => ({
      items,
      totalCount,
      hasMore,
      scopeDrift,
      isLoading,
      isLoadingMore,
      error,
      loadMore,
      reload,
      updateItems,
    }),
    [
      items,
      totalCount,
      hasMore,
      scopeDrift,
      isLoading,
      isLoadingMore,
      error,
      loadMore,
      reload,
      updateItems,
    ],
  );
}

/** نوع مخزَّن التغذية — يُستخدم في الاختبارات للتحقق من شكل الصفحات. */
export type { AlertsFeedData, LoadedPage };
