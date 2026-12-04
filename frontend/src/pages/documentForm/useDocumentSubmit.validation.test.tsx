import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, renderHook } from '@testing-library/react';
import { useDocumentSubmit } from './useDocumentSubmit';
import { api } from '../../api/client';
import { createEmptyUpsertForm } from './documentFormPayload';
import {
  emptyExecutedHeir,
  emptyExecutedNaturalPerson,
  emptyExecutionApplicant,
  originalHeirsConflictMessage,
} from '../../components/form/documentFormConstants';

vi.mock('../../queryClient', () => ({
  queryClient: { invalidateQueries: vi.fn() },
}));

vi.mock('../../api/client', () => ({
  api: { post: vi.fn(), put: vi.fn() },
}));

// لا نُزيّف `validateDocumentForm` هنا: الغرض إثبات أن الحارس موصول بالنموذج الفعلي
// (الأطراف في `parties` لا في `form`)، فلا يُستدعى `api.post` عند التركيبة المرفوضة.
vi.mock('./documentFormPayload', async (importOriginal) => {
  const actual = await importOriginal<typeof import('./documentFormPayload')>();
  return { ...actual, buildDocumentPayload: () => ({}) };
});

const post = api.post as unknown as ReturnType<typeof vi.fn>;

function setup(
  parties: Record<string, unknown> = {},
) {
  const state = {
    form: {
      ...createEmptyUpsertForm(2026, 'دمشق'),
      generalEntitySide: 'executed',
      fileNumber: '1',
      fileYear: '2026',
    },
    setError: vi.fn(),
    setBusy: vi.fn(),
    setNumberWarning: vi.fn(),
    wasOriginallyStruckOff: false,
    idempotencyKey: 'idem-key',
  };
  const baseParties = {
    guarantors: [],
    borrowerHeirs: [],
    assets: [],
    executionApplicants: [],
    executedPublicEntities: [],
    executedNaturalPersons: [],
    applicantPublicEntities: [],
    isMirror: false,
    ...parties,
  };
  const references = { branchCircuits: [], circuitPickerButtonRef: { current: null } };
  const navigate = vi.fn();
  const hook = renderHook(() =>
    useDocumentSubmit({
      id: undefined,
      isEdit: false,
      currentYear: 2026,
      navigate,
      state: state as never,
      parties: baseParties as never,
      references: references as never,
    }),
  );
  return { ...hook, navigate, state };
}

describe('useDocumentSubmit · «أصالة» + ورثة (W11-F2)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('يمنع الإرسال ويعرض الرسالة قبل أي طلب', async () => {
    const { result, state, navigate } = setup({
      executionApplicants: [{
        ...emptyExecutionApplicant(),
        name: 'طالب',
        representationType: 'أصالة',
        heirs: [{ ...emptyExecutedHeir(), heirName: 'وريث' }],
      }],
    });

    await act(async () => {
      await result.current.submit();
    });

    expect(state.setError).toHaveBeenCalledWith(originalHeirsConflictMessage);
    expect(post).not.toHaveBeenCalled();
    expect(navigate).not.toHaveBeenCalled();
  });

  it('يمنع إرسال منفذ عليه «أصالة» + وريث حتى لو كان الطالب صحيحًا', async () => {
    const { result, state } = setup({
      executionApplicants: [{
        ...emptyExecutionApplicant(),
        name: 'طالب',
        representationType: 'إضافة لتركة',
        heirs: [{ ...emptyExecutedHeir(), heirName: 'وريث الطالب' }],
      }],
      executedNaturalPersons: [{
        ...emptyExecutedNaturalPerson(),
        name: 'سامر',
        representationType: 'أصالة',
        heirs: [{ ...emptyExecutedHeir(), heirName: 'وريث' }],
      }],
    });

    await act(async () => {
      await result.current.submit();
    });

    expect(state.setError).toHaveBeenCalledWith(originalHeirsConflictMessage);
    expect(post).not.toHaveBeenCalled();
  });

  it('يسمح بالإرسال عند غياب التركيبة المرفوضة', async () => {
    post.mockResolvedValueOnce({ data: { id: 11 } });
    const { result, state } = setup();

    await act(async () => {
      await result.current.submit();
    });

    expect(state.setError).not.toHaveBeenCalledWith(originalHeirsConflictMessage);
    expect(post).toHaveBeenCalledTimes(1);
  });
});
