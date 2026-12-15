import type { CurrencyAmountDto, ManagerStatsDto } from '../../types';
import { CurrencyAmountList } from './CurrencyAmountList';
import { formatNumber } from './dashboardFormat';

interface SideItem {
  key: string;
  label: string;
  count: number;
  amounts: CurrencyAmountDto[];
}

/**
 * تفصيل «المتداول» عند نهاية الفترة حسب الصفات الخمس مع مبالغ كل صفة بعملاتها
 * (خطة §2.1/§5.1). يعتمد على `circulatingSideSplit`، ويسقط إلى التجميع القديم
 * (طالبة/للضد/إيداع) إن لم يوفّره خادم أقدم بلا كسر.
 */
export function CirculatingBreakdown({ stats }: { stats: ManagerStatsDto }) {
  const split = stats.circulatingSideSplit;
  const sides: SideItem[] = split
    ? [
        { key: 'applicant', label: 'طالبة تنفيذ', count: split.applicant?.count ?? 0, amounts: split.applicant?.amounts ?? [] },
        {
          key: 'restoration',
          label: 'طالبة ترميم',
          count: split.restoration?.count ?? 0,
          amounts: split.restoration?.amounts ?? [],
        },
        { key: 'intervener', label: 'متدخلة', count: split.intervener?.count ?? 0, amounts: split.intervener?.amounts ?? [] },
        { key: 'executed', label: 'منفذ عليها', count: split.executed?.count ?? 0, amounts: split.executed?.amounts ?? [] },
        { key: 'deposit', label: 'عرض وايداع', count: split.deposit?.count ?? 0, amounts: split.deposit?.amounts ?? [] },
      ]
    : [
        {
          key: 'applicant',
          label: 'طالبة تنفيذ/ترميم/متدخلة',
          count: Number(stats.circulatingSplit?.bankingCount ?? 0) + Number(stats.circulatingSplit?.ordinaryCount ?? 0),
          amounts: [],
        },
        {
          key: 'executed',
          label: 'منفذ عليها',
          count: Number(stats.tradingAgainstCount ?? 0),
          amounts: stats.tradingAgainstAmounts ?? [],
        },
        {
          key: 'deposit',
          label: 'عرض وايداع',
          count: Number(stats.depositTradingCount ?? 0),
          amounts: stats.depositTradingAmounts ?? [],
        },
      ];

  return (
    <section aria-label="تفصيل المتداول حسب الصفة" className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5 min-w-0">
      <div className="flex flex-wrap items-baseline justify-between gap-2 mb-3">
        <h4 className="font-bold text-gray-800">تفصيل المتداول حسب الصفة</h4>
        <span className="text-xs text-gray-500">المناب الجاري يُعدّ بالعدد دون مبالغ</span>
      </div>
      <ul className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-2 sm:gap-3">
        {sides.map((side) => (
          <li
            key={side.key}
            className="min-w-0 rounded-xl border border-gray-100 bg-gray-50/70 px-3 py-2.5"
          >
            <p className="text-xs font-medium text-gray-600 break-words">{side.label}</p>
            <p className="text-xl font-bold text-gray-900 tabular-nums mt-0.5" dir="ltr">
              {formatNumber(side.count)}
            </p>
            {side.amounts.length > 0 ? (
              <CurrencyAmountList amounts={side.amounts} />
            ) : (
              <p className="text-[11px] text-gray-400 mt-1">بلا مبالغ</p>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}
