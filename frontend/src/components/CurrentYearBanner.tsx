import { useCurrentYear } from '../hooks/useCurrentYear';

/**
 * شريط رفيع يظهر أثناء جلب سنة النظام من الخادم، لمنع الاعتماد على سنة غير مؤكدة
 * في شاشات السنة الحاسمة (تدوير الأرقام، الإعادة، الوقوعات) قبل اكتمال الجلب.
 * بعد الاكتمال أو الفشل يختفي ويأخذ المكان القيمة الفعلية أو الاحتياطية.
 */
export default function CurrentYearBanner() {
  const { isLoading } = useCurrentYear();
  if (!isLoading) return null;
  return (
    <div
      role="status"
      className="text-xs text-gray-900 bg-gray-50 border-b border-gray-200 px-4 py-1.5 text-center"
    >
      جارِ تحديد سنة النظام…
    </div>
  );
}