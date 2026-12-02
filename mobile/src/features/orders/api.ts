import { apiRequest } from '@/api/client';

export type OrderStatus = 'DRAFT' | 'CONFIRMED' | 'COMPLETED' | 'CANCELLED';
export type PaymentStatus = 'UNPAID' | 'PENDING_VERIFICATION' | 'PAID';
export type OrderLine = { id: string; skuId: string; skuName: string; productName: string; skuCode: string; quantity: number; unitPriceVnd: number; lineTotalVnd: number; serialTracked: boolean; warrantyMonths: number; serials: string[] };
export type Approval = { id: string; status: 'PENDING' | 'APPROVED' | 'REJECTED' | 'APPLIED' | 'CANCELLED' | 'INVALIDATED'; orderVersion: number; discountVnd: number; proposedTotalVnd: number; reason?: string; reviewNote?: string; closeReason?: string };
export type Order = {
  id: string; code: string; version: number; status: OrderStatus; paymentStatus: PaymentStatus;
  customerId: string | null; customerName?: string; items: OrderLine[];
  subtotalVnd: number; discountVnd: number; totalVnd: number; createdAt: string; approval: Approval | null;
};
export type DraftInput = { customerId: string | null; items: { skuId: string; quantity: number }[]; version?: number };
export type OrderList = { items: Order[]; page: number; pageSize: number; total: number };

export const listOrders = (page = 1) => apiRequest<OrderList>(`/orders?page=${page}&pageSize=20`);
export const getOrder = (id: string) => apiRequest<Order>(`/orders/${encodeURIComponent(id)}`);
export const createDraft = (input: DraftInput) => apiRequest<Order>('/orders', { method: 'POST', body: JSON.stringify(input) });
export const updateDraft = (id: string, input: DraftInput) => apiRequest<Order>(`/orders/${encodeURIComponent(id)}`, { method: 'PATCH', body: JSON.stringify(input) });
export const confirmOrder = (id: string, version: number, idempotencyKey: string, acceptedTotalVnd?: number) =>
  apiRequest<Order>(`/orders/${encodeURIComponent(id)}/confirm`, {
    method: 'POST', headers: { 'Idempotency-Key': idempotencyKey },
    body: JSON.stringify({ version, acceptedTotalVnd }),
  });
export const cancelOrder = (id: string, version: number, reason: string) =>
  apiRequest<Order>(`/orders/${encodeURIComponent(id)}/cancel`, { method: 'POST', body: JSON.stringify({ version, reason }) });
export const payOrder = (id: string, version: number, method: 'CASH' | 'BANK_TRANSFER', idempotencyKey: string) =>
  apiRequest<Order>(`/orders/${encodeURIComponent(id)}/payments`, {
    method: 'POST', headers: { 'Idempotency-Key': idempotencyKey },
    body: JSON.stringify({ version, method }),
  });
export const verifyTransfer = (id: string, version: number, approved: boolean, reason: string, idempotencyKey: string) =>
  apiRequest<Order>(`/orders/${encodeURIComponent(id)}/payments/verify`, {
    method: 'POST', headers: { 'Idempotency-Key': idempotencyKey },
    body: JSON.stringify({ version, approved, reason }),
  });
export const fulfillOrder = (id: string, version: number, lines: { skuId: string; serials: string[] }[], idempotencyKey: string) =>
  apiRequest<Order>(`/orders/${encodeURIComponent(id)}/fulfill`, {
    method: 'POST', headers: { 'Idempotency-Key': idempotencyKey },
    body: JSON.stringify({ version, lines }),
  });
export type Receipt = { orderId: string; orderCode: string; storeName: string; storeAddress: string | null; salesStaffName: string; customerName: string; customerPhoneMasked: string | null; createdAt: string; completedAt: string | null; lines: { productName: string; skuName: string; skuCode: string; quantity: number; unitPriceVnd: number; lineTotalVnd: number; serials: string[]; warrantyMonths: number; warrantyEndsAt: string | null; warrantyPolicy: string | null }[]; subtotalVnd: number; discountVnd: number; totalVnd: number; payment: { method: string; amountVnd: number; confirmedBy: string | null; confirmedAt: string | null; manualConfirmation: boolean } | null; note: string };
export const getReceipt = (id: string) => apiRequest<Receipt>(`/orders/${encodeURIComponent(id)}/receipt`);
export const requestDiscount = (id: string, version: number, discountVnd: number, reason: string) =>
  apiRequest<Approval>(`/orders/${encodeURIComponent(id)}/approval-requests`, { method: 'POST', body: JSON.stringify({ version, discountVnd, reason }) });
export const listApprovals = async (id: string) => (await apiRequest<{ items: Approval[] }>(`/orders/${encodeURIComponent(id)}/approval-requests`)).items;
export const cancelApproval = (id: string, requestId: string) =>
  apiRequest<void>(`/orders/${encodeURIComponent(id)}/approval-requests/${encodeURIComponent(requestId)}/cancel`, { method: 'POST' });
