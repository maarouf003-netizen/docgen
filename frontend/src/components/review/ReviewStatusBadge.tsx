/** شارة حالة كتاب المطالعة: محايدة «تم الرد»، ونص تحذيري على خلفية محايدة «بانتظار رد». */
export default function ReviewStatusBadge({ isAnswered }: { isAnswered: boolean }) {
  return isAnswered ? (
    <span className="inline-flex items-center gap-1 rounded-full bg-gray-50 border border-gray-200 px-2.5 py-0.5 text-xs font-medium text-gray-700 whitespace-nowrap">
      <span className="w-1.5 h-1.5 rounded-full bg-gray-500" aria-hidden="true" />
      تم الرد
    </span>
  ) : (
    <span className="inline-flex items-center gap-1 rounded-full bg-gray-50 border border-danger-200 px-2.5 py-0.5 text-xs font-medium text-danger-700 whitespace-nowrap">
      <span className="w-1.5 h-1.5 rounded-full bg-danger-600 motion-safe:animate-pulse" aria-hidden="true" />
      بانتظار رد
    </span>
  );
}
