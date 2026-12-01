import * as SecureStore from '@/storage/secure';
import { useSessionStore } from '@/store/session';

const storageKey = (operation: string, orderId: string) => `order_${useSessionStore.getState().profile?.id ?? 'unknown'}_${operation}_${orderId}`;
export async function operationKey(operation: string, orderId: string): Promise<string> {
  const key = storageKey(operation, orderId);
  const existing = await SecureStore.getItemAsync(key);
  if (existing) return existing;
  const value = `${Date.now()}-${Math.random().toString(36).slice(2)}-${Math.random().toString(36).slice(2)}`;
  await SecureStore.setItemAsync(key, value);
  return value;
}
export async function clearOperationKey(operation: string, orderId: string) {
  await SecureStore.deleteItemAsync(storageKey(operation, orderId));
}
