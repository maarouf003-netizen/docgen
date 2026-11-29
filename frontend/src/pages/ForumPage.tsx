import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { dayLocalKey, formatDate } from '../utils/dates';
import type { ForumMessageDto, ForumMessagesPageDto, ForumReaderDto } from '../types';
import MessageComposer from '../components/forum/MessageComposer';
import { FORUM_BODY_MAX, loadForumDraft, saveForumDraft } from '../components/forum/forumDraft';
import { ForumStream } from './forum/ForumStream';
import ReadersDialog from '../components/forum/ReadersDialog';
import { Toast } from '../components/Toast';

const PAGE_LIMIT = 30;
const POLL_MS = 60_000;
const NEAR_BOTTOM_PX = 160;

function prefersReducedMotion(): boolean {
  return (
    typeof window !== 'undefined' &&
    typeof window.matchMedia === 'function' &&
    window.matchMedia('(prefers-reduced-motion: reduce)').matches
  );
}

/**
 * أقرب حاوية تمرير فعلية حول صفحة المنتدى: في التخطيط الحالي `main` هي التي
 * تمرّر (`overflow-y: auto`) لا نافذة العرض — فاقتصار التمرير على `window`
 * يترك التيار في أعلاه ويمنع «الانتقال للأحدث». يُعاد `null` (ويعمل بديل
 * `window`) خارج المتصفح أو في بيئة بلا حاوية ممرّرة (اختبارات jsdom).
 */
function getScrollParent(el: HTMLElement | null): HTMLElement | null {
  let node = el?.parentElement ?? null;
  while (node) {
    if (/(auto|scroll)/.test(window.getComputedStyle(node).overflowY)) return node;
    node = node.parentElement;
  }
  return null;
}

/** عنوان فاصل اليوم: اليوم / أمس / التاريخ الكامل. */
function dayLabel(key: string): string {
  const today = dayLocalKey(new Date().toISOString());
  const yesterday = dayLocalKey(new Date(Date.now() - 24 * 3_600_000).toISOString());
  if (key === today) return 'اليوم';
  if (key === yesterday) return 'أمس';
  return formatDate(key);
}

/**
 * منتدى المحامين — تيار واحد مسطّح (واتساب RTL): ذيل أولي + «تحميل المزيد»
 * للأعلى بمفتاح `Id` + استطلاع 60 ثانية للجديد (مجمّد بخفاء التبويب) +
 * تعليم القراءة عند الفتح والوصول + شريط المثبّتة. بلا بحث نصي (أُزيل بقرار
 * المالك 2026-11-05)، ومحرر الرسالة ملتصق بأسفل منطقة العرض دائمًا.
 */
