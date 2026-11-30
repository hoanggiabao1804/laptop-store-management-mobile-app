import { apiRequest } from '@/api/client';

export type Customer = { id: string; fullName: string; phone: string; email?: string };

type CustomerResponse = { items?: Customer[]; customers?: Customer[]; data?: Customer[] } | Customer[];

export async function lookupCustomer(phone: string): Promise<Customer[]> {
  if (!phone.trim()) return [];
  const response = await apiRequest<CustomerResponse>(`/customers/lookup?phone=${encodeURIComponent(phone.trim())}`);
  return Array.isArray(response) ? response : response.items ?? response.customers ?? response.data ?? [];
}

export function createCustomer(customer: { fullName: string; phone: string; email?: string }) {
  return apiRequest<Customer>('/customers', { method: 'POST', body: JSON.stringify(customer) });
}
