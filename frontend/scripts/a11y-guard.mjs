#!/usr/bin/env node
/**
 * P6-03b — حارس الحركة والبؤرة (ثابت، بلا حزم).
 *
 * يمنع أنماطًا تُخالف قواعد الواجهة الملزمة في `AGENTS.md`:
 *  - `transition-all` / `transition: all` (يُذكر الخاصية صراحة).
 *  - حركة بلا `motion-safe:` (مثل `animate-pulse` بدل `motion-safe:animate-pulse`).
 *  - `focus:outline-none` بلا بديل تركيز مرئي في النص نفسه (`focus-visible:ring-*`
 *    أو `focus:ring-*` أو `focus-visible:outline-*`).
 *  - `type="date"` (حقول التواريخ نصية حرة بالصيغ الخمس).
 *  - تجاوزات viewport (`user-scalable=no`/`maximum-scale=1`).
 *  - غياب كتلة `prefers-reduced-motion` من `src/index.css`.
 *  - تباين أيام الشهر المجاور في تقويم المحامي على كل خلفيات البلاطة (`W12-F1-a`).
 *
 * لا يفحص الاختبارات ولا الملف المولَّد (ليست واجهة قابلة للتعديل بالمعنى المقصود).
 * كل قاعدة دالة نقية مُصدَّرة كي يثبتها `--self-test` قبل تشغيلها على المصدر.
 */
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

export const REDUCED_MOTION_MEDIA = '@media (prefers-reduced-motion: reduce)';

const CLASS_LITERAL = /`(?:[^`\\]|\\.)*`|"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'/g;

/** بادئات تعبير صالح لبدء regex — تُستخدم لتجنّب قراءة `/*` داخل regex كتعليق. */
const REGEX_PREFIX_CHARS = '(,=:[!&|?{};+-*%<>~^';
const REGEX_PREFIX_WORDS = new Set([
  'return', 'typeof', 'instanceof', 'in', 'of', 'new', 'delete', 'void',
  'throw', 'case', 'do', 'else', 'yield', 'await',
]);

/** هل تكتمل قبل `//` بادئة رابط (`https:`…)؟ عندها `//` نصّ لا تعليق. */
const URL_SCHEME_TAIL = /(?:^|[^A-Za-z0-9+.-])(?:https?|wss?|ftp|file|blob|data|tel|mailto):$/i;

/** `animate-none` أو قيمته الاعتباطية `animate-[none…]` — ليست حركة. */
function isMotionNone(motionClass) {
  return motionClass === 'animate-none' || /^animate-\[none(?:[^\]]*)\]$/.test(motionClass);
}

/** هل البادئة تحمل variant `motion-safe:` حقيقيًا (بحدود `:` لا داخل `[…]`)؟ */
function hasMotionSafeVariant(token) {
  const prefix = token.slice(0, token.lastIndexOf('animate-'));
  return /(?:^|:)motion-safe:/.test(prefix);
}

function regexCanStart(out) {
  let index = out.length - 1;
  while (index >= 0 && /\s/.test(out[index])) index -= 1;
  if (index < 0) return true;
  if (REGEX_PREFIX_CHARS.includes(out[index])) return true;
  const word = /([A-Za-z_$][A-Za-z0-9_$]*)$/.exec(out.slice(0, index + 1));
  return word !== null && REGEX_PREFIX_WORDS.has(word[1]);
}

/**
 * يزيل تعليقات JS/TS/JSX (`//`، `/* *\/`، `{/* *\/}`) قبل المسح، فلا يُنشئ مثال
 * مشروح في تعليق إيجابيةً كاذبة. ماسح خطّي يحترم: النصوص، القوالب المتداخلة
 * (`${…}`)، الروابط (`https://`) في نص JSX، و`regex` (فلا تبتلع `/*` داخله بقية
 * الملف). بلا أي regex بتكرار متداخل (CodeQL ReDoS).
 */
export function stripComments(text) {
  let out = '';
  let i = 0;
  const stack = [{ kind: 'code', braces: 0 }];
  while (i < text.length) {
    const frame = stack[stack.length - 1];
    const ch = text[i];
    const next = text[i + 1];
    if (frame.kind === 'template') {
      if (ch === '\\') {
        out += ch + (next ?? '');
        i += 2;
        continue;
      }
      if (ch === '`') {
        out += ch;
        i += 1;
        stack.pop();
        continue;
      }
      if (ch === '$' && next === '{') {
        out += '${';
        i += 2;
        stack.push({ kind: 'code', braces: 0 });
        continue;
      }
      out += ch;
      i += 1;
      continue;
    }
    if (ch === '/' && next === '/') {
      if (URL_SCHEME_TAIL.test(out)) {
        out += '//';
        i += 2;
        continue;
      }
      while (i < text.length && text[i] !== '\n') i += 1;
      continue;
    }
    if (ch === '/' && next === '*') {
      i += 2;
      while (i < text.length && !(text[i] === '*' && text[i + 1] === '/')) i += 1;
      i += 2;
      continue;
    }
    if (ch === '/' && regexCanStart(out)) {
      out += ch;
      i += 1;
      let inClass = false;
      while (i < text.length) {
        const current = text[i];
        out += current;
        if (current === '\\') {
          out += text[i + 1] ?? '';
          i += 2;
          continue;
        }
        i += 1;
        if (current === '[') inClass = true;
        else if (current === ']') inClass = false;
        else if (current === '/' && !inClass) break;
        else if (current === '\n') break;
      }
      while (i < text.length && /[a-z]/i.test(text[i])) {
        out += text[i];
        i += 1;
      }
      continue;
    }
    if (ch === '"' || ch === "'") {
      out += ch;
      i += 1;
      while (i < text.length) {
        const current = text[i];
        out += current;
        if (current === '\\') {
          out += text[i + 1] ?? '';
          i += 2;
          continue;
        }
        i += 1;
        if (current === ch) break;
      }
      continue;
    }
    if (ch === '`') {
      out += ch;
      i += 1;
      stack.push({ kind: 'template' });
      continue;
    }
    if (ch === '{') {
      frame.braces += 1;
    } else if (ch === '}') {
      // `}` يغلق تعبير `${…}` فقط عند عمق صفر داخل النص النمطي.
      if (frame.braces === 0 && stack.length > 1) {
        stack.pop();
        i += 1;
        continue;
      }
      frame.braces = Math.max(0, frame.braces - 1);
    }
    out += ch;
    i += 1;
  }
  return out;
}

