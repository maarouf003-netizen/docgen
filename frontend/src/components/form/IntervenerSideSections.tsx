import { useRef, useState } from 'react';
import { FieldInput, SelectInput } from './FormInputs';
import { FormSectionTitle } from './FormSectionTitle';
import { NaturalPersonIdentityDetails } from './NaturalPersonIdentityDetails';
import { hasNaturalPersonIdentityDetails } from './naturalPersonIdentity';
import { PublicEntityPickerModal } from '../entity/PublicEntityPickerModal';
import { RepresentativeEditor } from './RepresentativeEditor';
import MultiAmountEditor from '../MultiAmountEditor';
import {
  CONTRACT_TYPE_BANKING,
  CONTRACT_TYPE_ORDINARY,
  isBankingContract,
} from '../../utils/contractType';
import {
  HEIR_ADDRESS_TYPE_OPTIONS,
  bankingAmountKeys,
  bankingCurrencyKeys,
  hasRepresentative,
  heirAddressLabelOf,
  ordinaryAmountKeys,
  ordinaryCurrencyKeys,
} from './documentFormConstants';
import { REPRESENTATION_TYPES, isEstateRepresentation } from './representationTypes';
import type {
  DocumentUpsertRequest,
  IntervenerPartyDto,
  IntervenerPartyNature,
  IntervenerPartyRole,
  PublicEntityEntryDto,
} from '../../types';

const NATURE_OPTIONS = ['شخص طبيعي', 'شخص اعتباري', 'جهة عامة'] as const;
const NATURE_VALUES: Record<(typeof NATURE_OPTIONS)[number], IntervenerPartyNature> = {
  'شخص طبيعي': 'natural',
  'شخص اعتباري': 'legal',
  'جهة عامة': 'public',
};
const NATURE_LABELS: Record<IntervenerPartyNature, (typeof NATURE_OPTIONS)[number]> = {
  natural: 'شخص طبيعي',
  legal: 'شخص اعتباري',
  public: 'جهة عامة',
};
const ROLE_LABEL: Record<IntervenerPartyRole, string> = {
  applicant: 'طالب التنفيذ',
  executed: 'المنفذ عليه',
};

type PickTarget = { kind: 'entity' } | { kind: 'party'; index: number };

const selectCls =
  'w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-brand-500';

/**
 * أقسام صفة «الجهة العامة متدخلة»: المعلومات الخاصة (تاريخ التدخل/كتاب الجهة)،
 * الجهة العامة طالبة التدخل (من السجل)، الأطراف الأصلية (طالب/منفذ عليه بنموذج
 * كامل و«الوارث أولًا»)، موضوع التدخل والمبالغ، والملاحظات.
 * تعيد استخدام مكوّنات التطبيق القائمة: `RepresentativeEditor` و`MultiAmountEditor`
 * وثوابت العناوين (نفس النمط المعمول به في بقية الصفات).
 */
