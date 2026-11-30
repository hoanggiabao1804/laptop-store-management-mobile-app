import * as SecureStore from 'expo-secure-store';
import { create } from 'zustand';
import { apiUrl, setAccessToken, setRefreshHandler } from '@/api/client';

export type StaffProfile = {
  id: string;
  displayName: string;
  username: string;
  role: string;
  storeId: string;
};

type SessionState = {
  accessToken: string | null;
  refreshToken: string | null;
  profile: StaffProfile | null;
  hydrated: boolean;
  restore: () => Promise<void>;
  login: (token: string, refreshToken: string, profile: StaffProfile) => Promise<void>;
  clear: () => Promise<void>;
};

export const useSessionStore = create<SessionState>((set) => ({
  accessToken: null,
  refreshToken: null,
  profile: null,
  hydrated: false,
  restore: async () => {
    const [accessToken, refreshToken, profile] = await Promise.all([
      SecureStore.getItemAsync('laptop_staff_access'),
      SecureStore.getItemAsync('laptop_staff_refresh'),
      SecureStore.getItemAsync('laptop_staff_profile'),
    ]);
    const parsedProfile = profile ? JSON.parse(profile) as StaffProfile : null;
    setAccessToken(accessToken);
    setRefreshHandler(null);
    if (accessToken && refreshToken) {
      setRefreshHandler(async () => {
        if (!apiUrl) return null;
        try {
          const response = await fetch(`${apiUrl}/auth/refresh`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
            body: JSON.stringify({ refreshToken }),
          });
          if (!response.ok) return null;
          const data = await response.json() as { accessToken?: string; access_token?: string; refreshToken?: string; refresh_token?: string };
          const nextAccessToken = data.accessToken ?? data.access_token;
          if (!nextAccessToken) return null;
          const nextRefreshToken = data.refreshToken ?? data.refresh_token ?? refreshToken;
          await Promise.all([
            SecureStore.setItemAsync('laptop_staff_access', nextAccessToken),
            SecureStore.setItemAsync('laptop_staff_refresh', nextRefreshToken),
          ]);
          setAccessToken(nextAccessToken);
          set({ accessToken: nextAccessToken, refreshToken: nextRefreshToken });
          return nextAccessToken;
        } catch {
          return null;
        }
      });
    }
    set({ accessToken, refreshToken, profile: parsedProfile, hydrated: true });
  },
  login: async (accessToken, refreshToken, profile) => {
    await Promise.all([
      SecureStore.setItemAsync('laptop_staff_access', accessToken),
      SecureStore.setItemAsync('laptop_staff_refresh', refreshToken),
      SecureStore.setItemAsync('laptop_staff_profile', JSON.stringify(profile)),
    ]);
    setAccessToken(accessToken);
    setRefreshHandler(async () => {
      if (!apiUrl) return null;
      try {
        const response = await fetch(`${apiUrl}/auth/refresh`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
          body: JSON.stringify({ refreshToken }),
        });
        if (!response.ok) return null;
        const data = await response.json() as { accessToken?: string; access_token?: string; refreshToken?: string; refresh_token?: string };
        const nextAccessToken = data.accessToken ?? data.access_token;
        if (!nextAccessToken) return null;
        const nextRefreshToken = data.refreshToken ?? data.refresh_token ?? refreshToken;
        await Promise.all([
          SecureStore.setItemAsync('laptop_staff_access', nextAccessToken),
          SecureStore.setItemAsync('laptop_staff_refresh', nextRefreshToken),
        ]);
        setAccessToken(nextAccessToken);
        set({ accessToken: nextAccessToken, refreshToken: nextRefreshToken });
        return nextAccessToken;
      } catch {
        return null;
      }
    });
    set({ accessToken, refreshToken, profile, hydrated: true });
  },
  clear: async () => {
    await Promise.all([
      SecureStore.deleteItemAsync('laptop_staff_access'),
      SecureStore.deleteItemAsync('laptop_staff_refresh'),
      SecureStore.deleteItemAsync('laptop_staff_profile'),
    ]);
    setAccessToken(null);
    setRefreshHandler(null);
    set({ accessToken: null, refreshToken: null, profile: null, hydrated: true });
  },
}));