/** يستخرج نصوص الأصناف المحتملة (بين علامات اقتباس) من ملف مصدر. */
export function classLiterals(text) {
  return text.match(CLASS_LITERAL) ?? [];
}

/**
 * يستخرج وسوم `<img …>` الكاملة (متعددة الأسطر) باحترام الأقواس والنصوص،
 * فلا يتوقف عند `>` داخل تعبير `{a > b ? …}`.
 * قيد معروف: `<img` داخل نص/قالب يُعدّ وسمًا (إيجابية كاذبة ظاهرة، لا تعطيل صامت).
 * @returns {string[]} نصوص الوسوم بلا الأقواس الزاوية.
 */
export function imgTagAttributes(text) {
  const tags = [];
  let index = 0;
  while (index < text.length) {
    const start = text.indexOf('<img', index);
    if (start < 0) break;
    const after = text[start + 4];
    if (after !== undefined && after !== '>' && after !== '/' && !/\s/.test(after)) {
      index = start + 4;
      continue;
    }
    let i = start + 4;
    let braces = 0;
    let quote = null;
    for (; i < text.length; i += 1) {
      const ch = text[i];
      if (quote) {
        if (ch === '\\') {
          i += 1;
        } else if (ch === quote) {
          quote = null;
        }
        continue;
      }
      if (ch === '"' || ch === "'" || ch === '`') {
        quote = ch;
      } else if (ch === '{') {
        braces += 1;
      } else if (ch === '}') {
        braces = Math.max(0, braces - 1);
      } else if (ch === '>' && braces === 0) {
        tags.push(text.slice(start + 4, i));
        i += 1;
        break;
      }
    }
    index = i > start ? i : start + 4;
  }
  return tags;
}

/** قواعد الصور على كود مُجرَّد من التعليقات سلفًا (بلا تجريد مزدوج). */
export function imageViolationsFromCode(code) {
  const violations = [];
  for (const attributes of imgTagAttributes(code)) {
    if (!/(?:^|\s)alt\s*=/.test(attributes)) {
      violations.push('img بلا alt — أضف وصفًا أو alt="" للزخرفية');
    }
    if (!/(?:^|\s)width\s*=/.test(attributes) || !/(?:^|\s)height\s*=/.test(attributes)) {
      violations.push('img بلا width/height صريحين — منع CLS');
    }
  }
  return violations;
}

/** قواعد الصور: `alt` إلزامي (فارغ للزخرفية) وأبعاد صريحة لمنع CLS. */
export function imageViolations(text) {
  return imageViolationsFromCode(stripComments(text));
}

/**
 * انتهاكات ملف مصدر واحد — دالة نقية.
 * @returns {string[]} رسائل قصيرة (بلا مسارات) ليثبتها الاختبار الذاتي.
 */
