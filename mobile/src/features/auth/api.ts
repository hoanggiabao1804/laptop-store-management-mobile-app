import { apiRequest } from '@/api/client';
import type { StaffProfile } from '@/store/session';

export type LoginResult = {
  accessToken: string;
  refreshToken: string;
  user: StaffProfile;
};

type LoginResponse = {
  accessToken?: string;
  access_token?: string;
  refreshToken?: string;
  refresh_token?: string;
  user?: Partial<StaffProfile>;
  profile?: Partial<StaffProfile>;
};

export async function login(username: string, password: string): Promise<LoginResult> {
  const data = await apiRequest<LoginResponse>('/auth/login', {
    method: 'POST',
    body: JSON.stringify({ username, password }),
  });
  const accessToken = data.accessToken ?? data.access_token;
  const refreshToken = data.refreshToken ?? data.refresh_token;
  const user = data.user ?? data.profile;
  if (!accessToken || !refreshToken || !user?.id) {
    throw new Error('Máy chủ trả về phiên đăng nhập không hợp lệ.');
  }
  return {
    accessToken,
    refreshToken,
    user: {
      id: user.id,
      displayName: user.displayName ?? user.username ?? username,
      username: user.username ?? username,
      role: user.role ?? 'staff',
      storeId: user.storeId ?? '',
    },
  };
}

export async function logout(): Promise<void> {
  try {
    await apiRequest<void>('/auth/logout', { method: 'POST' });
  } catch {
    // Local session cleanup must still complete when the API is unreachable.
  }
}
