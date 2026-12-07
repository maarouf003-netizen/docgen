import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, renderHook } from '@testing-library/react';
import { useDocumentSubmit } from './useDocumentSubmit';
import { api } from '../../api/client';

const invalidateQueries = vi.hoisted(() => vi.fn());

vi.mock('../../queryClient', () => ({
  queryClient: { invalidateQueries },
}));

vi.mock('../../api/client', () => ({
  api: { post: vi.fn(), put: vi.fn() },
}));

vi.mock('./documentFormPayload', () => ({
  buildDocumentPayload: () => ({}),
}));

vi.mock('./documentFormValidation', () => ({
  validateDocumentForm: () => null,
}));

const post = api.post as unknown as ReturnType<typeof vi.fn>;
const put = api.put as unknown as ReturnType<typeof vi.fn>;

function setup(isEdit = false) {
  const state = {
    form: {},
    setError: vi.fn(),
    setBusy: vi.fn(),
    setNumberWarning: vi.fn(),
    wasOriginallyStruckOff: false,
    idempotencyKey: 'idem-key',
  };
  const parties = {
    guarantors: [],
    borrowerHeirs: [],
    assets: [],
    executionApplicants: [],
    executedPublicEntities: [],
    executedNaturalPersons: [],
    applicantPublicEntities: [],
    isMirror: false,
  };
  const references = { branchCircuits: [], circuitPickerButtonRef: { current: null } };
  const navigate = vi.fn();
  const hook = renderHook(() =>
    useDocumentSubmit({
      id: isEdit ? '7' : undefined,
      isEdit,
      currentYear: 2026,
      navigate,
      state: state as never,
      parties: parties as never,
      references: references as never,
    }),
  );
  return { ...hook, navigate, state };
}

describe('useDocumentSubmit — حارس إبطال تفاصيل الملف', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('POST ناجح يُبطل مفتاح تفاصيل الملف قبل الانتقال إلى تفاصيل الملف المُنشأ', async () => {
    post.mockResolvedValueOnce({ data: { id: 11 } });
    const { result, navigate } = setup(false);

    await act(async () => {
      await result.current.submit();
    });

    expect(post).toHaveBeenCalledTimes(1);
    expect(invalidateQueries).toHaveBeenCalledWith({ queryKey: ['documents', 'detail'] });
    expect(navigate).toHaveBeenCalledWith('/documents/11');
  });

  it('POST بلا معرّف في الرد يسقط دفاعيًا إلى قائمة الملفات', async () => {
    post.mockResolvedValueOnce({ data: {} });
    const { result, navigate } = setup(false);

    await act(async () => {
      await result.current.submit();
    });

    expect(navigate).toHaveBeenCalledWith('/documents');
  });

  it('PUT ناجح (تعديل) يُبطل المفتاح نفسه وينتقل إلى تفاصيل الملف', async () => {
    put.mockResolvedValueOnce({ data: { id: 7 } });
    const { result, navigate } = setup(true);

    await act(async () => {
      await result.current.submit();
    });

    expect(put).toHaveBeenCalledWith('/documents/7', expect.any(Object));
    expect(invalidateQueries).toHaveBeenCalledWith({ queryKey: ['documents', 'detail'] });
    expect(navigate).toHaveBeenCalledWith('/documents/7');
  });

  it('فشل الحفظ لا يُبطل المفتاح ولا ينتقل', async () => {
    post.mockRejectedValueOnce(new Error('فشل'));
    const { result, navigate } = setup(false);

    await act(async () => {
      await result.current.submit();
    });

    expect(invalidateQueries).not.toHaveBeenCalled();
    expect(navigate).not.toHaveBeenCalled();
  });
});
