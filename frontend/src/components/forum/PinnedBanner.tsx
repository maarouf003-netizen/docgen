import type { ForumMessageDto } from '../../types';
import { renderMentionText } from './mentionText';
import { APP_ICONS } from '../icons/AppIcons';

/**
 * شريط الرسالة المثبّتة أعلى التيار: دبوس + خلفية مميزة + النقر يقفز للرسالة.
 * يُخفى تمامًا عند غياب المثبّتة (لا شريط فارغ).
 */
export default function PinnedBanner({
  pinned,
  onJump,
  onUnpin,
  canUnpin,
  currentUserId,
}: {
  pinned: ForumMessageDto;
  onJump: () => void;
  onUnpin: () => void;
  canUnpin: boolean;
  currentUserId?: number | null;
}) {
  return (
    <div className="flex items-center gap-2 rounded-xl border border-warning-300 bg-warning-50 px-3 py-2">
      <span aria-hidden="true" className="shrink-0 text-warning-700">
        <APP_ICONS.pin className="w-4 h-4" />
      </span>
      <button
        type="button"
        onClick={onJump}
        aria-label={`الانتقال إلى الرسالة المثبتة من ${pinned.authorName}`}
        className="min-w-0 flex-1 text-start rounded min-h-11 focus-visible:ring-2 focus-visible:ring-warning-600"
      >
        <span className="block min-w-0 text-xs font-bold text-warning-800 truncate">
          مثبّتة — {pinned.authorName}
        </span>
        <span className="block min-w-0 text-xs text-warning-900 break-words line-clamp-1">
          {renderMentionText(pinned.body, currentUserId)}
        </span>
      </button>
      {canUnpin && (
        <button
          type="button"
          onClick={onUnpin}
          aria-label="إسقاط التثبيت"
          className="shrink-0 min-h-11 min-w-11 inline-flex items-center justify-center rounded-full text-warning-700 hover:bg-warning-100 focus-visible:ring-2 focus-visible:ring-warning-600"
        >
          <span aria-hidden="true">×</span>
        </button>
      )}
    </div>
  );
}
