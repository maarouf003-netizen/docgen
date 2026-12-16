import { StrictMode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import InstallAppBanner from './InstallAppBanner';
import {
  consumeInstallPrompt,
  getInstallPrompt,
  initInstallPrompt,
  type BeforeInstallPromptEvent,
} from '../pwa/installPrompt';

type PromptEventStub = BeforeInstallPromptEvent & {
  prompt: ReturnType<typeof vi.fn>;
};

function setViewportMatches(mobile: boolean, standalone = false) {
  Object.defineProperty(window, 'matchMedia', {
    writable: true,
    value: vi.fn().mockImplementation((query: string) => ({
      matches:
        query === '(max-width: 1023px)'
          ? mobile
          : query === '(display-mode: standalone)'
            ? standalone
            : false,
      media: query,
      onchange: null,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      addListener: vi.fn(),
      removeListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })),
  });
}

function fireBeforeInstallPrompt(outcome: 'accepted' | 'dismissed' = 'accepted'): PromptEventStub {
  const event = new Event('beforeinstallprompt', { cancelable: true }) as PromptEventStub;
  Object.defineProperty(event, 'prompt', {
    value: vi.fn().mockResolvedValue(undefined),
  });
  Object.defineProperty(event, 'userChoice', {
    value: Promise.resolve({ outcome, platform: 'web' }),
  });
  act(() => {
    window.dispatchEvent(event);
  });
  return event;
}

function clearPromptStore() {
  const existing = getInstallPrompt();
  if (existing) consumeInstallPrompt(existing);
}

beforeEach(() => {
  sessionStorage.clear();
  clearPromptStore();
  setViewportMatches(true);
  initInstallPrompt();
});

afterEach(() => {
  clearPromptStore();
  vi.restoreAllMocks();
});

describe('InstallAppBanner', () => {
  it('لا يظهر قبل إطلاق المتصفح لحدث beforeinstallprompt', () => {
    render(<InstallAppBanner />);

    expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
  });

  it('يعرض رسالة «تثبيت التطبيق» وزر «تثبيت» عند إتاحة التثبيت على الجوال', () => {
    render(<InstallAppBanner />);

    const event = fireBeforeInstallPrompt();

    expect(event.defaultPrevented).toBe(true);
    const region = screen.getByRole('region', { name: 'تثبيت التطبيق' });
    expect(region).toHaveTextContent('تثبيت التطبيق');
    expect(region).toHaveAttribute('aria-live', 'polite');
    expect(screen.getByRole('button', { name: 'تثبيت' })).toBeInTheDocument();
  });

  it('لا يظهر على سطح المكتب حتى لو أتاح المتصفح التثبيت', () => {
    setViewportMatches(false);
    render(<InstallAppBanner />);

    fireBeforeInstallPrompt();

    expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
  });

  it('لا يظهر عندما يكون التطبيق مفتوحًا في وضع standalone', () => {
    setViewportMatches(true, true);
    render(<InstallAppBanner />);

    fireBeforeInstallPrompt();

    expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
  });

  it('زر «تثبيت» يشغّل نافذة التثبيت الرسمية ثم يستبعد الحدث ويخفي الرسالة', async () => {
    const user = userEvent.setup();
    render(<InstallAppBanner />);
    const event = fireBeforeInstallPrompt('accepted');

    await user.click(screen.getByRole('button', { name: 'تثبيت' }));

    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    });
    expect(event.prompt).toHaveBeenCalledTimes(1);
    expect(getInstallPrompt()).toBeNull();
    expect(sessionStorage.getItem('docgen:pwa-install-dismissed')).toBe('1');
  });

  it('يبقى مخفيًا إذا رفض المستخدم نافذة التثبيت ولا يعيد استخدام الحدث', async () => {
    const user = userEvent.setup();
    render(<InstallAppBanner />);
    const event = fireBeforeInstallPrompt('dismissed');

    await user.click(screen.getByRole('button', { name: 'تثبيت' }));

    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    });
    expect(event.prompt).toHaveBeenCalledTimes(1);
    expect(getInstallPrompt()).toBeNull();
  });

  it('يعالج رفض prompt دون ترك الحدث معلّقًا أو كسر الواجهة', async () => {
    const user = userEvent.setup();
    render(<InstallAppBanner />);
    const event = fireBeforeInstallPrompt();
    event.prompt.mockRejectedValueOnce(new Error('prompt failed'));

    await user.click(screen.getByRole('button', { name: 'تثبيت' }));

    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    });
    expect(getInstallPrompt()).toBeNull();
  });

  it('زر الإغلاق يخفي الرسالة لبقية الجلسة الحالية فقط', async () => {
    const user = userEvent.setup();
    const first = render(<InstallAppBanner />);
    fireBeforeInstallPrompt();

    await user.click(screen.getByRole('button', { name: 'إغلاق رسالة تثبيت التطبيق' }));

    expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    expect(sessionStorage.getItem('docgen:pwa-install-dismissed')).toBe('1');
    first.unmount();

    // ضمن الجلسة نفسها تبقى مخفية.
    render(<InstallAppBanner />);
    fireBeforeInstallPrompt();
    expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
  });

  it('حدث appinstalled يخفي الرسالة ويستهلك الحدث المعلّق', () => {
    render(<InstallAppBanner />);
    fireBeforeInstallPrompt();
    expect(screen.getByRole('region', { name: 'تثبيت التطبيق' })).toBeInTheDocument();

    act(() => {
      window.dispatchEvent(new Event('appinstalled'));
    });

    expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    expect(getInstallPrompt()).toBeNull();
  });

  it('يلتقط الحدث قبل تركيب المكوّن ثم يعرض الرسالة فور التركيب', () => {
    fireBeforeInstallPrompt();

    render(<InstallAppBanner />);

    expect(screen.getByRole('region', { name: 'تثبيت التطبيق' })).toBeInTheDocument();
  });

  it('تعطل sessionStorage عند حدث appinstalled لا يرمي استثناء', () => {
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('storage blocked');
    });
    render(<InstallAppBanner />);
    fireBeforeInstallPrompt();

    expect(() => {
      act(() => {
        window.dispatchEvent(new Event('appinstalled'));
      });
    }).not.toThrow();
    expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    expect(getInstallPrompt()).toBeNull();
  });

  it('يزيل مستمع appinstalled عند إلغاء التركيب (تنظيف StrictMode)', () => {
    const addSpy = vi.spyOn(window, 'addEventListener');
    const removeSpy = vi.spyOn(window, 'removeEventListener');
    const { unmount } = render(
      <StrictMode>
        <InstallAppBanner />
      </StrictMode>,
    );
    const added = addSpy.mock.calls.filter(([type]) => type === 'appinstalled').length;

    unmount();

    const removed = removeSpy.mock.calls.filter(([type]) => type === 'appinstalled').length;
    expect(added).toBeGreaterThan(0);
    expect(removed).toBeGreaterThanOrEqual(added);
  });

  it('الحدث الأحدث يستبدل السابق ويُستخدم عند الضغط على «تثبيت»', async () => {
    const user = userEvent.setup();
    render(<InstallAppBanner />);
    const first = fireBeforeInstallPrompt();
    const second = fireBeforeInstallPrompt('accepted');

    await user.click(screen.getByRole('button', { name: 'تثبيت' }));

    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    });
    expect(first.prompt).not.toHaveBeenCalled();
    expect(second.prompt).toHaveBeenCalledTimes(1);
  });

  it('النقر المزدوج المتزامن لا يستدعي prompt أكثر من مرة', async () => {
    render(<InstallAppBanner />);
    const event = fireBeforeInstallPrompt();
    let resolvePrompt!: () => void;
    event.prompt.mockImplementation(
      () =>
        new Promise<void>((resolve) => {
          resolvePrompt = resolve;
        }),
    );
    const button = screen.getByRole('button', { name: 'تثبيت' });

    act(() => {
      button.dispatchEvent(new MouseEvent('click', { bubbles: true }));
      button.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    });

    expect(event.prompt).toHaveBeenCalledTimes(1);
    resolvePrompt();
    await waitFor(() => {
      expect(getInstallPrompt()).toBeNull();
      expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    });
  });

  it('يعمل بأمان عند تعطل sessionStorage ورميه استثناءات', async () => {
    const user = userEvent.setup();
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('storage blocked');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage blocked');
    });
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('storage blocked');
    });
    render(<InstallAppBanner />);
    const event = fireBeforeInstallPrompt();

    await user.click(screen.getByRole('button', { name: 'تثبيت' }));

    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    });
    expect(event.prompt).toHaveBeenCalledTimes(1);
  });

  it('يعمل تحت StrictMode بلا استدعاء prompt مكرر', async () => {
    const user = userEvent.setup();
    render(
      <StrictMode>
        <InstallAppBanner />
      </StrictMode>,
    );
    const event = fireBeforeInstallPrompt();

    await user.click(screen.getByRole('button', { name: 'تثبيت' }));

    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
    });
    expect(event.prompt).toHaveBeenCalledTimes(1);
  });

  it('زر الإغلاق يعمل عند تعطل sessionStorage', async () => {
    const user = userEvent.setup();
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage blocked');
    });
    render(<InstallAppBanner />);
    fireBeforeInstallPrompt();

    await user.click(screen.getByRole('button', { name: 'إغلاق رسالة تثبيت التطبيق' }));

    expect(screen.queryByRole('region', { name: 'تثبيت التطبيق' })).not.toBeInTheDocument();
  });
});
