import { describe, it, expect, beforeEach } from 'vitest';
import {
  clearUserLocalState,
  rememberAuthenticatedUser,
  loadRememberedAuthenticatedUser,
  forgetAuthenticatedUser,
  prepareLocalStateForUser,
} from './userLocalState';

describe('clearUserLocalState', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
  });

  it('يمسح مسودة المنتدى وموضع القائمة وآخر ملف مفتوح (بيانات جهاز مشترك)', () => {
    localStorage.setItem('forum:composer-draft', 'نص المستخدم السابق');
    sessionStorage.setItem(
      'documentsListPosition',
      JSON.stringify({ query: 'اسم متقاضٍ', page: 1 }),
    );
    sessionStorage.setItem(
      'lastViewedDocument',
      JSON.stringify({ version: 2, userId: 1, documentId: 7 }),
    );
    sessionStorage.setItem('lastViewedDocumentId', '7');

    clearUserLocalState();

    expect(localStorage.getItem('forum:composer-draft')).toBeNull();
    expect(sessionStorage.getItem('documentsListPosition')).toBeNull();
    expect(sessionStorage.getItem('lastViewedDocument')).toBeNull();
    expect(sessionStorage.getItem('lastViewedDocumentId')).toBeNull();
  });

  it('يتذكّر هوية آخر مستخدم ويحفظ مسودة المستخدم نفسه بعد إعادة التحميل', () => {
    rememberAuthenticatedUser(1);
    localStorage.setItem('forum:composer-draft', 'مسودة صاحبها');

    prepareLocalStateForUser(1);

    expect(loadRememberedAuthenticatedUser()).toBe(1);
    expect(localStorage.getItem('forum:composer-draft')).toBe('مسودة صاحبها');
  });

  it('مستخدم مختلف أو جلسة بلا تذكّر تمسح مسودة سابقه', () => {
    rememberAuthenticatedUser(1);
    localStorage.setItem('forum:composer-draft', 'مسودة سابقة');
    prepareLocalStateForUser(2);
    expect(localStorage.getItem('forum:composer-draft')).toBeNull();
    expect(loadRememberedAuthenticatedUser()).toBe(2);

    localStorage.setItem('forum:composer-draft', 'مسودة أخرى');
    forgetAuthenticatedUser();
    prepareLocalStateForUser(2);
    expect(loadRememberedAuthenticatedUser()).toBe(2);
    expect(localStorage.getItem('forum:composer-draft')).toBeNull();
  });

  it('لا يرمي إذا كان التخزين محجوبًا', () => {
    const originalSetItem = Storage.prototype.removeItem;
    Storage.prototype.removeItem = () => {
      throw new Error('storage blocked');
    };
    try {
      expect(() => clearUserLocalState()).not.toThrow();
    } finally {
      Storage.prototype.removeItem = originalSetItem;
    }
  });
});
