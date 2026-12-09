import { describe, it, expect, beforeEach } from 'vitest';
import { loadForumDraft, saveForumDraft, clearForumDraft } from './forumDraft';

describe('forumDraft', () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it('يحفظ المسودة ويستعيدها، والفراغ يمحو المفتاح', () => {
    expect(loadForumDraft()).toBe('');
    saveForumDraft('مسودة تنبيه عن ملف');
    expect(loadForumDraft()).toBe('مسودة تنبيه عن ملف');
    saveForumDraft('');
    expect(loadForumDraft()).toBe('');
    expect(localStorage.getItem('forum:composer-draft')).toBeNull();
  });

  it('يمسح المسودة عند الخروج حتى لا تظهر لمن يستخدم الجهاز بعده', () => {
    saveForumDraft('مسودة المستخدم السابق');
    clearForumDraft();
    expect(loadForumDraft()).toBe('');
    expect(localStorage.getItem('forum:composer-draft')).toBeNull();
  });
});
