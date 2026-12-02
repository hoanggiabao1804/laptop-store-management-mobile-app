import { apiRequest } from '@/api/client';

export type ManagerApproval = { id: string; orderId: string; orderCode: string; status: string; orderVersion: number; subtotalVnd: number; discountVnd: number; proposedTotalVnd: number; reason: string; requestedByName: string | null; createdAt: string; lines: string[] };
export const pendingApprovals = async () =>
  (await apiRequest<{ items: ManagerApproval[] }>('/admin/approval-requests?status=PENDING')).items;
export const reviewApproval = (approval: ManagerApproval, approve: boolean, note: string) =>
  apiRequest<ManagerApproval>(`/admin/approval-requests/${encodeURIComponent(approval.id)}/${approve ? 'approve' : 'reject'}`, {
    method: 'POST', body: JSON.stringify({ orderVersion: approval.orderVersion, discountVnd: approval.discountVnd, note }),
  });
