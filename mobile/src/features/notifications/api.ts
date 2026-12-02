import { apiRequest } from '@/api/client';
export type Notification = { id: string; type: string; title: string; body: string; orderId: string | null; approvalRequestId: string | null; createdAt: string; readAt: string | null };
export type NotificationPage = { items: Notification[]; unreadCount: number; total: number };
export const getNotifications = () => apiRequest<NotificationPage>('/me/notifications');
export const markRead = (id: string) => apiRequest<void>(`/me/notifications/${encodeURIComponent(id)}/read`, { method: 'POST' });
