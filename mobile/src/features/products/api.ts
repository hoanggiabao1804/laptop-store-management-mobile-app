import { apiRequest } from '@/api/client';

export type Sku = { id: string; name?: string; code?: string; serialTracked?: boolean };
export type Product = {
  id: string;
  name: string;
  categoryName?: string;
  description?: string;
  listPriceVnd?: number;
  salePriceVnd?: number;
  available?: number;
  warrantyMonths?: number;
  skus?: Sku[];
};

type ProductsResponse = { items?: Product[]; products?: Product[]; data?: Product[] } | Product[];

export async function getProducts(search = '', category = ''): Promise<Product[]> {
  const params = new URLSearchParams();
  if (search) params.set('search', search);
  if (category) params.set('category', category);
  const response = await apiRequest<ProductsResponse>(`/products${params.size ? `?${params}` : ''}`);
  return Array.isArray(response) ? response : response.items ?? response.products ?? response.data ?? [];
}

export function getProduct(id: string) {
  return apiRequest<Product>(`/products/${encodeURIComponent(id)}`);
}
