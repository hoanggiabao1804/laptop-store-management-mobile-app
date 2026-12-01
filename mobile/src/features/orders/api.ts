import { apiRequest } from '@/api/client';

export type OrderStatus = 'DRAFT' | 'CONFIRMED' | 'COMPLETED' | 'CANCELLED';
export type PaymentStatus = 'UNPAID' | 'PENDING_VERIFICATION' | 'PAID';
export type OrderLine = { skuId: string; productName: string; skuCode: string; quantity: number; unitPriceVnd: number; serialTracked: boolean; serials?: string[] };
export type Order = {
  id: string; version: number; status: OrderStatus; paymentStatus: PaymentStatus;
  customerId: string | null; customerName?: string; items: OrderLine[];
  totalVnd: number; createdAt: string; priceChanged?: boolean;
};
export type DraftInput = { customerId: string | null; items: { skuId: string; quantity: number }[]; version?: number };
export type OrderList = { items: Order[] };

export const listOrders = async (): Promise<Order[]> => {
  const result = await apiRequest<OrderList>('/orders');
  return result.items;
};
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
