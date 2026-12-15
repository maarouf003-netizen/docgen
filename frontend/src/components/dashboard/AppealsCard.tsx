import type { AppealsStatsDto } from '../../types';
import { deltaPercent, formatNumber } from './dashboardFormat';
import { LawyerStatCard } from './LawyerStatCard';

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
 * بطاقة «الاستئنافات» (خطة §2.4/§5.1): منظور حتى نهاية الفترة،
 * محسوم للصالح/للضد، ومشطوب خلال الفترة — أربعة عدّادات ظاهرة.
 */
export function AppealsCard({ appealsStats, prevAppeals = null, drillTo }: AppealsCardProps) {
  const total = appealsTotal(appealsStats);
  const prevTotal = prevAppeals ? appealsTotal(prevAppeals) : null;

  return (
    <LawyerStatCard
      headingAs="h4"
      title="الاستئنافات"
      value={total}
      delta={deltaPercent(total, prevTotal)}
      drillTo={drillTo}
      alwaysShowDetails
      note={
        <p className="text-gray-500">
          منظور حتى نهاية الفترة، والمحسوم والمشطوب خلال الفترة.
        </p>
      }
    >
      <dl className="grid grid-cols-2 gap-2 min-w-0">
        <div className="rounded-lg bg-red-50/70 px-2 py-1.5">
          <dt className="text-gray-600">منظور</dt>
          <dd className="font-bold text-gray-900 tabular-nums" dir="ltr">
            {formatNumber(Number(appealsStats.pendingCount ?? 0))}
          </dd>
        </div>
        <div className="rounded-lg bg-emerald-50/70 px-2 py-1.5">
          <dt className="text-gray-600">محسوم للصالح</dt>
          <dd className="font-bold text-emerald-700 tabular-nums" dir="ltr">
            {formatNumber(Number(appealsStats.decidedInFavor ?? 0))}
          </dd>
        </div>
        <div className="rounded-lg bg-red-50/70 px-2 py-1.5">
          <dt className="text-gray-600">محسوم للضد</dt>
          <dd className="font-bold text-red-700 tabular-nums" dir="ltr">
            {formatNumber(Number(appealsStats.decidedAgainst ?? 0))}
          </dd>
        </div>
        <div className="rounded-lg bg-gray-100 px-2 py-1.5">
          <dt className="text-gray-600">مشطوب</dt>
          <dd className="font-bold text-gray-700 tabular-nums" dir="ltr">
            {formatNumber(Number(appealsStats.struckOffCount ?? 0))}
          </dd>
        </div>
      </dl>
    </LawyerStatCard>
  );
}
