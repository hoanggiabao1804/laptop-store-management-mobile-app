import { apiRequest } from '@/api/client';

export type Sku = {
  id: string;
  name?: string;
  code?: string;
  serialTracked?: boolean;
  priceVnd?: number;
  available?: number;
  warrantyMonths?: number;
  warrantyPolicy?: string;
  specs?: Record<string, string>;
};
export type Product = {
  id: string;
  name: string;
  brand?: string;
  categoryName?: string;
  categorySlug?: string;
  description?: string;
  imageUrl?: string | null;
  imageAlt?: string | null;
  imageSourceUrl?: string | null;
  listPriceVnd?: number;
  salePriceVnd?: number;
  maxPriceVnd?: number;
  available?: number;
  warrantyMonths?: number;
  skus?: Sku[];
};
export type ProductPage = {
  items: Product[];
  page: number;
  pageSize: number;
  total: number;
};
export type Category = { id: string; name: string; slug: string };
export function getCategories() {
  return apiRequest<{ items: Category[] }>('/categories');
}
export function getProductPage(
  search = '',
  category = '',
  page = 1,
  inStock = false
) {
  const params = new URLSearchParams({ page: String(page), pageSize: '20' });
  if (search.trim()) params.set('search', search.trim());
  if (category) params.set('category', category);
  if (inStock) params.set('inStock', 'true');
  return apiRequest<ProductPage>(`/products?${params}`);
}
export async function getProducts(
  search = '',
  category = ''
): Promise<Product[]> {
  return (await getProductPage(search, category)).items;
}
export function getProduct(id: string) {
  return apiRequest<Product>(`/products/${encodeURIComponent(id)}`);
}
