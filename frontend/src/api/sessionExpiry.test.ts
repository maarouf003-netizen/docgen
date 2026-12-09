import { describe, it, expect, vi, afterEach } from 'vitest';
import {
  SESSION_EXPIRED_EVENT,
  bumpSessionEpoch,
  currentSessionEpoch,
  isSessionExpiryPending,
  notifySessionExpired,
  resetSessionExpiryNotification,
} from './sessionExpiry';

describe('sessionExpiry', () => {
  afterEach(() => {
    resetSessionExpiryNotification();
  });

  it('يبثّ حدثًا واحدًا فقط للطلبات المتوازية، ثم يعود للعمل بعد التصفير', () => {
    const listener = vi.fn();
    window.addEventListener(SESSION_EXPIRED_EVENT, listener);
    try {
      notifySessionExpired();
      notifySessionExpired();
      expect(listener).toHaveBeenCalledTimes(1);

      resetSessionExpiryNotification();
      notifySessionExpired();
      expect(listener).toHaveBeenCalledTimes(2);
    } finally {
      window.removeEventListener(SESSION_EXPIRED_EVENT, listener);
    }
  });

  it('isSessionExpiryPending يعكس الإشارة حتى التصفير', () => {
    expect(isSessionExpiryPending()).toBe(false);
    notifySessionExpired();
    expect(isSessionExpiryPending()).toBe(true);
    resetSessionExpiryNotification();
    expect(isSessionExpiryPending()).toBe(false);
  });

  it('إعادة البث من داخل مستمع لا تكرر الحدث (حارس إعادة الدخول)', () => {
    let calls = 0;
    const listener = () => {
      calls += 1;
      notifySessionExpired();
    };
    window.addEventListener(SESSION_EXPIRED_EVENT, listener);
    try {
      notifySessionExpired();
      expect(calls).toBe(1);
    } finally {
      window.removeEventListener(SESSION_EXPIRED_EVENT, listener);
    }
  });

  it('تصفير الإشارة يزيد جيل الجلسة كي تُتجاهل ردود ما قبل المصادقة', () => {
    const before = currentSessionEpoch();
    expect(bumpSessionEpoch()).toBe(before + 1);
    expect(currentSessionEpoch()).toBe(before + 1);

    resetSessionExpiryNotification();
    expect(currentSessionEpoch()).toBe(before + 2);
  });
});
