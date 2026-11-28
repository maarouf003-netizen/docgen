/**
 * `P5-01b` — سياق تتبّع W3C (`traceparent`) من الواجهة إلى الخادم.
 * الخادم (ASP.NET Core instrumentation) يستخرجه تلقائيًا فيربط طلب المتصفح
 * بسلسلة المعالج ثم SQL في نفس الـtrace.
 */

export const TRACEPARENT_HEADER = 'traceparent';

const TRACE_ID_BYTES = 16;
const SPAN_ID_BYTES = 8;
const FLAGS_SAMPLED = '01';

export type RandomBytes = (length: number) => Uint8Array;

/** مولّد عشوائي آمن من المتصفح (Web Crypto) — لا يعتمد على Math.random. */
export function cryptoRandomBytes(length: number): Uint8Array {
  const bytes = new Uint8Array(length);
  globalThis.crypto.getRandomValues(bytes);
  return bytes;
}

function toHex(bytes: Uint8Array): string {
  let out = '';
  for (const byte of bytes) out += byte.toString(16).padStart(2, '0');
  return out;
}

function isAllZero(bytes: Uint8Array): boolean {
  return bytes.every((byte) => byte === 0);
}

/**
 * يبني `traceparent` بصيغة W3C: `00-<32 hex trace>-<16 hex span>-01`.
 * يضمن ألا يكون trace/span كله أصفارًا (مرفوض في المواصفة) بدل إعادة التوليد
 * في حلقة غير محدودة.
 */
export function createTraceparent(randomBytes: RandomBytes = cryptoRandomBytes): string {
  const bytes = randomBytes(TRACE_ID_BYTES + SPAN_ID_BYTES);
  if (bytes.length !== TRACE_ID_BYTES + SPAN_ID_BYTES) {
    throw new Error('traceparent: random source returned the wrong byte length');
  }

  const traceId = bytes.slice(0, TRACE_ID_BYTES);
  const spanId = bytes.slice(TRACE_ID_BYTES);
  if (isAllZero(traceId)) traceId[traceId.length - 1] = 1;
  if (isAllZero(spanId)) spanId[spanId.length - 1] = 1;

  return `00-${toHex(traceId)}-${toHex(spanId)}-${FLAGS_SAMPLED}`;
}

export const TRACEPARENT_PATTERN = /^00-[0-9a-f]{32}-[0-9a-f]{16}-01$/;
