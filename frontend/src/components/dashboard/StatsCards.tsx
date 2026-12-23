import { Link } from 'react-router-dom';
import type { AppealsStatsDto, ManagerStatsDto } from '../../types';
import { EXEC_STATUS_DEFERRED, STATE_DRAFT } from '../../utils/documentStatus';
import { ApproximateBadge } from './ApproximateBadge';
import { CirculatingBreakdown } from './CirculatingBreakdown';
import { ContractSplit, CurrencyAmountList } from './CurrencyAmountList';
import { deltaPercent, formatNumber, periodLabel } from './dashboardFormat';
import { LawyerStatCard } from './LawyerStatCard';
import { StatsFlowCards } from './StatsFlowCards';

export interface StatsCardsProps {
  stats: ManagerStatsDto;
  prevStats: ManagerStatsDto | null;
  /** روابط «عرض الملفات» — للمحامي فقط؛ الرئيس والمدير أرقام عرض بلا تعمّق. */
  showDrillLinks: boolean;
  /** بطاقة «الاستئنافات» — تُمرر `null` لإخفائها. */
  appealsStats: AppealsStatsDto | null;
}

/**
 * الإحصاءات الجديدة (خطة §5): «إحصائية نهاية الفترة» (إجمالي بطل + متداول بطل ثانٍ
 * + تحت رفع/تريث + تفصيل الصفات الخمس) ثم «حركة الملفات» (منفذ/محال/مسجلة/استئنافات).
 * النص الإلزامي والمعادلة ظاهران دائمًا، وشارة «تقديري» وتنبيه الحالات غير المعروفة
 * بلا صفر كاذب ولا إسقاط صامت.
 */
export function StatsCards({ stats, prevStats, showDrillLinks, appealsStats }: StatsCardsProps) {
  const periodName = periodLabel(stats);
  const drill = (to: string) => (showDrillLinks ? to : undefined);
  const unknownCount = Number(stats.unknownStatusCount ?? 0);
  const splitNote = stats.precautionary
    ? 'لا يشمل تفصيل مصرفي/عادي الحجوز الاحتياطية — تُفصَّل في بطاقة «حجوز احتياطية».'
    : undefined;

  return (
    <div className="space-y-4 sm:space-y-5 min-w-0">
      <section aria-label="إحصائية نهاية الفترة" className="min-w-0">
        <div className="flex flex-wrap items-center justify-between gap-2 mb-3">
          <div className="min-w-0">
            <h3 className="text-base sm:text-lg font-bold text-gray-900 text-balance">إحصائية نهاية الفترة</h3>
            <p className="text-xs text-gray-500">
              حالة الملفات عند نهاية الفترة: <span className="font-medium text-gray-700">{periodName}</span>
            </p>
          </div>
          <ApproximateBadge
            approximatePeriod={Boolean(stats.approximatePeriod)}
            approximateStateCount={stats.approximateStateCount}
          />
        </div>

        {unknownCount > 0 ? (
          <div
            role="status"
            className="mb-3 rounded-xl border border-danger-200 bg-danger-50 px-3 py-2 text-xs text-danger-800 flex flex-wrap items-center gap-x-2 gap-y-1"
          >
            <span>
              يوجد{' '}
              <span className="font-bold tabular-nums" dir="ltr">
                {formatNumber(unknownCount)}
              </span>{' '}
              ملفًا بحالة غير معروفة — لا تُحتسب في «إجمالي الملفات» ولا في «متداول» وتحتاج إلى مراجعة.
            </span>
            {showDrillLinks ? (
              <Link
                to="/documents"
                className="min-h-11 inline-flex items-center font-semibold text-danger-700 underline focus-visible:ring-2 focus-visible:ring-danger-500 rounded px-1"
              >
                مراجعة الملفات ←
              </Link>
            ) : null}
          </div>
        ) : null}

        <div className="grid grid-cols-1 lg:grid-cols-2 gap-3 sm:gap-4">
          <LawyerStatCard
            headingAs="h4"
            hero
            title="إجمالي الملفات"
            value={Number(stats.totalFiles ?? 0)}
            delta={deltaPercent(Number(stats.totalFiles ?? 0), prevStats?.totalFiles)}
            drillTo={drill('/documents')}
            note={
              <div className="space-y-1">
                <p className="font-semibold text-gray-700">تشمل المتداول وتحت الرفع والتريث</p>
                <p className="tabular-nums text-gray-500">
                  المتداول + تحت الرفع + التريث ={' '}
                  <span dir="ltr">
                    {formatNumber(Number(stats.circulating ?? 0))} + {formatNumber(Number(stats.drafts ?? 0))} +{' '}
                    {formatNumber(Number(stats.deferred ?? 0))} = {formatNumber(Number(stats.totalFiles ?? 0))}
                  </span>
                </p>
              </div>
            }
          >
            <p className="font-medium text-gray-700 mb-1">مبالغ الملفات حسب العملة</p>
            <CurrencyAmountList amounts={stats.totalAmounts} />
          </LawyerStatCard>

          <LawyerStatCard
            headingAs="h4"
            hero
            title="متداول"
            value={Number(stats.circulating ?? 0)}
            delta={deltaPercent(Number(stats.circulating ?? 0), prevStats?.circulating)}
            drillTo={drill('/documents')}
            note={<p className="text-gray-500">يشمل المناب الجاري بالعدد دون مبالغ.</p>}
          >
            <p className="font-medium text-gray-700 mb-1">تفصيل نوع العقد (طالبة التنفيذ)</p>
            <ContractSplit split={stats.circulatingSplit} note={splitNote} />
          </LawyerStatCard>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 sm:gap-4 mt-3 sm:mt-4">
          <LawyerStatCard
            headingAs="h4"
            title="تحت رفع"
            value={Number(stats.drafts ?? 0)}
            delta={deltaPercent(Number(stats.drafts ?? 0), prevStats?.drafts)}
            drillTo={drill(`/documents?status=${encodeURIComponent(STATE_DRAFT)}`)}
          >
            <ContractSplit split={stats.draftsSplit} note={splitNote} />
          </LawyerStatCard>

          <LawyerStatCard
            headingAs="h4"
            title="تريث"
            value={Number(stats.deferred ?? 0)}
            delta={deltaPercent(Number(stats.deferred ?? 0), prevStats?.deferred)}
            drillTo={drill(`/documents?status=${encodeURIComponent(EXEC_STATUS_DEFERRED)}`)}
          >
            <ContractSplit split={stats.deferredSplit} note={splitNote} />
          </LawyerStatCard>
        </div>

        <div className="mt-3 sm:mt-4">
          <CirculatingBreakdown stats={stats} />
        </div>
      </section>

      <StatsFlowCards
        stats={stats}
        prevStats={prevStats}
        showDrillLinks={showDrillLinks}
        appealsStats={appealsStats}
      />
    </div>
  );
}
