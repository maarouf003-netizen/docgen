import type { DocumentUpsertRequest } from '../../types';
import type { LabelValueOption } from './documentFormConstants';

export type FormSet = (key: keyof DocumentUpsertRequest, value: unknown) => void;

/**
 * أدوات حقول النموذج الموحّدة (حقل نصي / حقل مصنّف / قائمة اختيار) المرتبطة
 * بنموذج معين ومعالج تحديثه، لتتجنب الأقسام تكرار نفس البنية. عند readOnly تُصاغ
 * الحقول للعرض فقط (قفل المرآة) دون أن تُقبل تعديلًا.
 */
export function makeFieldHelpers(form: DocumentUpsertRequest, set: FormSet, readOnly = false) {
  /** وسم الإلزام المرئي + `aria-required`: النجمة للعرض فقط (لا تُقرأ كنص في قارئ الشاشة). */
  const requiredMark = (required: boolean) =>
    required ? (
      <span className="text-danger-600 ms-0.5" aria-hidden="true">*</span>
    ) : null;

  const input = (
    key: keyof DocumentUpsertRequest,
    placeholder = '',
    type = 'text',
    cls = '',
    required = false,
  ) => (
    <input
      id={key}
      name={String(key)}
      autoComplete="off"
      type={type}
      value={(form[key] as string | number | undefined) ?? ''}
      onChange={(e) => set(key, type === 'number' ? Number(e.target.value) : e.target.value)}
      readOnly={readOnly}
      aria-readonly={readOnly || undefined}
      aria-required={required || undefined}
      {...(placeholder ? { placeholder } : {})}
      className={cls || 'w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-brand-500'}
    />
  );

  const field = (
    label: string,
    key: keyof DocumentUpsertRequest,
    placeholder = '',
    type = 'text',
    required = false,
  ) => (
    <div>
      <label htmlFor={key} className="block text-xs font-bold text-gray-600 mb-1">
        {label}
        {requiredMark(required)}
      </label>
      {input(key, placeholder, type, '', required)}
    </div>
  );

  const selectField = (
    label: string,
    id: string,
    options: string[],
    value: string | undefined,
    onChange: (v: string) => void,
    extraClass = '',
    required = false,
    disabled = false,
  ) => (
    <div className={extraClass}>
      <label htmlFor={id} className="block text-xs font-bold text-gray-600 mb-1">
        {label}
        {requiredMark(required)}
      </label>
      <select
        id={id}
        name={id}
        autoComplete="off"
        value={value ?? ''}
        onChange={(e) => onChange(e.target.value)}
        disabled={readOnly || disabled}
        aria-readonly={readOnly || undefined}
        aria-disabled={disabled || undefined}
        aria-required={required || undefined}
        className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-brand-500 disabled:bg-gray-50 disabled:cursor-not-allowed"
      >
        {options.map((o) => (
          <option key={o}>{o}</option>
        ))}
      </select>
    </div>
  );

  const optionSelectField = (
    label: string,
    id: string,
    options: LabelValueOption[],
    value: string | undefined,
    onChange: (v: string) => void,
    extraClass = '',
  ) => (
    <div className={extraClass}>
      <label htmlFor={id} className="block text-xs font-bold text-gray-600 mb-1">{label}</label>
      <select
        id={id}
        name={id}
        autoComplete="off"
        value={value ?? ''}
        onChange={(e) => onChange(e.target.value)}
        disabled={readOnly}
        aria-readonly={readOnly || undefined}
        className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-brand-500 disabled:bg-gray-50 disabled:cursor-not-allowed"
      >
        {options.map((o) => (
          <option key={o.value} value={o.value}>{o.label}</option>
        ))}
      </select>
    </div>
  );

  return { input, field, selectField, optionSelectField };
}