export function IntervenerSideSections({
  form,
  set,
}: {
  form: DocumentUpsertRequest;
  set: (key: keyof DocumentUpsertRequest, value: unknown) => void;
}) {
  const entities = form.intervenerPublicEntities ?? [];
  const parties = form.intervenerParties ?? [];
  const [pickTarget, setPickTarget] = useState<PickTarget | null>(null);
  const [amountSlots, setAmountSlots] = useState(1);
  // مفاتيح React مستقرة للأطراف: المحفوظ يأخذ معرّفه، والجديد مفتاحًا محليًا لا يُرسل
  // في الحمولة — كي لا تنتقل حالة فتح/طي تفاصيل الهوية إلى طرف آخر بعد الحذف.
  const localKeySeq = useRef(0);
  const newLocalKey = () => `local-${++localKeySeq.current}`;
  const [partyKeys, setPartyKeys] = useState<string[]>(() =>
    parties.map((p, i) => (p.id != null ? `id-${p.id}` : `initial-${i}`)),
  );

  const isBanking = isBankingContract(form.contractTypeSelector);
  // عند التعديل نُظهر كل خانة مبلغ محفوظة (لا نخفي الثانية/الثالثة خلف زر الإضافة).
  const activeAmountKeys = isBanking ? bankingAmountKeys : ordinaryAmountKeys;
  let highestFilled = 0;
  for (let i = 0; i < activeAmountKeys.length; i++) {
    const value = form[activeAmountKeys[i] as keyof DocumentUpsertRequest];
    if (typeof value === 'number' && value > 0) highestFilled = i + 1;
  }
  const visibleSlots = Math.max(amountSlots, highestFilled, 1);

  const setEntities = (next: typeof entities) => set('intervenerPublicEntities', next);
  const setParties = (next: IntervenerPartyDto[]) => set('intervenerParties', next);

  const addParty = (role: IntervenerPartyRole) => {
    const key = newLocalKey();
    setParties([
      ...parties,
      { role, nature: 'natural', representationType: 'أصالة', addressType: 'عنوان' },
    ]);
    setPartyKeys((keys) => [...keys, key]);
  };

  const updateParty = (index: number, patch: Partial<IntervenerPartyDto>) =>
    setParties(parties.map((p, i) => (i === index ? { ...p, ...patch } : p)));

  const removeParty = (index: number) => {
    setParties(parties.filter((_, i) => i !== index));
    setPartyKeys((keys) => keys.filter((_, i) => i !== index));
  };

  const removeRepresentative = (index: number) =>
    updateParty(index, {
      representativeName: '',
      representativeFather: '',
      representativeFamily: '',
      representativeCapacity: '',
      representativeAddressType: '',
      representativeAddress: '',
    });

  const applyPick = (entry: PublicEntityEntryDto) => {
    if (!pickTarget) return;
    if (pickTarget.kind === 'entity') {
      setEntities([
        {
          name: entry.canonicalName,
          branch: entry.branchName,
          governorate: entry.governorate,
          registryId: entry.id,
        },
      ]);
    } else {
      updateParty(pickTarget.index, {
        name: entry.canonicalName,
        nature: 'public',
        entityBranch: entry.branchName,
        governorate: entry.governorate,
        registryId: entry.id,
      });
    }
    setPickTarget(null);
  };

  const renderParty = (party: IntervenerPartyDto, index: number) => {
    const nature = party.nature ?? 'natural';
    const isEstate = isEstateRepresentation(party.representationType);
    const repPresent = hasRepresentative(party);
    const partyKey = partyKeys[index] ?? (party.id != null ? `id-${party.id}` : `fallback-${index}`);
    return (
      <div key={partyKey} className="rounded-lg border border-gray-200 p-3 mb-3 space-y-2">
        <div className="flex flex-wrap items-end gap-2">
          <SelectInput
            id={`intervener-party-${index}-nature`}
            label="الطبيعة"
            value={NATURE_LABELS[nature]}
            options={NATURE_OPTIONS}
            onChange={(label) => {
              const nextNature = NATURE_VALUES[label as (typeof NATURE_OPTIONS)[number]];
              updateParty(index, {
                nature: nextNature,
                name: nextNature === 'public' ? '' : party.name,
                registryId: nextNature === 'public' ? party.registryId ?? null : null,
              });
            }}
          />
          {nature === 'public' ? (
            <div className="flex flex-wrap items-end gap-2">
              <div>
                <span className="block text-xs font-bold text-gray-600 mb-1">الجهة العامة</span>
                <input
                  aria-label="اسم الجهة العامة"
                  value={party.name ?? ''}
                  readOnly
                  placeholder="اختر من السجل المرجعي…"
                  className="min-h-11 border border-gray-300 bg-gray-50 rounded-lg px-3 py-2 text-sm cursor-not-allowed"
                />
              </div>
              <button
                type="button"
                onClick={() => setPickTarget({ kind: 'party', index })}
                className="border border-brand-200 text-brand-800 hover:bg-brand-50 rounded-lg px-3 py-2 text-xs min-h-11"
              >
                {party.registryId != null ? 'تغيير من السجل…' : 'اختيار من السجل…'}
              </button>
            </div>
          ) : (
            <>
              <FieldInput
                id={`intervener-party-${index}-name`}
                label={nature === 'legal' ? 'الاسم الاعتباري' : 'الاسم'}
                value={party.name ?? ''}
                onChange={(v) => updateParty(index, { name: v })}
              />
              {nature === 'natural' && (
                <>
                  <FieldInput id={`intervener-party-${index}-father`} label="الأب" value={party.father ?? ''} onChange={(v) => updateParty(index, { father: v })} />
                  <FieldInput id={`intervener-party-${index}-family`} label="العائلة" value={party.family ?? ''} onChange={(v) => updateParty(index, { family: v })} />
                  <div className="w-full">
                    <NaturalPersonIdentityDetails
                      idPrefix={`intervener-party-${index}`}
                      hasStoredDetails={hasNaturalPersonIdentityDetails(party)}
                    >
                      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-2">
                        <FieldInput id={`intervener-party-${index}-mother`} label="اسم الأم" value={party.mother ?? ''} onChange={(v) => updateParty(index, { mother: v })} />
                        <FieldInput id={`intervener-party-${index}-birth`} label="مكان وتاريخ الولادة" value={party.birth ?? ''} onChange={(v) => updateParty(index, { birth: v })} />
                        <FieldInput id={`intervener-party-${index}-register`} label="مكان ورقم القيد" value={party.register ?? ''} onChange={(v) => updateParty(index, { register: v })} />
                        <FieldInput id={`intervener-party-${index}-national`} label="الرقم الوطني" value={party.nationalId ?? ''} onChange={(v) => updateParty(index, { nationalId: v })} />
                      </div>
                    </NaturalPersonIdentityDetails>
                  </div>
                  <div>
                    <label htmlFor={`intervener-party-${index}-address-type`} className="block text-xs font-bold text-gray-600 mb-1">
                      نوع العنوان
                    </label>
                    <select
                      id={`intervener-party-${index}-address-type`}
                      value={party.addressType ?? 'عنوان'}
                      onChange={(e) => updateParty(index, { addressType: e.target.value })}
                      className={selectCls}
                    >
                      {HEIR_ADDRESS_TYPE_OPTIONS.map((o) => (
                        <option key={o.value} value={o.value}>{o.label}</option>
                      ))}
                    </select>
                  </div>
                  <FieldInput
                    id={`intervener-party-${index}-address`}
                    label={heirAddressLabelOf(party.addressType)}
                    value={party.address ?? ''}
                    onChange={(v) => updateParty(index, { address: v })}
                  />
                  <div>
                    <label htmlFor={`intervener-party-${index}-representation`} className="block text-xs font-bold text-gray-600 mb-1">
                      صفة التمثيل
                    </label>
                    <select
                      id={`intervener-party-${index}-representation`}
                      value={party.representationType ?? 'أصالة'}
                      onChange={(e) => updateParty(index, { representationType: e.target.value })}
                      className={selectCls}
                    >
                      {REPRESENTATION_TYPES.map((o) => (
                        <option key={o}>{o}</option>
                      ))}
                    </select>
                  </div>
                  {isEstate && (
                    <>
                      <FieldInput id={`intervener-party-${index}-deceased-name`} label="اسم المورث" value={party.deceasedName ?? ''} onChange={(v) => updateParty(index, { deceasedName: v })} />
                      <FieldInput id={`intervener-party-${index}-deceased-father`} label="اسم أب المورث" value={party.deceasedFather ?? ''} onChange={(v) => updateParty(index, { deceasedFather: v })} />
                      <FieldInput id={`intervener-party-${index}-deceased-family`} label="عائلة المورث" value={party.deceasedFamily ?? ''} onChange={(v) => updateParty(index, { deceasedFamily: v })} />
                    </>
                  )}
                </>
              )}
              {nature === 'legal' && (
                <>
                  <FieldInput id={`intervener-party-${index}-reg-number`} label="رقم التسجيل" value={party.registrationNumber ?? ''} onChange={(v) => updateParty(index, { registrationNumber: v })} />
                  <FieldInput id={`intervener-party-${index}-represented-by`} label="من يمثلها" value={party.representedBy ?? ''} onChange={(v) => updateParty(index, { representedBy: v })} />
                  <FieldInput id={`intervener-party-${index}-governorate`} label="المحافظة" value={party.governorate ?? ''} onChange={(v) => updateParty(index, { governorate: v })} />
                  <FieldInput id={`intervener-party-${index}-legal-address`} label="العنوان" value={party.address ?? ''} onChange={(v) => updateParty(index, { address: v })} />
                </>
              )}
            </>
          )}
          <button
            type="button"
            onClick={() => removeParty(index)}
            className="text-danger-600 text-xs hover:underline min-h-11 px-2 self-center"
          >
            ✖ حذف
          </button>
        </div>

        {nature === 'natural' && (
          <div className="border-t border-dashed border-gray-200 pt-2">
            {!repPresent ? (
              <button
                type="button"
                onClick={() =>
                  updateParty(index, { representativeCapacity: 'ولي', representativeAddressType: 'عنوان' })
                }
                className="bg-brand-700 hover:bg-brand-600 text-white text-xs font-bold rounded-md px-3 py-2 min-h-11"
              >
                ＋ إضافة ممثل شرعي
              </button>
            ) : (
              <RepresentativeEditor
                idPrefix={`intervener-party-${index}`}
                mode="address"
                representative={party}
                onSet={(key, value) =>
                  updateParty(index, { [key]: value } as Partial<IntervenerPartyDto>)
                }
                onRemove={() => removeRepresentative(index)}
              />
            )}
          </div>
        )}
      </div>
    );
  };

  const roleSection = (role: IntervenerPartyRole) => {
    const rows = parties
      .map((p, index) => ({ party: p, index }))
      .filter((x) => (x.party.role ?? 'applicant') === role);
    return (
      <div className="mb-4">
        <div className="flex flex-wrap items-center justify-between gap-2 mb-2">
          <h3 className="text-sm font-bold text-gray-700">{ROLE_LABEL[role]}</h3>
          <button
            type="button"
            onClick={() => addParty(role)}
            className="bg-brand-700 hover:bg-brand-600 text-white text-xs font-bold rounded-md px-3 py-2 min-h-11"
          >
            + إضافة {ROLE_LABEL[role]}
          </button>
        </div>
        {rows.length === 0 ? (
          <p className="text-xs text-gray-500">لم يُضف أي طرف بعد.</p>
        ) : (
          rows.map((x) => renderParty(x.party, x.index))
        )}
      </div>
    );
  };

  return (
    <>
      <FormSectionTitle title="الجهة العامة المتدخلة وبيانات التدخل" />
      <div className="grid grid-cols-1 md:grid-cols-3 gap-3 mb-4">
        <FieldInput
          id="interventionDate"
          label="تاريخ التدخل"
          value={form.interventionDate ?? ''}
          placeholder="مثال: 1/8/2026"
          onChange={(v) => set('interventionDate', v)}
        />
        <FieldInput
          id="publicEntityLetterNumber"
          label="رقم كتاب الجهة العامة"
          value={form.publicEntityLetterNumber ?? ''}
          onChange={(v) => set('publicEntityLetterNumber', v)}
        />
        <FieldInput
          id="publicEntityLetterDate"
          label="تاريخ كتاب الجهة العامة"
          value={form.publicEntityLetterDate ?? ''}
          placeholder="مثال: 1/8/2026"
          onChange={(v) => set('publicEntityLetterDate', v)}
        />
      </div>

      <div className="rounded-lg bg-gray-50 border border-gray-200 p-3 mb-4">
        <p className="text-xs font-bold text-gray-600 mb-2">الجهة العامة طالبة التدخل</p>
        {entities.length === 0 ? (
          <button
            type="button"
            onClick={() => setPickTarget({ kind: 'entity' })}
            className="border border-brand-200 text-brand-800 hover:bg-brand-50 rounded-lg px-3 py-2 text-xs min-h-11"
          >
            اختيار من السجل المرجعي…
          </button>
        ) : (
          <div className="flex flex-wrap items-center gap-2">
            <input
              aria-label="اسم الجهة العامة المتدخلة"
              value={entities[0].name ?? ''}
              readOnly
              className="min-h-11 w-full sm:w-64 border border-gray-300 bg-gray-50 rounded-lg px-3 py-2 text-sm cursor-not-allowed"
            />
            <input
              aria-label="فرع الجهة العامة المتدخلة"
              value={entities[0].branch ?? ''}
              readOnly
              className="min-h-11 w-full sm:w-40 border border-gray-300 bg-gray-50 rounded-lg px-3 py-2 text-sm cursor-not-allowed"
            />
            <input
              aria-label="محافظة الجهة العامة المتدخلة"
              value={entities[0].governorate ?? ''}
              readOnly
              className="min-h-11 w-full sm:w-40 border border-gray-300 bg-gray-50 rounded-lg px-3 py-2 text-sm cursor-not-allowed"
            />
            <button
              type="button"
              onClick={() => setPickTarget({ kind: 'entity' })}
              className="border border-brand-200 text-brand-800 hover:bg-brand-50 rounded-lg px-3 py-2 text-xs min-h-11"
            >
              تغيير من السجل…
            </button>
            <button
              type="button"
              onClick={() => setEntities([])}
              className="text-danger-600 text-xs hover:underline min-h-11 px-2"
            >
              ✖ حذف
            </button>
          </div>
        )}
      </div>

      <FormSectionTitle title="أطراف الملف التنفيذي (الأصليون)" />
      {roleSection('applicant')}
      {roleSection('executed')}

      <FormSectionTitle title="موضوع التدخل والمبالغ" />
      <div className="grid grid-cols-1 md:grid-cols-2 gap-3 mb-3">
        <SelectInput
          id="intervener-contract-type"
          label="نوع السند"
          value={isBanking ? CONTRACT_TYPE_BANKING : CONTRACT_TYPE_ORDINARY}
          options={[CONTRACT_TYPE_BANKING, CONTRACT_TYPE_ORDINARY]}
          onChange={(v) => set('contractTypeSelector', v)}
        />
      </div>
      <div className="rounded-lg bg-gray-50 border border-gray-200 p-4 mb-3">
        <MultiAmountEditor
          idPrefix="intervener"
          amountKeys={activeAmountKeys}
          currencyKeys={isBanking ? bankingCurrencyKeys : ordinaryCurrencyKeys}
          values={form}
          onSet={(k, v) => set(k as keyof DocumentUpsertRequest, v)}
          slots={visibleSlots}
          onSlotsChange={setAmountSlots}
          firstLabel="المبلغ المطالب به"
          otherLabel={(i) => (i === 1 ? 'المبلغ الثاني' : 'المبلغ الثالث')}
        />
      </div>
      {!isBanking && (
        <div className="mb-3">
          <FieldInput
            id="intervener-inclusion-text"
            label="المتضمن"
            value={form.inclusionText ?? ''}
            onChange={(v) => set('inclusionText', v)}
          />
        </div>
      )}
      <div className="mb-3">
        <label htmlFor="interventionSubject" className="block text-xs font-bold text-gray-600 mb-1">
          موضوع التدخل
        </label>
        <textarea
          id="interventionSubject"
          value={form.interventionSubject ?? ''}
          onChange={(e) => set('interventionSubject', e.target.value)}
          rows={4}
          placeholder="وصف المطالبة…"
          className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-brand-500"
        />
      </div>

      {pickTarget && (
        <PublicEntityPickerModal onClose={() => setPickTarget(null)} onPick={applyPick} />
      )}
    </>
  );
}
