import type { ForumMessageDto } from '../../types';
import MessageBubble from '../../components/forum/MessageBubble';
import PinnedBanner from '../../components/forum/PinnedBanner';

export interface ForumStreamRow {
  key: string;
  label: string | null;
  message: ForumMessageDto;
}

interface ForumStreamProps {
  pinned: ForumMessageDto | null;
  canUnpin: boolean;
  userId?: number;
  isAdmin: boolean;
  onJumpPinned: () => void;
  onUnpin: () => void;
  loading: boolean;
  error: string;
  onRetry: () => void;
  empty: boolean;
  hasOlder: boolean;
  loadingMore: boolean;
  onLoadOlder: () => void;
  stream: ForumStreamRow[];
  highlightId: number | null;
  onCopy: (message: ForumMessageDto) => void;
  onQuote: (message: ForumMessageDto) => void;
  onEdit: (message: ForumMessageDto) => void;
  onDelete: (message: ForumMessageDto) => void;
  onTogglePin: (message: ForumMessageDto) => void;
  onShowReaders: (message: ForumMessageDto) => void;
  onJumpToQuote: (id: number) => void;
  newCount: number;
  onJumpToNew: () => void;
}

/** تيار المنتدى (مثبّتة + حالات التحميل/الخطأ/الفراغ + الرسائل + شارة الجديد). */
export function ForumStream({
  pinned,
  canUnpin,
  userId,
  isAdmin,
  onJumpPinned,
  onUnpin,
  loading,
  error,
  onRetry,
  empty,
  hasOlder,
  loadingMore,
  onLoadOlder,
  stream,
  highlightId,
  onCopy,
  onQuote,
  onEdit,
  onDelete,
  onTogglePin,
  onShowReaders,
  onJumpToQuote,
  newCount,
  onJumpToNew,
}: ForumStreamProps) {
  return (
    <>
      {pinned && (
        <PinnedBanner
          pinned={pinned}
          onJump={onJumpPinned}
          onUnpin={onUnpin}
          canUnpin={canUnpin}
          currentUserId={userId}
        />
      )}

      {loading ? (
        <div aria-busy="true" aria-label="جارِ تحميل الرسائل" className="flex flex-col gap-3">
          {[0, 1, 2].map((i) => (
            <div key={i} className="motion-safe:animate-pulse rounded-2xl border border-gray-200 bg-white p-3">
              <div className="h-3 w-1/3 rounded bg-gray-200" />
              <div className="mt-2 h-4 w-3/4 rounded bg-gray-100" />
            </div>
          ))}
        </div>
      ) : error ? (
        <div role="alert" className="rounded-xl border border-danger-200 bg-danger-50 px-4 py-6 text-center">
          <p className="text-sm font-bold text-danger-700">{error}</p>
          <button
            type="button"
            onClick={onRetry}
            className="mt-3 rounded-lg bg-danger-600 px-4 py-2 min-h-11 text-sm font-bold text-white focus-visible:ring-2 focus-visible:ring-danger-600 focus-visible:ring-offset-2"
          >
            إعادة المحاولة
          </button>
        </div>
      ) : empty ? (
        <div className="rounded-xl border border-gray-200 bg-white px-4 py-10 text-center">
          <p className="text-sm text-gray-600">لا رسائل بعد — كن أول من يكتب…</p>
        </div>
      ) : (
        <div role="log" aria-live="polite" aria-label="تيار رسائل المنتدى" className="flex flex-col gap-4">
          {hasOlder && (
            <div className="flex justify-center">
              <button
                type="button"
                onClick={onLoadOlder}
                disabled={loadingMore}
                className="rounded-full border border-gray-300 bg-white px-4 py-2 min-h-11 text-sm font-bold text-brand-800 shadow-sm disabled:opacity-50 focus-visible:ring-2 focus-visible:ring-brand-600"
              >
                {loadingMore ? 'جارِ التحميل…' : 'تحميل المزيد ↑'}
              </button>
            </div>
          )}
          {stream.map(({ key, label, message }) => (
            <div key={key} className="flex flex-col gap-2">
              {label && (
                <div className="flex justify-center">
                  <span className="rounded-full bg-gray-200 px-3 py-1 text-[11px] font-bold text-gray-600 tabular-nums">
                    {label}
                  </span>
                </div>
              )}
              <MessageBubble
                message={message}
                mine={userId === message.authorId}
                isAdmin={isAdmin}
                currentUserId={userId}
                highlighted={highlightId === message.id}
                onCopy={onCopy}
                onQuote={onQuote}
                onEdit={onEdit}
                onDelete={onDelete}
                onTogglePin={onTogglePin}
                onShowReaders={onShowReaders}
                onJumpToQuote={onJumpToQuote}
              />
            </div>
          ))}
        </div>
      )}

      {newCount > 0 && (
        <div className="sticky bottom-28 z-10 flex justify-center">
          <button
            type="button"
            onClick={onJumpToNew}
            className="rounded-full bg-brand-700 px-4 py-2.5 min-h-11 text-sm font-bold text-white shadow-lg tabular-nums focus-visible:ring-2 focus-visible:ring-brand-600 focus-visible:ring-offset-2"
          >
            {newCount} رسائل جديدة ↓
          </button>
        </div>
      )}
    </>
  );
}
