import { Link } from 'react-router-dom';
import type { AppealsStatsDto } from '../../types';
import { deltaPercent, formatNumber } from './dashboardFormat';
import { DeltaBadge } from './DeltaBadge';

export interface AppealsCardProps {
  appealsStats: AppealsStatsDto;
  prevAppeals?: AppealsStatsDto | null;
  drillTo?: string;
}

function appealsTotal(a: AppealsStatsDto): number {
  return (
    Number(a.pendingCount ?? 0) +
    Number(a.decidedInFavor ?? 0) +
    Number(a.decidedAgainst ?? 0) +
    Number(a.struckOffCount ?? 0)
  );
}

/**
 * بطاقة «الاستئنافات» بعرض كامل (على نمط بطاقة تفصيل المتداول حسب الصفة):
 * أربعة عدّادات ظاهرة — منظور، محسوم للصالح، محسوم للضد، ومشطوب.
 */
export function AppealsCard({ appealsStats, prevAppeals = null, drillTo }: AppealsCardProps) {
  const total = appealsTotal(appealsStats);
  const prevTotal = prevAppeals ? appealsTotal(prevAppeals) : null;
  const items = [
    { key: 'pending', label: 'منظور', value: Number(appealsStats.pendingCount ?? 0), tone: 'text-gray-900' },
    {
      key: 'inFavor',
      label: 'محسوم للصالح',
      value: Number(appealsStats.decidedInFavor ?? 0),
      tone: 'text-gray-700',
    },
    {
      key: 'against',
      label: 'محسوم للضد',
      value: Number(appealsStats.decidedAgainst ?? 0),
      tone: 'text-danger-700',
    },
    { key: 'struckOff', label: 'مشطوب', value: Number(appealsStats.struckOffCount ?? 0), tone: 'text-gray-700' },
  ];

  return (
    <section
      aria-label="الاستئنافات"
      className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5 min-w-0"
    >
      <div className="flex flex-wrap items-center justify-between gap-2 mb-3">
        <h4 className="font-bold text-gray-800">الاستئنافات</h4>
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-2xl sm:text-3xl font-bold text-gray-900 tabular-nums" dir="ltr">
            {formatNumber(total)}
          </span>
          <DeltaBadge value={deltaPercent(total, prevTotal)} />
          {drillTo ? (
            <Link
              to={drillTo}
              className="min-h-11 inline-flex items-center px-3 rounded-lg text-sm text-gray-700 hover:bg-gray-50 focus-visible:ring-2 focus-visible:ring-brand-600 font-medium"
            >
              عرض الملفات ←
            </Link>
          ) : null}
        </div>
      </div>
      <dl className="grid grid-cols-2 sm:grid-cols-4 gap-2 sm:gap-3">
        {items.map((item) => (
          <div
            key={item.key}
            className="min-w-0 rounded-xl border border-gray-100 bg-gray-50/70 px-3 py-2.5"
          >
            <dt className="text-xs font-medium text-gray-600 break-words">{item.label}</dt>
            <dd className={`text-xl font-bold tabular-nums mt-0.5 ${item.tone}`} dir="ltr">
              {formatNumber(item.value)}
            </dd>
          </div>
        ))}
      </dl>
    </section>
  );
}
