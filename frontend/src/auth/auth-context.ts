import { createContext } from 'react';
import type { LoginBranchSelectionResponse, LoginResponse, UserDto } from '../types';

export interface AuthContextValue {
  user: UserDto | null;
  loading: boolean;
  login: (
    username: string,
    password: string,
    branchId?: number | null,
  ) => Promise<LoginResponse | LoginBranchSelectionResponse>;
  logout: () => void;
  /** جلسة منتهية/مبطلة اكتشفها اعتراض 401 بعد تحميل الصفحة (لا فحص /auth/me الابتدائي). */
  sessionExpired: boolean;
  /** خطأ مؤقت في فحص الجلسة الابتدائي (5xx/شبكة) — ليس خروجًا ولا يُسقط `user`. */
  authError: string | null;
  /** إعادة فحص الجلسة الابتدائي بعد خطأ مؤقت. */
  retryAuth: () => void;
  hasFullAccess: boolean;
  isHead: boolean;
  isSubHead: boolean;
  isHeadOrSubHead: boolean;
  sectionId: number | null;
}

export const AuthContext = createContext<AuthContextValue | null>(null);