export default function ForumPage() {
  const { user } = useAuth();
  const userId = user?.id;
  const isAdmin = user?.role === 'admin';

  const queryClient = useQueryClient();
  // `P6-01g/3`: الذيل الأولي والمثبّتة في مخزَّن الاستعلامات؛ الصفحات الأقدم
  // (keyset) تبقى حالة محلية تُدمَج مع الذيل لأنها إلحاق علوي وليس استبدال فلتر.
  const [olderItems, setOlderItems] = useState<ForumMessageDto[]>([]);
  const [hasOlder, setHasOlder] = useState(false);
  const [loadingMore, setLoadingMore] = useState(false);

  const [quote, setQuote] = useState<ForumMessageDto | null>(null);
  const [editing, setEditing] = useState<ForumMessageDto | null>(null);
  const [draft, setDraft] = useState<string>(() => loadForumDraft());
  const [sending, setSending] = useState(false);
  const [formError, setFormError] = useState('');

  const [readersOpen, setReadersOpen] = useState(false);
  const [readersMessage, setReadersMessage] = useState<ForumMessageDto | null>(null);
  const [readers, setReaders] = useState<ForumReaderDto[]>([]);
  const [readersLoading, setReadersLoading] = useState(false);

  const [toast, setToast] = useState<{ type: 'error' | 'success'; message: string } | null>(null);
  const [highlightId, setHighlightId] = useState<number | null>(null);
  const [newCount, setNewCount] = useState(0);

  const lastMarkedRef = useRef(0);
  const rootRef = useRef<HTMLDivElement>(null);
  // حارس التركيب: تمرير مؤجَّل (إطاران) قد يصل بعد إزالة الصفحة — يُتجاهَل
  // بدل استدعاء تمرير على نافذة بلا صفحة.
  const mountedRef = useRef(false);
  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);
  // مسودة ما قبل التعديل: الكتابة أثناء التعديل تطغى على `localStorage`،
  // فتُحفَظ الأصلية هنا وتُستعاد عند الإلغاء أو بعد الحفظ (لا ضياع صامت).
  const draftBackup = useRef<string | null>(null);
  const draftRef = useRef<string>(loadForumDraft());
  const highlightTimer = useRef(0);

  const tailQuery = useQuery({
    queryKey: ['forum', 'messages'],
    queryFn: async ({ signal }) => {
      const { data } = await api.get<ForumMessagesPageDto>('/forum/messages', {
        params: { limit: PAGE_LIMIT },
        signal,
      });
      return data;
    },
  });
  const pinnedQuery = useQuery({
    queryKey: ['forum', 'pinned'],
    queryFn: async ({ signal }) => {
      const { data } = await api.get<ForumMessageDto | ''>('/forum/pinned', { signal });
      return data === '' || data == null ? null : data;
    },
    refetchInterval: POLL_MS,
    refetchIntervalInBackground: false,
  });
  const pinned = pinnedQuery.data ?? null;
  const error = tailQuery.isError ? getApiErrorMessage(tailQuery.error) : '';
  const loading = tailQuery.isPending;
  const items = useMemo(() => {
    const merged = new Map<number, ForumMessageDto>();
    for (const m of olderItems) merged.set(m.id, m);
    for (const m of tailQuery.data?.items ?? []) merged.set(m.id, m);
    return [...merged.values()].sort((a, b) => a.id - b.id);
  }, [olderItems, tailQuery.data]);

  const itemsRef = useRef(items);
  itemsRef.current = items;

  const mergeOlderItems = useCallback((fresh: ForumMessageDto[]) => {
    setOlderItems((prev) => {
      const merged = new Map<number, ForumMessageDto>();
      for (const m of fresh) merged.set(m.id, m);
      for (const m of prev) merged.set(m.id, m);
      return [...merged.values()].sort((a, b) => a.id - b.id);
    });
  }, []);

  const updateMessageInCaches = useCallback(
    (updated: ForumMessageDto) => {
      queryClient.setQueryData<ForumMessagesPageDto>(['forum', 'messages'], (prev) =>
        prev ? { ...prev, items: prev.items.map((m) => (m.id === updated.id ? updated : m)) } : prev,
      );
      setOlderItems((prev) => prev.map((m) => (m.id === updated.id ? updated : m)));
    },
    [queryClient],
  );

  const removeMessageFromCaches = useCallback(
    (id: number) => {
      queryClient.setQueryData<ForumMessagesPageDto>(['forum', 'messages'], (prev) =>
        prev ? { ...prev, items: prev.items.filter((m) => m.id !== id) } : prev,
      );
      setOlderItems((prev) => prev.filter((m) => m.id !== id));
    },
    [queryClient],
  );

  const appendMessage = useCallback(
    (message: ForumMessageDto) => {
      queryClient.setQueryData<ForumMessagesPageDto>(['forum', 'messages'], (prev) =>
        prev ? { ...prev, items: [...prev.items, message] } : prev,
      );
    },
    [queryClient],
  );

  const scroller = useCallback(() => getScrollParent(rootRef.current), []);

  /** هل أقرب محتوى نهاية التيار داخل حاوية التمرير الفعلية (لا نافذة العرض)؟ */
  const isNearBottom = useCallback((): boolean => {
    const box = scroller();
    if (!box) {
      const doc = document.documentElement;
      return window.innerHeight + window.scrollY >= doc.scrollHeight - NEAR_BOTTOM_PX;
    }
    return box.scrollHeight - box.scrollTop - box.clientHeight <= NEAR_BOTTOM_PX;
  }, [scroller]);

  /** تمرير التيار إلى أحدث رسالة داخل حاوية التمرير الفعلية. */
  const scrollToBottom = useCallback(
    (smooth: boolean): void => {
      if (!mountedRef.current) return;
      const box = scroller();
      if (box) {
        box.scrollTo({ top: box.scrollHeight, behavior: smooth ? 'smooth' : 'auto' });
        return;
      }
      window.scrollTo({
        top: document.documentElement.scrollHeight,
        behavior: smooth ? 'smooth' : 'auto',
      });
    },
    [scroller],
  );

  /**
   * تمرير مؤجَّل إطارين: الإطار الأول قد يسبق تثبيت DOM للرسائل الجديدة
   * (فيُقاس الارتفاع القديم)، والثاني يضمن قياس التيار بعد الرسم.
   */
  const scheduleScrollToBottom = useCallback(
    (smooth: boolean): void => {
      requestAnimationFrame(() => {
        requestAnimationFrame(() => scrollToBottom(smooth));
      });
    },
    [scrollToBottom],
  );

  const markRead = useCallback(async (upToId: number) => {
    if (upToId <= lastMarkedRef.current) return;
    lastMarkedRef.current = upToId;
    try {
      await api.post('/forum/read', { upToMessageId: upToId });
    } catch {
      // فشل التوثيق لا يكسر التيار — الشارة تبقى على آخر قيمة معروفة.
      lastMarkedRef.current = 0;
    }
  }, []);

  // الذيل الأولي — يمرّر للأسفل ويوثّق القراءة مرة واحدة بعد أول وصول.
  const initializedRef = useRef(false);
  useEffect(() => {
    const tail = tailQuery.data;
    if (!tail) return;
    if (!initializedRef.current) {
      initializedRef.current = true;
      setHasOlder(tail.hasOlder);
      setNewCount(0);
      const max = tail.items.reduce((m, x) => Math.max(m, x.id), 0);
      if (max > 0) void markRead(max);
      scheduleScrollToBottom(!prefersReducedMotion());
    }
  }, [tailQuery.data, markRead, scheduleScrollToBottom]);

  // استطلاع الجديد كل دقيقة (مجمّد بخفاء التبويب) + فوري عند الظهور.
  const refetchPinned = pinnedQuery.refetch;
  useEffect(() => {
    const poll = async () => {
      if (typeof document !== 'undefined' && document.visibilityState === 'hidden') return;
      const current = itemsRef.current;
      if (current.length === 0) return;
      const lastId = current[current.length - 1].id;
      try {
        const r = await api.get<ForumMessagesPageDto>('/forum/messages', {
          params: { limit: PAGE_LIMIT, after: lastId },
        });
        if (r.data.items.length === 0) return;
        // المثبّتة قد تتغير عن بُعد (تثبيت/إسقاط/حذف) — تُحدَّث مع كل استطلاع.
        void refetchPinned();
        const known = new Set(current.map((m) => m.id));
        const fresh = r.data.items.filter((m) => !known.has(m.id));
        if (fresh.length > 0) {
          queryClient.setQueryData<ForumMessagesPageDto>(['forum', 'messages'], (prev) =>
            prev ? { ...prev, items: [...prev.items, ...fresh] } : prev,
          );
        }
        const max = r.data.items.reduce((m, x) => Math.max(m, x.id), lastId);
        if (isNearBottom()) {
          scheduleScrollToBottom(!prefersReducedMotion());
          void markRead(max);
        } else {
          setNewCount((n) => n + fresh.length);
          void markRead(max);
        }
      } catch {
        /* الاستطلاع يبقى صامتًا — الشارة والزر اليدوي يغطيان الفشل. */
      }
    };
    const timer = window.setInterval(poll, POLL_MS);
    const onVisible = () => {
      if (document.visibilityState === 'visible') void poll();
    };
    document.addEventListener('visibilitychange', onVisible);
    return () => {
      window.clearInterval(timer);
      document.removeEventListener('visibilitychange', onVisible);
    };
  }, [markRead, refetchPinned, isNearBottom, scheduleScrollToBottom, queryClient]);

  useEffect(() => () => window.clearTimeout(highlightTimer.current), []);

  const flashHighlight = useCallback((id: number) => {
    setHighlightId(id);
    window.clearTimeout(highlightTimer.current);
    highlightTimer.current = window.setTimeout(() => setHighlightId(null), 2500);
  }, []);

  const jumpToMessage = useCallback(
    async (id: number) => {
      const el = document.getElementById(`forum-message-${id}`);
      if (el) {
        el.scrollIntoView({
          block: 'center',
          behavior: prefersReducedMotion() ? 'auto' : 'smooth',
        });
        flashHighlight(id);
        return;
      }
      // خارج النافذة المحمّلة: مطاردة محدودة للأعلى حتى العثور أو النفاد.
      let attempts = 0;
      let oldest: number | undefined = itemsRef.current[0]?.id;
      let found = false;
      setLoadingMore(true);
      try {
        while (!found && oldest !== undefined && attempts < 5) {
          attempts += 1;
          const r = await api.get<ForumMessagesPageDto>('/forum/messages', {
            params: { limit: PAGE_LIMIT, before: oldest },
          });
          // نسخة محلية قبل الإغلاق: `r` الموعودة داخل الحلقة لا تُأسر في الإغلاق مباشرة.
          const page: ForumMessagesPageDto = r.data;
          const fresh: ForumMessageDto[] = page.items;
          if (fresh.length === 0) break;
          if (fresh.some((m) => m.id === id)) found = true;
          mergeOlderItems(fresh);
          oldest = fresh[0].id;
          if (!page.hasOlder) {
            setHasOlder(false);
            break;
          }
        }
      } catch {
        setToast({ type: 'error', message: 'تعذر تحميل الرسالة المقتبسة' });
      } finally {
        setLoadingMore(false);
      }
      requestAnimationFrame(() => {
        document
          .getElementById(`forum-message-${id}`)
          ?.scrollIntoView({ block: 'center', behavior: prefersReducedMotion() ? 'auto' : 'smooth' });
        flashHighlight(id);
      });
    },
    [flashHighlight, mergeOlderItems],
  );

  const loadOlder = useCallback(async () => {
    const oldest = itemsRef.current[0]?.id;
    if (!oldest || loadingMore) return;
    setLoadingMore(true);
    const box = scroller();
    const prevHeight = box?.scrollHeight ?? document.documentElement.scrollHeight;
    try {
      const r = await api.get<ForumMessagesPageDto>('/forum/messages', {
        params: { limit: PAGE_LIMIT, before: oldest },
      });
      mergeOlderItems(r.data.items);
      setHasOlder(r.data.hasOlder);
      // تثبيت موضع التمرير بعد الإلحاق العلوي (بلا قفزة بصرية).
      requestAnimationFrame(() => {
        const nextHeight = box?.scrollHeight ?? document.documentElement.scrollHeight;
        if (box) box.scrollTop += nextHeight - prevHeight;
        else window.scrollBy(0, nextHeight - prevHeight);
      });
    } catch (err) {
      setToast({ type: 'error', message: getApiErrorMessage(err) });
    } finally {
      setLoadingMore(false);
    }
  }, [loadingMore, scroller, mergeOlderItems]);

  const handleDraftChange = useCallback((value: string) => {
    draftRef.current = value;
    setDraft(value);
    saveForumDraft(value);
  }, []);

  /** استعادة مسودة ما قبل التعديل (أو الفراغ) بعد انتهاء وضع التعديل. */
  const restorePreEditDraft = useCallback(() => {
    const backup = draftBackup.current ?? '';
    draftBackup.current = null;
    draftRef.current = backup;
    setDraft(backup);
    saveForumDraft(backup);
  }, []);

  const handleSend = useCallback(async () => {
    const text = draft.trim();
    if (!text || draft.length > FORUM_BODY_MAX || sending) return;
    setSending(true);
    setFormError('');
    try {
      if (editing) {
        const r = await api.put<ForumMessageDto>(`/forum/messages/${editing.id}`, {
          body: text,
          version: editing.version,
        });
        updateMessageInCaches(r.data);
        setEditing(null);
        restorePreEditDraft();
      } else {
        const r = await api.post<ForumMessageDto>('/forum/messages', {
          body: text,
          quotedMessageId: quote?.id ?? null,
        });
        appendMessage(r.data);
        setQuote(null);
        scheduleScrollToBottom(!prefersReducedMotion());
        void markRead(r.data.id);
        draftRef.current = '';
        setDraft('');
        saveForumDraft('');
      }
    } catch (err) {
      setFormError(getApiErrorMessage(err));
    } finally {
      setSending(false);
    }
  }, [
    draft,
    sending,
    editing,
    quote,
    markRead,
    restorePreEditDraft,
    scheduleScrollToBottom,
    updateMessageInCaches,
    appendMessage,
  ]);

  const handleCopy = useCallback(async (message: ForumMessageDto) => {
    try {
      await navigator.clipboard.writeText(message.body);
      setToast({ type: 'success', message: 'نُسخت الرسالة' });
    } catch {
      setToast({ type: 'error', message: 'تعذر النسخ — انسخ النص يدويًا' });
    }
  }, []);

  const handleDelete = useCallback(
    async (message: ForumMessageDto) => {
      if (!window.confirm('حذف هذه الرسالة نهائيًا؟ لا يمكن التراجع.')) return;
      try {
        await api.delete(`/forum/messages/${message.id}`);
        removeMessageFromCaches(message.id);
        if (pinned?.id === message.id) queryClient.setQueryData(['forum', 'pinned'], null);
      } catch (err) {
        setToast({ type: 'error', message: getApiErrorMessage(err) });
      }
    },
    [pinned, queryClient, removeMessageFromCaches],
  );

  const handleTogglePin = useCallback(async (message: ForumMessageDto) => {
    try {
      const r = await api.post<ForumMessageDto>(`/forum/messages/${message.id}/pin`);
      updateMessageInCaches(r.data);
      // الوحدانية: أي مثبتة سابقة في النافذة تسقط محليًا فورًا.
      if (r.data.isPinned) {
        queryClient.setQueryData<ForumMessagesPageDto>(['forum', 'messages'], (prev) =>
          prev
            ? {
                ...prev,
                items: prev.items.map((m) =>
                  m.id === message.id ? m : { ...m, isPinned: false },
                ),
              }
            : prev,
        );
        setOlderItems((prev) =>
          prev.map((m) => (m.id === message.id ? m : { ...m, isPinned: false })),
        );
        queryClient.setQueryData(['forum', 'pinned'], r.data);
      } else if (pinned?.id === message.id) {
        queryClient.setQueryData(['forum', 'pinned'], null);
      }
    } catch (err) {
      setToast({ type: 'error', message: getApiErrorMessage(err) });
    }
  }, [pinned, queryClient, updateMessageInCaches]);

  const handleShowReaders = useCallback(async (message: ForumMessageDto) => {
    setReadersMessage(message);
    setReaders([]);
    setReadersLoading(true);
    setReadersOpen(true);
    try {
      const r = await api.get<ForumReaderDto[]>(`/forum/messages/${message.id}/readers`);
      setReaders(r.data);
    } catch (err) {
      setToast({ type: 'error', message: getApiErrorMessage(err) });
      setReadersOpen(false);
    } finally {
      setReadersLoading(false);
    }
  }, []);

  const handleEdit = useCallback(
    (message: ForumMessageDto) => {
      // تجميد المسودة الجارية قبل تلويثها بنص التعديل (تُستعاد لاحقًا).
      if (draftBackup.current === null) draftBackup.current = draftRef.current;
      setEditing(message);
      setQuote(null);
      draftRef.current = message.body;
      setDraft(message.body);
      saveForumDraft(message.body);
      document.getElementById('forum-composer')?.focus();
    },
    [],
  );

  // فواصل الأيام فوق التيار المرتب تصاعديًا.
  const stream: { key: string; label: string | null; message: ForumMessageDto }[] = [];
  let lastDay = '';
  for (const m of items) {
    const day = dayLocalKey(m.createdAt);
    const label = day !== lastDay ? dayLabel(day) : null;
    lastDay = day;
    stream.push({ key: `${day}-${m.id}`, label, message: m });
  }

  return (
    <div ref={rootRef} className="flex min-h-full flex-col gap-3">
      <h1 className="text-xl font-bold text-gray-900 text-wrap-balance">منتدى المحامين</h1>

      <ForumStream
        pinned={pinned}
        canUnpin={isAdmin}
        userId={userId}
        isAdmin={isAdmin}
        onJumpPinned={() => pinned && void jumpToMessage(pinned.id)}
        onUnpin={() => pinned && void handleTogglePin(pinned)}
        loading={loading}
        error={error}
        onRetry={() => void tailQuery.refetch()}
        empty={items.length === 0}
        hasOlder={hasOlder}
        loadingMore={loadingMore}
        onLoadOlder={() => void loadOlder()}
        stream={stream}
        highlightId={highlightId}
        onCopy={(m) => void handleCopy(m)}
        onQuote={setQuote}
        onEdit={handleEdit}
        onDelete={(m) => void handleDelete(m)}
        onTogglePin={(m) => void handleTogglePin(m)}
        onShowReaders={(m) => void handleShowReaders(m)}
        onJumpToQuote={(id) => void jumpToMessage(id)}
        newCount={newCount}
        onJumpToNew={() => {
          setNewCount(0);
          scheduleScrollToBottom(!prefersReducedMotion());
          const max = itemsRef.current.reduce((m, x) => Math.max(m, x.id), 0);
          if (max > 0) void markRead(max);
        }}
      />

      <div className="sticky bottom-0 z-20 -mx-1 mt-auto bg-gray-100/95 pb-1 pt-1 backdrop-blur">
        {formError && (
          <div role="alert" className="mb-2 rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-xs font-bold text-red-700">
            {formError}
          </div>
        )}
        <MessageComposer
          quote={quote}
          onClearQuote={() => setQuote(null)}
          draft={draft}
          onDraftChange={handleDraftChange}
          onSend={() => void handleSend()}
          sending={sending}
          editing={editing}
          onCancelEdit={() => {
            setEditing(null);
            restorePreEditDraft();
          }}
        />
      </div>

      {readersOpen && readersMessage && (
        <ReadersDialog
          readers={readers}
          loading={readersLoading}
          onClose={() => setReadersOpen(false)}
        />
      )}
      {toast && <Toast type={toast.type} message={toast.message} onClose={() => setToast(null)} />}
    </div>
  );
}
