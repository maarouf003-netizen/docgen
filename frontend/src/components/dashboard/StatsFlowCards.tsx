import type { AppealsStatsDto, CurrencyAmountDto, ManagerStatsDto } from '../../types';
import { AppealsCard } from './AppealsCard';
import { CurrencyAmountList } from './CurrencyAmountList';
import { currencyAmountsOrFallback, deltaPercent, formatNumber } from './dashboardFormat';
import { LawyerStatCard } from './LawyerStatCard';

export interface StatsFlowCardsProps {
  stats: ManagerStatsDto;
  prevStats: ManagerStatsDto | null;
  showDrillLinks: boolean;
  appealsStats: AppealsStatsDto | null;
}

function executedTotalOf(stats: ManagerStatsDto): number {
  return (
    Number(stats.settledCount ?? 0) +
    Number(stats.forcibleCount ?? 0) +
    Number(stats.executedAgainstCount ?? 0) +
    Number(stats.depositExecutedCount ?? 0)
  );
}

function AmountRow({
  label,
  count,
  amounts,
  tone = 'text-gray-700',
}: {
  label: string;
  count: number;
  amounts: CurrencyAmountDto[];
  tone?: string;
}) {
  return (
    <div className="min-w-0">
      <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
        <span className={`font-medium ${tone}`}>{label}</span>
        <span className="text-gray-500 tabular-nums" dir="ltr">
          ({formatNumber(count)})
        </span>
      </div>
      {amounts.length > 0 ? <CurrencyAmountList amounts={amounts} /> : null}
    </div>
  );
}

/**
 * بطاقات «حركة الملفات» (خطة §2.2/§5.1): منفذ وتفصيله + إنابة منفذة (عدد فقط)،
 * محال الى البداية، الملفات المسجلة ومبالغها حسب العملة/الصفة، وبطاقة الاستئنافات
 * بعرض كامل أسفلها. التفاصيل ظاهرة مباشرة (بلا طي) لأنها جوهر القراءة.
 */
export function StatsFlowCards({ stats, prevStats, showDrillLinks, appealsStats }: StatsFlowCardsProps) {
  const drill = (to: string) => (showDrillLinks ? to : undefined);
  const executed = executedTotalOf(stats);
  const prevExecuted = prevStats ? executedTotalOf(prevStats) : null;

  const settledAmounts = currencyAmountsOrFallback(
    stats.settledCollectedAmounts,
    stats.settledCollected,
  );
  const forcibleAmounts = currencyAmountsOrFallback(
    stats.forcibleCollectedAmounts,
    stats.forcibleCollected,
  );
  const againstAmounts = currencyAmountsOrFallback(
    stats.executedAgainstAmounts,
    stats.executedAgainstAmount,
  );
  const depositAmounts = currencyAmountsOrFallback(
    stats.depositExecutedAmounts,
    stats.depositExecutedAmount,
  );

  const registeredSplit = stats.registeredSplit;
  const registeredSides = registeredSplit
    ? [
        { key: 'applicant', label: 'طالبة تنفيذ', side: registeredSplit.applicant },
        { key: 'restoration', label: 'طالبة ترميم', side: registeredSplit.restoration },
        { key: 'intervener', label: 'متدخلة', side: registeredSplit.intervener },
        { key: 'executed', label: 'منفذ عليها', side: registeredSplit.executed },
        { key: 'deposit', label: 'عرض وايداع', side: registeredSplit.deposit },
      ]
    : [];

  return (
    <section aria-label="حركة الملفات" className="min-w-0">
      <h3 className="text-base sm:text-lg font-bold text-gray-900 mb-3 text-balance">حركة الملفات</h3>
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3 sm:gap-4 items-start">
        <LawyerStatCard
          headingAs="h4"
          title="منفذ"
          value={executed}
          delta={deltaPercent(executed, prevExecuted)}
          drillTo={drill('/documents/executed')}
          alwaysShowDetails
        >
          <div className="space-y-2.5">
            <AmountRow label="منفذ بالتسوية" count={Number(stats.settledCount ?? 0)} amounts={settledAmounts} />
            <AmountRow label="منفذ جبريا" count={Number(stats.forcibleCount ?? 0)} amounts={forcibleAmounts} />
            <AmountRow
              label="منفذ للضد"
              count={Number(stats.executedAgainstCount ?? 0)}
              amounts={againstAmounts}
            />
            <AmountRow
              label="عرض وايداع منفذ"
              count={Number(stats.depositExecutedCount ?? 0)}
              amounts={depositAmounts}
            />
            <div className="pt-2 border-t border-gray-100">
              <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                <span className="font-medium text-gray-700">إنابة منفذة</span>
                <span className="font-bold text-gray-900 tabular-nums" dir="ltr">
                  {formatNumber(Number(stats.delegationExecutedCount ?? 0))}
                </span>
                <span className="text-[11px] text-gray-500">عدد فقط بلا مبالغ</span>
              </div>
            </div>
          </div>
        </LawyerStatCard>

        <LawyerStatCard
          headingAs="h4"
          title="محال الى البداية"
          value={Number(stats.referredToStartCount ?? 0)}
          delta={deltaPercent(Number(stats.referredToStartCount ?? 0), prevStats?.referredToStartCount)}
          drillTo={drill('/documents/referred-to-start')}
          alwaysShowDetails
        >
          {stats.referredSplit ? (
            <div className="space-y-1.5">
              <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                <span className="font-medium text-gray-700">مصرفي</span>
                <span className="text-gray-500 tabular-nums" dir="ltr">
                  ({formatNumber(stats.referredSplit.bankingCount)})
                </span>
              </div>
              <CurrencyAmountList amounts={stats.referredSplit.bankingAmounts} />
              <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                <span className="font-medium text-gray-700">عادي</span>
                <span className="text-gray-500 tabular-nums" dir="ltr">
                  ({formatNumber(stats.referredSplit.ordinaryCount)})
                </span>
              </div>
              <CurrencyAmountList amounts={stats.referredSplit.ordinaryAmounts} />
            </div>
          ) : (
            <p className="text-gray-600">لا توجد مبالغ مسجلة</p>
          )}
        </LawyerStatCard>

        <LawyerStatCard
          headingAs="h4"
          title="الملفات المسجلة"
          value={Number(stats.registeredFiles ?? 0)}
          delta={deltaPercent(Number(stats.registeredFiles ?? 0), prevStats?.registeredFiles)}
          drillTo={drill('/documents')}
          alwaysShowDetails
          note={
            <p className="text-gray-500">
              المشطوب والمناب غير محسوبين
            </p>
          }
        >
          <div className="space-y-2">
            <CurrencyAmountList amounts={stats.registeredAmounts} />
            {registeredSides.length > 0 ? (
              <ul className="space-y-1.5">
                {registeredSides.map(({ key, label, side }) => (
                  <li key={key} className="min-w-0">
                    <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                      <span className="font-medium text-gray-700">{label}</span>
                      <span className="text-gray-500 tabular-nums" dir="ltr">
                        ({formatNumber(Number(side?.count ?? 0))})
                      </span>
                    </div>
                    {side?.amounts?.length ? <CurrencyAmountList amounts={side.amounts} /> : null}
                  </li>
                ))}
              </ul>
            ) : null}
          </div>
        </LawyerStatCard>
      </div>

      {appealsStats ? (
        <div className="mt-3 sm:mt-4">
          <AppealsCard
            appealsStats={appealsStats}
            prevAppeals={prevStats?.appeals ?? null}
            drillTo={drill('/appeals')}
          />
        </div>
      ) : null}
    </section>
  );
}
