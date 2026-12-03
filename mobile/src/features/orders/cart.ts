import { create } from 'zustand';
import type { Product, Sku } from '@/features/products/api';
import type { Order } from './api';

export type CartLine = {
  skuId: string;
  skuCode: string;
  productName: string;
  quantity: number;
  displayPriceVnd: number;
};
type CartState = {
  lines: CartLine[];
  customerId: string | null;
  customerName: string;
  draftId: string | null;
  version: number | null;
  add: (product: Product, sku: Sku) => void;
  quantity: (skuId: string, quantity: number) => void;
  chooseCustomer: (id: string | null, name: string) => void;
  loadDraft: (order: Order) => void;
  markSaved: (order: Order) => void;
  clear: () => void;
};
const empty = {
  lines: [],
  customerId: null,
  customerName: 'Khách lẻ',
  draftId: null,
  version: null,
};
export const useCart = create<CartState>((set) => ({
  ...empty,
  add: (product, sku) =>
    set((state) => {
      const line = state.lines.find((item) => item.skuId === sku.id);
      const lines = line
        ? state.lines.map((item) =>
            item.skuId === sku.id
              ? { ...item, quantity: item.quantity + 1 }
              : item
          )
        : [
            ...state.lines,
            {
              skuId: sku.id,
              skuCode: sku.code ?? sku.id,
              productName: product.name,
              quantity: 1,
              displayPriceVnd:
                sku.priceVnd ??
                product.salePriceVnd ??
                product.listPriceVnd ??
                0,
            },
          ];
      return { lines, version: state.draftId ? state.version : null };
    }),
  quantity: (skuId, quantity) =>
    set((state) => ({
      lines:
        quantity <= 0
          ? state.lines.filter((item) => item.skuId !== skuId)
          : state.lines.map((item) =>
              item.skuId === skuId ? { ...item, quantity } : item
            ),
    })),
  chooseCustomer: (customerId, customerName) =>
    set({ customerId, customerName }),
  loadDraft: (order) =>
    set({
      draftId: order.id,
      version: order.version,
      customerId: order.customerId,
      customerName: order.customerName ?? 'Khách lẻ',
      lines: order.items.map((item) => ({
        skuId: item.skuId,
        skuCode: item.skuCode,
        productName: item.productName,
        quantity: item.quantity,
        displayPriceVnd: item.unitPriceVnd,
      })),
    }),
  markSaved: (order) => set({ draftId: order.id, version: order.version }),
  clear: () => set(empty),
}));
