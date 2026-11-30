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
    const metrics = { lcp: 0, lcpEntries: 0, cls: 0, events: [], interactions: 0 };
    window.__perfMetrics = metrics;
    new PerformanceObserver((list) => {
      for (const entry of list.getEntries()) {
        metrics.lcp = Math.max(metrics.lcp, entry.startTime);
        metrics.lcpEntries += 1;
      }
    }).observe({ type: 'largest-contentful-paint', buffered: true });
    new PerformanceObserver((list) => {
      for (const entry of list.getEntries()) {
        if (!entry.hadRecentInput) metrics.cls += entry.value;
      }
    }).observe({ type: 'layout-shift', buffered: true });
    // Event Timing الافتراضي لا يُبلغ إلا >104ms. نخفض العتبة إلى 16ms عبر
    // `durationThreshold`، وإلا بدا INP صفرًا دائمًا (خطأ قياس لا نتيجة).
    for (const type of ['click', 'keydown', 'keyup', 'pointerup']) {
      window.addEventListener(type, () => (metrics.interactions += 1), { capture: true });
    }
    try {
      new PerformanceObserver((list) => {
        for (const entry of list.getEntries()) metrics.events.push(entry.duration);
      }).observe({ type: 'event', buffered: true, durationThreshold: 16 });
    } catch {
      // متصفح لا يدعم `durationThreshold`: يبقى INP غير مقيس لا صفرًا كاذبًا.
    }
  });

  await page.goto(URL, { waitUntil: 'networkidle' });
  await page.locator('input').first().waitFor();

  // تفاعل واحد حقيقي يقيس INP التقريبي (Event Timing): كتابة حرف في حقل الدخول.
  await page.locator('input').first().click();
  await page.keyboard.press('a');
  await page.waitForTimeout(300);

  const { lcp, lcpEntries, cls, inp, eventCount, interactions } = await page.evaluate(() => {
    const metrics = window.__perfMetrics ?? {
      lcp: 0,
      lcpEntries: 0,
      cls: 0,
      events: [],
      interactions: 0,
    };
    const events = metrics.events ?? [];
    const inp = events.length > 0 ? Math.max(...events) : null;
    return {
      lcp: metrics.lcp,
      lcpEntries: metrics.lcpEntries ?? 0,
      cls: metrics.cls,
      inp,
      eventCount: events.length,
      interactions: metrics.interactions ?? 0,
    };
  });

  if (lcpEntries === 0 || lcp <= 0) {
    throw new Error('perf-budget: لم يُقس LCP (0 مدخلات) — القياس فاشل لا «ضمن الميزانية».');
  }
  if (interactions === 0) {
    // لا تفاعل مرصود يعني قياس INP بلا أساس؛ الفشل هنا يمنع «0 تفاعل = ضمن الميزانية».
    throw new Error('perf-budget: لم يُرصد أي تفاعل — قياس INP فاشل.');
  }
  const inpMs = inp === null ? null : Math.round(inp);
  const report = {
    measuredAt: new Date().toISOString(),
    url: URL,
    budget: BUDGET,
    metrics: {
      lcpMs: Math.round(lcp),
      cls: Number(cls.toFixed(4)),
      inpMs,
    },
    // عتبة الإبلاغ 16ms؛ غياب دخول لا يعني صفرًا، بل «أقل من العتبة».
    inpNote:
      inpMs === null
        ? `لا تفاعل تجاوز 16ms (${interactions} تفاعلًا مرصودًا) — INP تحت العتبة، غير مقيس رقميًا`
        : `أُبلغ عن ${eventCount} تفاعلًا فوق 16ms`,
    withinBudget:
      lcp > 0 &&
      lcp <= BUDGET.lcpMs &&
      cls <= BUDGET.cls &&
      (inpMs === null || inpMs <= BUDGET.inpMs),
  };
  writeFileSync('dist/perf-report.json', `${JSON.stringify(report, null, 2)}\n`);
  console.log(
    `perf-budget: LCP=${report.metrics.lcpMs}ms · CLS=${report.metrics.cls} · ` +
      `INP=${inpMs === null ? '<16ms (غير مقيس رقميًا)' : `${inpMs}ms`} ` +
      `(الميزانية ${BUDGET.lcpMs}ms / ${BUDGET.cls} / ${BUDGET.inpMs}ms) — ${
        report.withinBudget ? 'ضمن الميزانية' : 'تجاوز'
      }`,
  );
  if (!report.withinBudget) process.exitCode = 1;
} finally {
  await browser?.close();
  server.kill();
}
