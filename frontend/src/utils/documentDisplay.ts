import type { DocumentListItemDto } from '../types';

/** الاسم الثلاثي من مكوناته، متجاهلًا أي مكوّن فارغ. */
export function tripleName(name?: string | null, father?: string | null, family?: string | null): string {
  return [name, father, family].filter(Boolean).join(' ');
}

/** رقم الملف بضم نوعه إن وُجد. */
export function fileNumberLabel(number: string | null | undefined, type: string | null | undefined): string {
  const num = number ?? '';
  return type ? `${num} ${type}`.trim() : num;
}

/**
 * اسم الجهة/الشخص المنفَّذ عليه في وضع «منفذ عليه»: الجهة العامة أولًا (فهي الطرف
 * الأساسي في صفة «الجهة العامة منفذ عليها»)، ثم أي جهة مسجّلة، ثم الشخص الطبيعي الأول،
 * ثم طالب التنفيذ — ويُستخدم لعرض عمود «المنفذ عليه».
 */
export function executedFullName(d: DocumentListItemDto): string {
  const entities = d.executedPublicEntities ?? [];
  const entity = (entities.find((e) => e.nature === 'public') ?? entities[0])?.entityName ?? '';
  const person = d.executedNaturalPersons?.[0];
  const personName = person ? tripleName(person.name, person.father, person.family) : '';
  const applicant = d.applicant ?? '';
  return entity || personName || applicant || '';
}

/** هل الملف من عائلة وضع «منفذ عليه» (executed أو deposit)؟ */
export function isExecutedLike(side?: string | null): boolean {
  return side === 'executed' || side === 'deposit';
}

/** هل الملف من صفة «الجهة العامة متدخلة»؟ */
export function isIntervener(side?: string | null): boolean {
  return side === 'intervener';
}

/** هل الملف من صفة «الجهة العامة طالبة ترميم» (نسخة طبق الأصل من «طالبة تنفيذ»)؟ */
export function isRestoration(side?: string | null): boolean {
  return side === 'restoration';
}

/**
 * اسم منفذٍ عليه المعروض: في عائلة وضع «منفذ عليه» اسم أول منفذٍ عليه (شخصًا أو جهة)،
 * وفي صفة «الجهة العامة متدخلة» اسم المنفذ عليه الأصلي، وإلا اسم المقترض الثلاثي.
 */
export function fullName(d: DocumentListItemDto) {
  if (isExecutedLike(d.generalEntitySide)) return executedFullName(d);
  if (isIntervener(d.generalEntitySide)) return d.intervenerExecutedName ?? '';
  return tripleName(d.borrowerName, d.borrowerFather, d.borrowerFamily);
}

/**
 * اسم طالب التنفيذ/العرض: في عائلة وضع «منفذ عليه» يُؤخذ من أول «طالب تنفيذ/عرض» (اسم ثلاثي)،
 * وفي صفة «الجهة العامة متدخلة» اسم الجهة العامة المتدخلة، وإلا من الحقل المباشر.
 */
export function applicantName(d: DocumentListItemDto): string {
  if (isExecutedLike(d.generalEntitySide)) {
    const a = d.executionApplicants?.[0];
    const name = a ? tripleName(a.name, a.father, a.family) : '';
    if (name) return name;
  }
  if (isIntervener(d.generalEntitySide)) return d.intervenerEntityName ?? '';
  return d.applicant ?? '';
}

/**
 * فرع الجهة العامة المعروض في قائمة الملفات التنفيذية: في عائلة وضع «منفذ عليه» فرع أول
 * جهة عامة منفذ عليها (public)، وإلا فرع أول جهة عامة طالبة للتنفيذ. يُرجع فارغًا إن غاب.
 */
export function publicEntityBranch(d: DocumentListItemDto): string {
  if (isExecutedLike(d.generalEntitySide)) {
    return d.executedPublicEntities?.find((e) => e.nature === 'public')?.entityBranch ?? '';
  }
  return d.applicantPublicEntities?.[0]?.branch ?? '';
}

/** رقم الملف المعروض: المسودة بلا رقم، والنوع يُضمّن إلى الرقم عند وجوده. */
export function displayFileNumber(d: DocumentListItemDto) {
  if (d.isDraft) return '';
  return fileNumberLabel(d.displayFileNumber ?? d.fileNumber, d.fileType);
}

/** اسم تعريف الملف: الطرف المقابل للجهة العامة أولًا، ثم الطرف الآخر — فلا يضيع أي اسم متاح. */
export function identityName(d: DocumentListItemDto): string {
  if (isExecutedLike(d.generalEntitySide)) return applicantName(d) || fullName(d);
  if (isIntervener(d.generalEntitySide)) return d.intervenerEntityName || fullName(d);
  return fullName(d) || applicantName(d);
}