export function sourceViolations(text) {
  const violations = [];
  const code = stripComments(text);
  if (/transition-all/.test(code) || /transition:\s*all/.test(code)) {
    violations.push('transition-all ممنوع — اذكر الخاصية صراحة');
  }
  if (/\btype\s*=\s*["']date["']/.test(code)) {
    violations.push('type="date" ممنوع — حقل التاريخ نص حر بصيغة 1/8/2026');
  }

  for (const literal of classLiterals(code)) {
    const tokens = literal.slice(1, -1).split(/\s+/).filter(Boolean);
    for (const token of tokens) {
      // القوالب المتداخلة تُبقي علامات الاقتباس الداخلية ملتصقة بالكلمة — تُنزع قبل الفحص.
      const cleaned = token.replace(/^['"]+|['"]+$/g, '');
      // يلتقط `animate-*` مع أي بادئة variants (`sm:`/`hover:`/`md:hover:`) لأن
      // الحركة تبقى حركة، ويستثني `motion-safe:` (المسار الآمن) و`animate-none`.
      if (!/(?:^|:)animate-/.test(cleaned)) continue;
      const motionClass = cleaned.slice(cleaned.lastIndexOf('animate-'));
      if (isMotionNone(motionClass)) continue;
      if (!hasMotionSafeVariant(cleaned)) {
        violations.push(`حركة بلا motion-safe: (${motionClass})`);
      }
    }
    if (literal.includes('outline-none')) {
      const hasVisibleFocus = /(?:focus-visible|focus):ring-|(?:focus-visible|focus):outline-(?!none)/.test(literal);
      if (!hasVisibleFocus) {
        violations.push('outline-none بلا بديل تركيز مرئي في النص نفسه');
      }
    }
  }

  // مسح خام للقوالب المتداخلة التي لا يلتقطها استخراج النصوص المقتبسة
  // (مثل `` `a${x ? `sm:animate-pulse` : ''}` ``) — نفس القاعدة والاستثناءات.
  // تقسيم خطّي إلى «كلمات» بدل تعبير متداخل التكرار (تجنّب ReDoS).
  const rawTokens = (code.match(/[A-Za-z0-9:_[\]-]+/g) ?? []).filter((token) => token.includes('animate-'));
  for (const token of rawTokens) {
    const motionClass = token.slice(token.lastIndexOf('animate-'));
    if (isMotionNone(motionClass)) continue;
    if (!hasMotionSafeVariant(token)) {
      violations.push(`حركة بلا motion-safe: (${motionClass})`);
    }
  }

  violations.push(...imageViolationsFromCode(code));

  return [...new Set(violations)];
}

/** انتهاكات CSS: كتلة تقليل الحركة إلزامية في ملف الأنماط الجذري. */
export function cssViolations(text) {
  return text.includes(REDUCED_MOTION_MEDIA)
    ? []
    : [`src/index.css يفتقد ${REDUCED_MOTION_MEDIA}`];
}

/** انتهاكات HTML: منع تعطيل التكبير. */
export function htmlViolations(text) {
  const violations = [];
  if (/user-scalable\s*=\s*["']?no/i.test(text)) {
    violations.push('user-scalable=no ممنوع');
  }
  if (/maximum-scale\s*=\s*["']?1(?:\.0)?/i.test(text)) {
    violations.push('maximum-scale=1 ممنوع');
  }
  return violations;
}

const HEX = '(?:#[0-9a-f]{6}|#[0-9a-f]{3})';
/** الحد الأدنى لتباين النص العادي (WCAG 2.1 — مستوى AA). */
const MIN_TEXT_CONTRAST = 4.5;
const CALENDAR_SURFACE_CLASSES = ['lawyer-calendar', 'react-calendar'];
const TILE_CLASSES = ['lawyer-calendar', 'react-calendar__tile'];

/**
 * أصناف حالات بلاطة التقويم كما تُركَّب فعليًا: من `react-calendar` نفسها
 * (`--neighboringMonth`/`--weekend`/`--now`)، ومن `tileClassName` في
 * `LawyerCalendar.tsx` (`--active`/`has-reminders`/`has-urgent`)، ومن ثيم `calendar.css`
 * (`calendar-more-count` لعدّاد «+N»).
 */
const TILE_STATE_CLASSES = {
  neighboringMonth: 'react-calendar__month-view__days__day--neighboringMonth',
  weekend: 'react-calendar__month-view__days__day--weekend',
  today: 'react-calendar__tile--now',
  active: 'react-calendar__tile--active',
  hasReminders: 'has-reminders',
  hasUrgent: 'has-urgent',
};

/** عدّاد «+N» عنصر **ابن** داخل البلاطة، وليس البلاطة نفسها. */
const COUNTER_CLASS = 'calendar-more-count';

/** حالات تغيّر لون النص؛ تُقاس على كل خلفية ممكنة. */
const TILE_TEXT_STATES = [
  { label: 'يوم عادي', modifiers: [] },
  { label: 'يوم من الشهر المجاور', modifiers: ['neighboringMonth'] },
  { label: 'يوم نهاية الأسبوع', modifiers: ['weekend'] },
  { label: 'نهاية أسبوع من الشهر المجاور', modifiers: ['weekend', 'neighboringMonth'] },
  { label: 'البلاطة المختارة', modifiers: ['active'] },
  { label: 'المختارة + نهاية أسبوع', modifiers: ['active', 'weekend'] },
  { label: 'المختارة + الشهر المجاور', modifiers: ['active', 'neighboringMonth'] },
];

/** حالات تغيّر خلفية البلاطة؛ تُقاس مع كل حالة نص. */
const TILE_BACKGROUND_STATES = [
  { label: 'أرضية افتراضية', modifiers: [] },
  { label: 'اليوم الحالي', modifiers: ['today'] },
  { label: 'تذكيرات', modifiers: ['hasReminders'] },
  { label: 'استحقاق', modifiers: ['hasUrgent'] },
  { label: 'المختارة', modifiers: ['active'] },
];

const BACKGROUND_PROPERTIES = ['background', 'background-color'];
const INTERACTION_PSEUDO = /:(?:hover|focus(?:-visible|-within)?)\b/i;

/** يوسّع `#fff` إلى `#ffffff`؛ يعيد `null` لما ليس لونًا سداسيًا صالحًا. */
export function normalizeHex(value) {
  if (typeof value !== 'string') return null;
  const text = value.trim().toLowerCase();
  if (!new RegExp(`^${HEX}$`).test(text)) return null;
  return text.length === 4 ? `#${[...text.slice(1)].map((c) => c + c).join('')}` : text;
}

/** الإضاءة النسبية وفق WCAG 2.x لحساب نسبة التباين. */
export function relativeLuminance(hex) {
  const channels = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255);
  const [r, g, b] = channels.map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

/** نسبة التباين (1..21) بين لونين سداسيين. */
export function contrastRatio(foreground, background) {
  const [hi, lo] = [relativeLuminance(foreground), relativeLuminance(background)].sort((a, b) => b - a);
  return (hi + 0.05) / (lo + 0.05);
}

/**
 * وزن المحدِّد في العمود `b` (أصناف + خصائص + زائف-صنف). لا تستخدم القواعد
 * في `calendar.css` معرّفات ولا محدِّدات عناصر، فالمقارنة بهذا العمود كافية
 * ومطابقة لترتيب الشلال الفعلي.
 */
function classSpecificity(selector) {
  const classes = selector.match(/\.[\w-]+/g)?.length ?? 0;
  const attributes = selector.match(/\[[^\]]*\]/g)?.length ?? 0;
  const pseudos = selector.match(/:(?!:)[\w-]+/g)?.length ?? 0;
  return classes + attributes + pseudos;
}

/**
 * يحلّل `calendar.css` (قواعد مسطّحة، بلا تعشيش) إلى قواعد قابلة للمطابقة:
 * كل محدِّد يُفكَّك من قوائمه، ويُحفظ وزنه قبل إزالة حالات التفاعل
 * (`:enabled:hover`/`:focus-visible`) كي يبقى ترتيب الشلال صحيحًا.
 * تُستثنى قواعد `:disabled` (مكوّن غير نشط — مستثنى من متطلبات التباين).
 * تُعاد أجسام كتل at-rule (`@media` ونحوها) كي يرفض الحارس ألوانًا لا يستطيع قياسها.
 * @returns {{rules: Array<{body: string, order: number, candidates: Array<{stripped: string, weight: number, interactive: boolean}>}>, atRuleBodies: string[]}}
 */
function parseCalendarRules(cssText) {
  const text = String(cssText ?? '').replace(/\/\*[\s\S]*?\*\//g, '');
  const rules = [];
  const atRuleBodies = [];
  let from = 0;
  for (;;) {
    const open = text.indexOf('{', from);
    if (open < 0) break;
    const selector = text.slice(from, open).trim();
    if (selector.startsWith('@')) {
      // تخطّي كتلة at-rule كاملة (مع تعشيشها)؛ تُحفظ للتحقق من عدم إخفاء ألوان فيها.
      let depth = 1;
      let cursor = open + 1;
      while (cursor < text.length && depth > 0) {
        if (text[cursor] === '{') depth += 1;
        else if (text[cursor] === '}') depth -= 1;
        cursor += 1;
      }
      atRuleBodies.push(text.slice(open + 1, Math.max(open + 1, cursor - 1)));
      from = cursor;
      continue;
    }
    const close = text.indexOf('}', open);
    if (close < 0) break;
    const candidates = selector
      .split(',')
      .map((part) => part.trim())
      .filter((part) => part !== '' && !/:disabled\b/i.test(part))
      .map((original) => ({
        stripped: original
          .replace(/::?[\w-]+(?:\([^)]*\))?/g, ' ')
          .trim()
          .replace(/\s+/g, ' '),
        weight: classSpecificity(original),
        interactive: INTERACTION_PSEUDO.test(original),
      }))
      .filter((candidate) => candidate.stripped !== '');
    if (candidates.length > 0) {
      rules.push({ body: text.slice(open + 1, close), order: rules.length, candidates });
    }
    from = close + 1;
  }
  return { rules, atRuleBodies };
}

/**
 * يطابق محدِّدًا من أصناف متتالية (`.a .b.c`) مع أصناف عنصر.
 * @returns {boolean|null} `null` إذا كان المحدِّد خارج النموذج (عنصر/معرّف/خصيصة).
 */
function matchesClassChain(selector, classes) {
  for (const part of selector.split(' ')) {
    const tokens = part.match(/\.[\w-]+/g);
    if (!tokens || tokens.join('') !== part) return null;
    if (tokens.some((token) => !classes.has(token.slice(1)))) return false;
  }
  return true;
}

/** يستخرج قيمة خاصية من جسم قاعدة (`color` لا تطابق `background-color`). */
function declarationValue(body, property) {
  const match = new RegExp(`(?:^|[;\\s])${property}\\s*:\\s*([^;]+)`, 'i').exec(body);
  return match ? match[1].trim() : null;
}

/** يحلّ قيمة CSS إلى لون سداسي: `#rgb`/`#rrggbb` أو `var(--token)` المعرَّف في الملف. */
function resolveColor(cssText, value) {
  const direct = normalizeHex(value);
  if (direct) return direct;
  const token = /^var\(\s*(--[a-z0-9-]+)\s*\)$/i.exec(value);
  if (!token) return null;
  const declared = new RegExp(`${token[1]}:\\s*(${HEX})`, 'i').exec(cssText);
  return declared ? normalizeHex(declared[1]) : null;
}

/**
 * يحسب قيمة خاصية لعنصر بأصناف محددة بتطبيق الشلال (الوزن ثم ترتيب الظهور).
 * @returns {{hex: string|null, order: number, weight: number}|null}
 */
function cascadedValue(rules, classes, cssText, properties) {
  let winner = null;
  for (const rule of rules) {
    const matched = rule.candidates.filter(
      (candidate) => matchesClassChain(candidate.stripped, classes) === true,
    );
    if (matched.length === 0) continue;
    const value = properties
      .map((property) => declarationValue(rule.body, property))
      .find((candidate) => candidate !== null);
    if (value == null) continue;
    const weight = Math.max(...matched.map((candidate) => candidate.weight));
    const wins =
      winner === null ||
      weight > winner.weight ||
      (weight === winner.weight && rule.order > winner.order);
    if (wins) winner = { raw: value, order: rule.order, weight };
  }
  if (winner === null) return null;
  return { hex: resolveColor(cssText, winner.raw), order: winner.order, weight: winner.weight };
}

/** هل يستهدف المحدِّد (بعد تجريده من الزائف-صنف) صنفًا معيَّنًا في أي جزء منه؟ */
function selectorTargetsClass(selector, className) {
  return selector
    .split(' ')
    .some((part) => part.slice(1).split('.').includes(className));
}

/**
 * لون عدّاد «+N»: أي قاعدة تستهدفه صراحةً تحدد لونه، وإلا فهو **يرث** لون البلاطة.
 * يميّز النموذج العنصر الابن كي لا يفوز لون البلاطة على لون الابن الصريح.
 */
function counterColor(rules, tileClasses, cssText) {
  const ownRules = rules.filter((rule) =>
    rule.candidates.some((candidate) => selectorTargetsClass(candidate.stripped, COUNTER_CLASS)),
  );
  const own = cascadedValue(
    ownRules,
    new Set([...tileClasses, COUNTER_CLASS]),
    cssText,
    ['color'],
  )?.hex;
  if (own) return own;
  return cascadedValue(rules, tileClasses, cssText, ['color'])?.hex ?? null;
}

/**
 * يحرس ثغرة `W12-F1-a`: نص كل حالة في بلاطة التقويم يجب أن يجتاز `4.5:1` على
 * كل خلفية بلاطة ممكنة (الافتراضية/اليوم/التذكيرات/الاستحقاق/الاختيار وتحويمها)،
 * وكذلك عدّاد «+N» الابن. تُشتق الخلفيات وألوان النص من `calendar.css` نفسها
 * بالشلال، فلا قائمة مكررة تُنسى عند إضافة حالة جديدة، ولا تعارض ترتيب يمرّ بصمت.
 * @param {string} cssText ثيم المشروع (`calendar.css`).
 * @param {string} [baseCss] طبقة أدنى (تنسيقات `react-calendar` الافتراضية) كي يكشف
 *   الحارس **حذف** قاعدة مخصصة بدل أن يسقط إلى خلفية السطح ويمرّ نظيفًا.
 * @returns {string[]} رسائل انتهاك فريدة.
 */
export function calendarContrastViolations(cssText, baseCss = '') {
  const ownText = String(cssText ?? '');
  const text = `${String(baseCss ?? '')}\n${ownText}`;
  const { rules } = parseCalendarRules(text);
  const { atRuleBodies } = parseCalendarRules(ownText);
  const base = rules.filter((rule) => rule.candidates.some((candidate) => !candidate.interactive));
  const interactive = rules.filter((rule) => rule.candidates.some((candidate) => candidate.interactive));
  const ruleSets = [
    { rules: base, suffix: '' },
    { rules: [...base, ...interactive].sort((a, b) => a.order - b.order), suffix: ' + تحويم/بؤرة' },
  ];

  const surface = cascadedValue(
    base,
    new Set(CALENDAR_SURFACE_CLASSES),
    text,
    BACKGROUND_PROPERTIES,
  )?.hex;
  const violations = new Set();
  if (!surface) violations.add('calendar.css: خلفية سطح التقويم (`.react-calendar`) غير محدَّدة');

  // ألوان داخل `@media`/`@supports` لا يقيسها النموذج، فترفض بدل أن تمرّ صامتة.
  for (const body of atRuleBodies) {
    if (/(?:^|[;\s])(?:color|background(?:-color)?)\s*:/i.test(body)) {
      violations.add('calendar.css: لون داخل at-rule غير مقيس — انقله إلى قاعدة مسطّحة يقرأها الحارس');
    }
  }

  for (const textState of TILE_TEXT_STATES) {
    for (const backgroundState of TILE_BACKGROUND_STATES) {
      const tileClasses = new Set([
        ...TILE_CLASSES,
        ...textState.modifiers.map((key) => TILE_STATE_CLASSES[key]),
        ...backgroundState.modifiers.map((key) => TILE_STATE_CLASSES[key]),
      ]);
      const state = `${textState.label} + ${backgroundState.label}`;
      for (const { rules: set, suffix } of ruleSets) {
        const foreground = cascadedValue(set, tileClasses, text, ['color'])?.hex;
        const background = cascadedValue(set, tileClasses, text, BACKGROUND_PROPERTIES)?.hex ?? surface;
        if (!foreground) {
          violations.add(`calendar.css: لا لون نص محسوب لحالة «${state}${suffix}»`);
          continue;
        }
        if (!background) continue;
        const ratio = contrastRatio(foreground, background);
        if (ratio < MIN_TEXT_CONTRAST) {
          violations.add(
            `تباين ${foreground} على ${background} = ${ratio.toFixed(2)} < ${MIN_TEXT_CONTRAST} في حالة «${state}${suffix}»`,
          );
        }
      }
    }
  }

  for (const backgroundState of TILE_BACKGROUND_STATES) {
    const tileClasses = new Set([
      ...TILE_CLASSES,
      ...backgroundState.modifiers.map((key) => TILE_STATE_CLASSES[key]),
    ]);
    for (const { rules: set, suffix } of ruleSets) {
      const state = `عدّاد «+N» + ${backgroundState.label}${suffix}`;
      const foreground = counterColor(set, tileClasses, text);
      const background = cascadedValue(set, tileClasses, text, BACKGROUND_PROPERTIES)?.hex ?? surface;
      if (!foreground) {
        violations.add(`calendar.css: لا لون محسوب لحالة «${state}»`);
        continue;
      }
      if (!background) continue;
      const ratio = contrastRatio(foreground, background);
      if (ratio < MIN_TEXT_CONTRAST) {
        violations.add(
          `تباين ${foreground} على ${background} = ${ratio.toFixed(2)} < ${MIN_TEXT_CONTRAST} في حالة «${state}»`,
        );
      }
    }
  }

  return [...violations];
}

function isMeasuredSource(relativePath) {
  const normalized = relativePath.split(sep).join('/');
  if (/\.(test|spec)\.(ts|tsx)$/.test(normalized)) return false;
  if (normalized === 'src/api/generated.ts') return false;
  return /\.(ts|tsx)$/.test(normalized);
}

function collectSources(srcDir) {
  const out = [];
  const walk = (dir) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const full = join(dir, entry.name);
      if (entry.isDirectory()) {
        walk(full);
        continue;
      }
      const rel = relative(join(srcDir, '..'), full);
      if (!isMeasuredSource(rel)) continue;
      out.push({ path: rel.split(sep).join('/'), text: readFileSync(full, 'utf8') });
    }
  };
  walk(srcDir);
  return out;
}

function selfTest() {
  const cases = [
    { name: 'transition-colors مقبول', text: 'className="transition-colors"', expected: [] },
    {
      name: 'transition-all مرفوض',
      text: 'className="transition-all"',
      expected: ['transition-all ممنوع — اذكر الخاصية صراحة'],
    },
    {
      name: 'حركة بلا motion-safe مرفوضة',
      text: 'className="animate-pulse"',
      expected: ['حركة بلا motion-safe: (animate-pulse)'],
    },
    {
      name: 'motion-safe animate مقبول',
      text: 'className="motion-safe:animate-pulse"',
      expected: [],
    },
    {
      name: 'animate-none مقبول',
      text: 'className="animate-none"',
      expected: [],
    },
    {
      name: 'حركة ببادئة breakpoint مرفوضة',
      text: 'className="sm:animate-pulse"',
      expected: ['حركة بلا motion-safe: (animate-pulse)'],
    },
    {
      name: 'حركة مع hover مرفوضة',
      text: 'className="md:hover:animate-spin"',
      expected: ['حركة بلا motion-safe: (animate-spin)'],
    },
    {
      name: 'motion-safe مع breakpoint مقبول',
      text: 'className="sm:motion-safe:animate-pulse"',
      expected: [],
    },
    {
      name: 'قالب متداخل بلا motion-safe مرفوض',
      text: "const x = `a${c ? `sm:animate-pulse` : ''}`",
      expected: ['حركة بلا motion-safe: (animate-pulse)'],
    },
    {
      name: 'قالب متداخل مع motion-safe مقبول',
      text: "const x = `a${c ? `motion-safe:animate-pulse` : ''}`",
      expected: [],
    },
    {
      name: 'outline-none بلا بديل مرفوض',
      text: 'className="focus:outline-none"',
      expected: ['outline-none بلا بديل تركيز مرئي في النص نفسه'],
    },
    {
      name: 'outline-none مع حلقة مقبول',
      text: 'className="focus:outline-none focus-visible:ring-2"',
      expected: [],
    },
    {
      name: 'type=date مرفوض',
      text: '<input type="date" />',
      expected: ['type="date" ممنوع — حقل التاريخ نص حر بصيغة 1/8/2026'],
    },
    { name: 'type=text مقبول', text: '<input type="text" />', expected: [] },
    {
      name: 'تعليق سطري لا يُحتسب',
      text: '// className="animate-pulse"',
      expected: [],
    },
    {
      name: 'تعليق كتلي لا يُحتسب (و`transition-all` فيه)',
      text: '/* transition-all animate-spin */',
      expected: [],
    },
    {
      name: 'تعليق JSX لا يُحتسب',
      text: 'const x = <div>{/* <span className="animate-ping" /> */}</div>',
      expected: [],
    },
    {
      name: '`//` داخل نص لا يقصّ ما بعده',
      text: 'const u = "https://x.test"; const c = "animate-pulse";',
      expected: ['حركة بلا motion-safe: (animate-pulse)'],
    },
    {
      name: '`//` داخل قالب لا يقصّ ما بعده، و`animate-[…]` ملتقط',
      text: 'const u = `https://x.test`; const c = `animate-[pulse_2s_infinite]`;',
      expected: ['حركة بلا motion-safe: (animate-[pulse_2s_infinite])'],
    },
    {
      name: 'قيمة animate-[…] مع motion-safe مقبولة',
      text: 'className="motion-safe:animate-[pulse_2s_infinite]"',
      expected: [],
    },
    {
      name: 'motion-safe داخل تعليق لا يعفي الحركة الحقيقية',
      text: '// motion-safe:animate-pulse\nclassName="animate-pulse"',
      expected: ['حركة بلا motion-safe: (animate-pulse)'],
    },
    {
      name: '`/*` داخل regex لا يبتلع بقية الملف',
      text: 'const re = /a\\/*b/; const c = "animate-pulse";',
      expected: ['حركة بلا motion-safe: (animate-pulse)'],
    },
    {
      name: '`//` في رابط نص JSX لا يبتلع بقية السطر',
      text: 'const x = <p>https://y</p>; const c = "animate-pulse";',
      expected: ['حركة بلا motion-safe: (animate-pulse)'],
    },
    {
      name: 'animate-[none] مقبول (ليست حركة)',
      text: 'className="animate-[none]"',
      expected: [],
    },
    {
      name: 'motion-safe داخل variant اعتباطي لا يعفي الحركة',
      text: 'className="data-[motion-safe:x]:animate-pulse"',
      expected: ['حركة بلا motion-safe: (animate-pulse)'],
    },
    {
      name: 'variant آمن داخل قالب مقتبس داخليًا مقبول',
      text: "const c = `${x ? 'motion-safe:animate-pulse' : ''}`",
      expected: [],
    },
    {
      name: 'img بأبعاد وalt متعدد الأسطر و`>` داخل تعبير مقبول',
      text: 'const x = <img\n  src={a > b ? "x" : "y"}\n  alt="وصف"\n  width={16}\n  height={16}\n/>;',
      expected: [],
    },
    {
      name: 'img زخرفي alt="" وأبعاد صريحة مقبول',
      text: 'const x = <img src="x" alt="" aria-hidden="true" width={16} height={16} />;',
      expected: [],
    },
    {
      name: 'img بلا alt مرفوض',
      text: 'const x = <img src="x" width={16} height={16} />;',
      expected: ['img بلا alt — أضف وصفًا أو alt="" للزخرفية'],
    },
    {
      name: 'img بلا أبعاد صريحة مرفوض',
      text: 'const x = <img src="x" alt="وصف" />;',
      expected: ['img بلا width/height صريحين — منع CLS'],
    },
    {
      name: 'img بلا alt وبلا أبعاد يجمع الانتهاكين',
      text: 'const x = <img src="x" />;',
      expected: ['img بلا alt — أضف وصفًا أو alt="" للزخرفية', 'img بلا width/height صريحين — منع CLS'],
    },
    {
      name: 'img بعرض بلا ارتفاع مرفوض',
      text: 'const x = <img src="x" alt="وصف" width={16} />;',
      expected: ['img بلا width/height صريحين — منع CLS'],
    },
    {
      name: 'img بارتفاع بلا عرض مرفوض',
      text: 'const x = <img src="x" alt="وصف" height={16} />;',
      expected: ['img بلا width/height صريحين — منع CLS'],
    },
    {
      name: '`<img` داخل تعليق سطري لا يُحتسب',
      text: '// <img src="x" />\nconst ok = 1;',
      expected: [],
    },
    {
      name: '`<img` داخل تعليق JSX لا يُحتسب',
      text: 'const x = <div>{/* <img src="x" /> */}</div>;',
      expected: [],
    },
    {
      name: 'data-alt لا يُمرِّر فحص alt',
      text: 'const x = <img src="x" data-alt="وصف" width={16} height={16} />;',
      expected: ['img بلا alt — أضف وصفًا أو alt="" للزخرفية'],
    },
    {
      name: 'alt داخل قيمة سمة أخرى لا يُمرِّر الفحص',
      text: 'const x = <img src="x" title="alt=ok" width={16} height={16} />;',
      expected: ['img بلا alt — أضف وصفًا أو alt="" للزخرفية'],
    },
  ];

  let failures = 0;
  for (const testCase of cases) {
    const actual = sourceViolations(testCase.text);
    const ok = JSON.stringify(actual) === JSON.stringify(testCase.expected);
    if (!ok) {
      failures += 1;
      console.error(`✖ ${testCase.name}`);
      console.error(`  متوقع: ${JSON.stringify(testCase.expected)}`);
      console.error(`  فعلي:  ${JSON.stringify(actual)}`);
    } else {
      console.log(`✔ ${testCase.name}`);
    }
  }

  const cssChecks = [
    ['كتلة reduced-motion مقبولة', `${REDUCED_MOTION_MEDIA} { * { animation: none } }`, []],
    ['غياب كتلة reduced-motion مرفوض', 'body { margin: 0 }', [`src/index.css يفتقد ${REDUCED_MOTION_MEDIA}`]],
  ];
  for (const [name, text, expected] of cssChecks) {
    const ok = JSON.stringify(cssViolations(text)) === JSON.stringify(expected);
    if (!ok) {
      failures += 1;
      console.error(`✖ ${name}`);
    } else {
      console.log(`✔ ${name}`);
    }
  }

  const htmlChecks = [
    ['viewport عادي مقبول', 'content="width=device-width, initial-scale=1"', []],
    ['user-scalable=no مرفوض', 'content="width=device-width, user-scalable=no"', ['user-scalable=no ممنوع']],
    ['maximum-scale=1 مرفوض', 'content="width=device-width, maximum-scale=1.0"', ['maximum-scale=1 ممنوع']],
  ];
  for (const [name, text, expected] of htmlChecks) {
    const ok = JSON.stringify(htmlViolations(text)) === JSON.stringify(expected);
    if (!ok) {
      failures += 1;
      console.error(`✖ ${name}`);
    } else {
      console.log(`✔ ${name}`);
    }
  }

  // تباين تقويم المحامي (`W12-F1-a`): كل حالة نص على كل خلفية بلاطة ممكنة.
  const calendarFixture = ({
    surface = '#fff',
    neighbor = '#4b5563',
    weekend = '#92400e',
    counter = null,
    activeSelector = '.react-calendar__tile.react-calendar__tile--active',
    includeActive = true,
  } = {}) => `
    .lawyer-calendar {
      --rc-accent: #047857;
      --rc-accent-soft: #ecfdf5;
      --rc-alert-soft: #fef2f2;
    }
    .lawyer-calendar .react-calendar { background: ${surface}; }
    .lawyer-calendar .react-calendar__tile { color: #1f2937; }
    .lawyer-calendar .react-calendar__month-view__days__day--weekend { color: ${weekend}; }
    .lawyer-calendar .react-calendar__month-view__days__day--neighboringMonth { color: ${neighbor}; }
    .lawyer-calendar .calendar-more-count {${counter ? ` color: ${counter};` : ''} }
    .lawyer-calendar .react-calendar__tile:enabled:hover { background: var(--rc-accent-soft); }
    .lawyer-calendar .react-calendar__tile--now { background: #f3f4f6; }
    .lawyer-calendar .react-calendar__tile.has-reminders { background: var(--rc-accent-soft); }
    .lawyer-calendar .react-calendar__tile.has-reminders:enabled:hover { background: #d1fae5; }
    .lawyer-calendar .react-calendar__tile.has-urgent { background: var(--rc-alert-soft); }
    .lawyer-calendar .react-calendar__tile.has-urgent:enabled:hover { background: #fee2e2; }
    ${includeActive ? `.lawyer-calendar ${activeSelector} { background: var(--rc-accent); color: #fff; }
    .lawyer-calendar .react-calendar__tile.react-calendar__tile--active:enabled:hover {
      background: #065f46;
    }` : ''}
    .lawyer-calendar .react-calendar__tile:disabled { background: transparent; color: #d1d5db; }
  `;
  // نسخة مختصرة من طبقة `react-calendar` الافتراضية (نفس ألوان المكتبة الفعلية)،
  // لاختبار أن الحارس يرفض **حذف** قاعدة مخصصة بدل أن يسقط إلى تنسيق المكتبة.
  const libraryCalendarFixture = `
    .react-calendar__tile { background: none; }
    .react-calendar__month-view__days__day--weekend { color: #d10000; }
    .react-calendar__month-view__days__day--neighboringMonth { color: #757575; }
    .react-calendar__tile:enabled:hover,
    .react-calendar__tile:enabled:focus { background-color: #e6e6e6; }
    .react-calendar__tile--now { background: #ffff76; }
    .react-calendar__tile--active { background: #006edc; color: white; }
    .react-calendar__tile--active:enabled:hover,
    .react-calendar__tile--active:enabled:focus { background: #1087ff; }
  `;
  const calendarChecks = [
    ['تباين التقويم: كل الحالات تجتاز', calendarFixture(), []],
    [
      'تباين التقويم: لون الشهر المجاور الفاشل على خلفيات الحالات مرفوض',
      calendarFixture({ neighbor: '#6b7280' }),
      ['4.39', '4.42', '4.26', '3.96'],
    ],
    [
      'تباين التقويم: لون نهاية الأسبوع الفاشل على التحويم مرفوض',
      calendarFixture({ weekend: '#b45309' }),
      ['4.43', '4.11'],
    ],
    [
      'تباين التقويم: اختيار بأسبقية صنفين يخسر أمام خلفية التذكيرات',
      calendarFixture({ activeSelector: '.react-calendar__tile--active' }),
      ['1.05'],
    ],
    [
      'تباين التقويم: عدّاد «+N» بلون صريح يفشل على البلاطة المختارة',
      calendarFixture({ counter: '#4b5563' }),
      ['1.38', '1.02'],
    ],
    [
      'تباين التقويم: غياب خلفية سطح التقويم مرفوض',
      calendarFixture({ surface: 'transparent' }),
      ['خلفية سطح التقويم'],
    ],
    [
      'تباين التقويم: لون مخفي داخل at-rule مرفوض',
      `${calendarFixture()}
       @media (max-width: 40rem) {
         .lawyer-calendar .react-calendar__tile { color: #9ca3af; }
       }`,
      ['at-rule'],
    ],
    [
      'تباين التقويم: حذف قاعدة الاختيار المخصصة مرفوض (لا سقوط إلى تنسيق المكتبة)',
      calendarFixture({ includeActive: false }),
      ['2.98', '1.44'],
      libraryCalendarFixture,
    ],
  ];
  for (const [name, text, expectedFragments, baseCss] of calendarChecks) {
    const actual = calendarContrastViolations(text, baseCss);
    const ok =
      expectedFragments.length === 0
        ? actual.length === 0
        : expectedFragments.every((fragment) => actual.some((item) => item.includes(fragment)));
    if (!ok) {
      failures += 1;
      console.error(`✖ ${name}`);
      console.error(`  فعلي: ${JSON.stringify(actual)}`);
    } else {
      console.log(`✔ ${name}`);
    }
  }

  const ratioOk =
    Math.abs(contrastRatio('#000000', '#ffffff') - 21) < 0.01 &&
    Math.abs(contrastRatio('#ffffff', '#ffffff') - 1) < 0.01;
  if (!ratioOk) {
    failures += 1;
    console.error('✖ حساب نسبة التباين (أسود/أبيض = 21، أبيض/أبيض = 1)');
  } else {
    console.log('✔ حساب نسبة التباين (أسود/أبيض = 21، أبيض/أبيض = 1)');
  }

  const exclusions = [
    ['src/a.test.tsx', false],
    ['src/a.spec.ts', false],
    ['src/api/generated.ts', false],
    ['src/a.tsx', true],
  ];
  for (const [path, expected] of exclusions) {
    if (isMeasuredSource(path) !== expected) {
      failures += 1;
      console.error(`✖ استثناء القياس: ${path}`);
    }
  }

  if (failures > 0) {
    console.error(`a11y-guard self-test: ${failures} فشل.`);
    process.exit(1);
  }
  const total =
    cases.length +
    cssChecks.length +
    htmlChecks.length +
    calendarChecks.length +
    exclusions.length +
    1; // حساب نسبة التباين
  console.log(`a11y-guard self-test: ${total} حالة ناجحة.`);
}

function main() {
  const scriptDir = fileURLToPath(new URL('.', import.meta.url));
  const frontendDir = join(scriptDir, '..');
  const sources = collectSources(join(frontendDir, 'src'));
  const errors = [];

  for (const file of sources) {
    for (const violation of sourceViolations(file.text)) {
      errors.push(`${file.path}: ${violation}`);
    }
  }
  const css = readFileSync(join(frontendDir, 'src', 'index.css'), 'utf8');
  for (const violation of cssViolations(css)) errors.push(violation);

  const html = readFileSync(join(frontendDir, 'index.html'), 'utf8');
  for (const violation of htmlViolations(html)) errors.push(`index.html: ${violation}`);

  const calendarCss = readFileSync(
    join(frontendDir, 'src', 'components', 'dashboard', 'calendar.css'),
    'utf8',
  );
  // طبقة المكتبة إلزامية: بدونها يمرّ حذف قاعدة مخصصة نظيفًا (يسقط إلى السطح).
  const libraryCalendarCssPath = join(
    frontendDir,
    'node_modules',
    'react-calendar',
    'dist',
    'Calendar.css',
  );
  if (existsSync(libraryCalendarCssPath)) {
    const libraryCalendarCss = readFileSync(libraryCalendarCssPath, 'utf8');
    for (const violation of calendarContrastViolations(calendarCss, libraryCalendarCss)) {
      errors.push(violation);
    }
  } else {
    errors.push('calendar.css: تنسيقات react-calendar غير متاحة — شغّل npm ci داخل frontend/.');
  }

  if (errors.length > 0) {
    console.error('a11y-guard: فشل.');
    for (const error of errors) console.error(`  - ${error}`);
    process.exit(1);
  }
  console.log(
    `a11y-guard: نظيف — ${sources.length} ملفًا مصدريًا + index.css + index.html + calendar.css.`,
  );
}

if (process.argv[1] !== undefined && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  if (process.argv.includes('--self-test')) selfTest();
  else main();
}
