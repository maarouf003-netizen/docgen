import { spawn } from 'node:child_process';
import { existsSync, writeFileSync } from 'node:fs';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from '@playwright/test';

/**
 * `P6-01g/19` — ميزانية أداء الواجهة: LCP/CLS/INP على بناء الإنتاج.
 *
 * يقيس صفحة الدخول (المسار الوحيد المتاح بلا مصادقة) لأنها تحمل حزمة الدخول
 * نفسها وخطّ Cairo؛ الأرقام مقارنة بميزانية معلنة لا ادعاء قياس كل صفحة.
 * لا يُشغَّل في CI (توقيت المتصفح متغيّر)؛ يُشغَّل يدويًا: `npm run perf`.
 */
const PORT = 4173;
const URL = `http://127.0.0.1:${PORT}/login`;
const BUDGET = { lcpMs: 2500, cls: 0.1, inpMs: 200 };

if (!existsSync('dist/index.html')) {
  console.error('perf-budget: dist/index.html غير موجود — شغّل `npm run build` أولًا.');
  process.exit(1);
}

const server = spawn(
  process.execPath,
  [
    'node_modules/vite/bin/vite.js',
    'preview',
    '--port',
    String(PORT),
    '--strictPort',
    '--host',
    '127.0.0.1',
  ],
  { stdio: 'ignore' },
);

async function waitForServer() {
  for (let attempt = 0; attempt < 60; attempt += 1) {
    try {
      const response = await fetch(URL);
      if (response.ok) return;
    } catch {
      /* الخادم ما زال يقلع */
    }
    await delay(500);
  }
  throw new Error('perf-budget: انتهت مهلة انتظار خادم المعاينة.');
}

let browser;
try {
  await waitForServer();
  browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });

  await page.addInitScript(() => {
    const metrics = { lcp: 0, cls: 0 };
    window.__perfMetrics = metrics;
    new PerformanceObserver((list) => {
      for (const entry of list.getEntries()) metrics.lcp = entry.startTime;
    }).observe({ type: 'largest-contentful-paint', buffered: true });
    new PerformanceObserver((list) => {
      for (const entry of list.getEntries()) {
        if (!entry.hadRecentInput) metrics.cls += entry.value;
      }
    }).observe({ type: 'layout-shift', buffered: true });
  });

  await page.goto(URL, { waitUntil: 'networkidle' });
  await page.locator('input').first().waitFor();

  // تفاعل واحد حقيقي يقيس INP التقريبي (Event Timing): كتابة حرف في حقل الدخول.
  await page.locator('input').first().click();
  await page.keyboard.press('a');
  await page.waitForTimeout(300);

  const { lcp, cls, inp, eventCount } = await page.evaluate(() => {
    const metrics = window.__perfMetrics ?? { lcp: 0, cls: 0 };
    const events = performance.getEntriesByType('event');
    const inp = events.reduce((max, entry) => Math.max(max, entry.duration ?? 0), 0);
    return { lcp: metrics.lcp, cls: metrics.cls, inp, eventCount: events.length };
  });

  const report = {
    measuredAt: new Date().toISOString(),
    url: URL,
    budget: BUDGET,
    metrics: {
      lcpMs: Math.round(lcp),
      cls: Number(cls.toFixed(4)),
      inpMs: Math.round(inp),
    },
    // Event Timing لا يُبلغ إلا التفاعلات التي تتجاوز ~16ms؛ صفرًا يعني «تحت العتبة».
    inpNote:
      eventCount === 0
        ? 'لا تفاعل تجاوز عتبة Event Timing (~16ms) — أي INP تحت العتبة'
        : `أُبلغ عن ${eventCount} تفاعلًا`,
    withinBudget: lcp <= BUDGET.lcpMs && cls <= BUDGET.cls && inp <= BUDGET.inpMs,
  };
  writeFileSync('dist/perf-report.json', `${JSON.stringify(report, null, 2)}\n`);
  console.log(
    `perf-budget: LCP=${report.metrics.lcpMs}ms · CLS=${report.metrics.cls} · INP=${report.metrics.inpMs}ms ` +
      `(الميزانية ${BUDGET.lcpMs}ms / ${BUDGET.cls} / ${BUDGET.inpMs}ms) — ${
        report.withinBudget ? 'ضمن الميزانية' : 'تجاوز'
      }`,
  );
  if (!report.withinBudget) process.exitCode = 1;
} finally {
  await browser?.close();
  server.kill();
}
