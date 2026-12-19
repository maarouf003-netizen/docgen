import { useId } from 'react';
import type { MonthPointDto, StatsTrendMetric } from '../../types';
import {
  MONTHS,
  STATS_TREND_METRICS,
  formatNumber,
  statsTrendMetricLabel,
} from './dashboardFormat';

export interface StatsTrendProps {
  metric: StatsTrendMetric;
  onMetricChange: (metric: StatsTrendMetric) => void;
  points?: MonthPointDto[] | null;
  error?: string;
  loading?: boolean;
  year?: number | null;
}

const WIDTH = 640;
const HEIGHT = 220;
const PAD_LEFT = 38;
const PAD_RIGHT = 14;
const PAD_TOP = 14;
const PAD_BOTTOM = 30;

/**
 * رسم زمني خفيف (SVG بلا مكتبات): 12 نقطة شهرية لمقياس واحد
 * (`registered|executed|circulating`) مع مبدّل وصولي وحالات فارغة/خطأ
 * لا تُسقط آخر بيانات ناجحة. الحركة معدومة أصلًا، فالرسم يحترم
 * `prefers-reduced-motion` بطبيعته (ولا توجد `transition: all`).
 */
export function StatsTrendChart({
  metric,
  onMetricChange,
  points,
  error = '',
  loading = false,
  year,
}: StatsTrendProps) {
  const descriptionId = useId();
  const hasPoints = Array.isArray(points) && points.length > 0;
  const values = hasPoints ? points : [];
  const allZero = hasPoints && values.every((p) => p.count === 0);
  const max = Math.max(...values.map((p) => p.count), 1);
  const plotWidth = WIDTH - PAD_LEFT - PAD_RIGHT;
  const plotHeight = HEIGHT - PAD_TOP - PAD_BOTTOM;
  const step = values.length > 1 ? plotWidth / (values.length - 1) : 0;
  const coords = values.map((p, i) => ({
    x: PAD_LEFT + i * step,
    y: PAD_TOP + plotHeight - (p.count / max) * plotHeight,
    point: p,
  }));
  const path = coords
    .map((c, i) => `${i === 0 ? 'M' : 'L'}${c.x.toFixed(1)},${c.y.toFixed(1)}`)
    .join(' ');
  const areaPath = coords.length
    ? `${path} L${coords[coords.length - 1].x.toFixed(1)},${(PAD_TOP + plotHeight).toFixed(1)} L${coords[0].x.toFixed(1)},${(PAD_TOP + plotHeight).toFixed(1)} Z`
    : '';
  const total = values.reduce((sum, p) => sum + p.count, 0);
  const peak = values.reduce<MonthPointDto | null>(
    (best, p) => (best == null || p.count > best.count ? p : best),
    null,
  );
  const metricLabel = statsTrendMetricLabel(metric);
  const yearLabel = year ? String(year) : '';
  const summary = hasPoints && !allZero
    ? `الرسم الزمني لمقياس «${metricLabel}»${yearLabel ? ` في سنة ${yearLabel}` : ''}: إجمالي ${formatNumber(total)}${
        peak ? `، أعلى شهر ${MONTHS[peak.month - 1]} (${formatNumber(peak.count)})` : ''
      }.`
    : `الرسم الزمني لمقياس «${metricLabel}»${yearLabel ? ` في سنة ${yearLabel}` : ''}.`;

  return (
    <section
      aria-label="الرسم الزمني"
      className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4 sm:p-5 min-w-0"
    >
      <div className="flex flex-col sm:flex-row sm:items-center gap-3 sm:justify-between mb-4">
        <div className="min-w-0">
          <h3 className="font-bold text-gray-800 text-balance">الرسم الزمني</h3>
          <p className="text-xs text-gray-500">عدد الملفات شهريًا حسب المقياس المختار</p>
        </div>
        <div
          role="group"
          aria-label="مقياس الرسم الزمني"
          className="inline-flex flex-wrap self-start rounded-xl border border-gray-200 bg-gray-50 p-1"
        >
          {STATS_TREND_METRICS.map(({ key, label }) => (
            <button
              key={key}
              type="button"
              onClick={() => onMetricChange(key)}
              aria-pressed={metric === key}
              className={`min-h-11 px-3 rounded-lg text-sm font-medium transition-colors focus-visible:ring-2 focus-visible:ring-brand-600 ${
                metric === key ? 'bg-brand-600 text-white' : 'text-gray-600 hover:bg-white'
              }`}
            >
              {label}
            </button>
          ))}
        </div>
      </div>

      {error ? (
        hasPoints ? (
          <p
            role="status"
            className="mb-3 rounded-lg border border-warning-200 bg-warning-50 px-3 py-2 text-xs text-warning-800"
          >
            {error} — تُعرض آخر بيانات ناجحة للرسم.
          </p>
        ) : (
          <p role="alert" className="text-sm text-danger-700">
            {error}
          </p>
        )
      ) : null}

      {loading && !hasPoints ? (
        <p className="text-sm text-gray-500 motion-safe:animate-pulse">جارِ تحميل الرسم الزمني…</p>
      ) : !hasPoints && !error ? (
        <p className="text-sm text-gray-600">لا توجد بيانات للرسم الزمني في هذه السنة.</p>
      ) : allZero ? (
        <p className="text-sm text-gray-600">لا توجد حركة مسجلة لهذا المقياس في السنة المختارة.</p>
      ) : hasPoints ? (
        <figure aria-describedby={descriptionId} className="relative min-w-0">
          <svg
            viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
            className="w-full h-auto max-h-72 text-brand-600"
            role="img"
            aria-label={summary}
            focusable="false"
          >
            <title>{summary}</title>
            {[0, 0.5, 1].map((ratio) => {
              const y = PAD_TOP + plotHeight - ratio * plotHeight;
              const label = Math.round(max * ratio);
              return (
                <g key={ratio}>
                  <line
                    x1={PAD_LEFT}
                    x2={WIDTH - PAD_RIGHT}
                    y1={y}
                    y2={y}
                    stroke="currentColor"
                    strokeOpacity="0.15"
                    strokeDasharray={ratio === 0 ? undefined : '4 4'}
                  />
                  <text x={PAD_LEFT - 8} y={y + 4} textAnchor="end" fontSize="11" fill="currentColor" fillOpacity="0.65">
                    {formatNumber(label)}
                  </text>
                </g>
              );
            })}
            {coords.map((c, i) =>
              [0, 3, 6, 9].includes(i) || i === coords.length - 1 ? (
                <text
                  key={`x-${c.point.year}-${c.point.month}`}
                  x={c.x}
                  y={HEIGHT - 8}
                  textAnchor={i === 0 ? 'start' : i === coords.length - 1 ? 'end' : 'middle'}
                  fontSize="11"
                  fill="currentColor"
                  fillOpacity="0.65"
                >
                  {MONTHS[c.point.month - 1]}
                </text>
              ) : null,
            )}
            <path d={areaPath} fill="currentColor" fillOpacity="0.08" />
            <path
              d={path}
              fill="none"
              stroke="currentColor"
              strokeWidth="2.5"
              strokeLinecap="round"
              strokeLinejoin="round"
            />
            {coords.map((c) => (
              <circle
                key={`${c.point.year}-${c.point.month}`}
                cx={c.x}
                cy={c.y}
                r={c.point.count > 0 ? 3.5 : 2}
                fill={c.point.count > 0 ? 'currentColor' : '#e5e7eb'}
              >
                <title>{`${MONTHS[c.point.month - 1]} ${c.point.year}: ${formatNumber(c.point.count)}`}</title>
              </circle>
            ))}
          </svg>
          <figcaption id={descriptionId} className="sr-only">
            {summary}
          </figcaption>
          <ul className="sr-only">
            {values.map((p) => (
              <li key={`${p.year}-${p.month}`}>
                {MONTHS[p.month - 1]} {p.year}: {formatNumber(p.count)}
              </li>
            ))}
          </ul>
        </figure>
      ) : null}
    </section>
  );
}
