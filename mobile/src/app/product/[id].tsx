import { useQuery } from '@tanstack/react-query';
import { router, useLocalSearchParams } from 'expo-router';
import { useState } from 'react';
import { Linking, Pressable, StyleSheet, Text, View } from 'react-native';
import { getProduct } from '@/features/products/api';
import { useCart } from '@/features/orders/cart';
import { ProductImage } from '@/components/product-image';
import {
  Badge,
  Button,
  Empty,
  Header,
  Icon,
  IconButton,
  Loading,
  Notice,
  Screen,
} from '@/components/ui';
import { colors, money, ui } from '@/theme/tokens';
export default function ProductDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const product = useQuery({
    queryKey: ['product', id],
    queryFn: () => getProduct(id),
    enabled: Boolean(id),
  });
  const [selected, setSelected] = useState('');
  const [error, setError] = useState('');
  const add = useCart((s) => s.add);
  const data = product.data;
  const sku = data?.skus?.find((s) => s.id === selected) ?? data?.skus?.[0];
  return (
    <Screen>
      <Header
        title="Chi tiết sản phẩm"
        back
        right={
          <IconButton
            icon="bag-handle-outline"
            label="Mở giỏ hàng"
            onPress={() => router.push('/cart')}
          />
        }
      />
      {product.isLoading ? (
        <Loading />
      ) : product.isError ? (
        <Empty
          title="Chưa tải được sản phẩm"
          description={product.error.message}
          action="Thử lại"
          onAction={() => void product.refetch()}
        />
      ) : data ? (
        <>
          <View style={s.photo}>
            <ProductImage
              large
              uri={data.imageUrl}
              name={data.imageAlt ?? data.name}
            />
            <Text style={s.caption}>
              Ảnh minh họa dòng sản phẩm. Cấu hình theo SKU bên dưới.
            </Text>
          </View>
          <View style={{ gap: 8 }}>
            <Text style={ui.muted}>
              {data.brand} / {data.categoryName}
            </Text>
            <Text style={ui.title}>{data.name}</Text>
            <Text style={s.price}>
              {money(sku?.priceVnd ?? data.salePriceVnd ?? 0)}
            </Text>
            <Text style={ui.body}>{data.description}</Text>
          </View>
          <View style={{ gap: 12 }}>
            <Text style={ui.heading}>Chọn cấu hình</Text>
            {data.skus?.map((item) => (
              <Pressable
                key={item.id}
                accessibilityRole="radio"
                accessibilityState={{ checked: sku?.id === item.id }}
                onPress={() => setSelected(item.id)}
                style={[s.sku, sku?.id === item.id && s.skuSelected]}
              >
                <View style={ui.row}>
                  <Icon
                    name={
                      sku?.id === item.id
                        ? 'radio-button-on'
                        : 'radio-button-off'
                    }
                  />
                  <View style={{ flex: 1, gap: 4 }}>
                    <Text style={ui.label}>{item.name}</Text>
                    <Text selectable style={ui.muted}>
                      {item.code}
                    </Text>
                  </View>
                </View>
                <View style={ui.between}>
                  <Text style={ui.price}>{money(item.priceVnd ?? 0)}</Text>
                  <Badge
                    value={
                      (item.available ?? 0) > 0 ? 'IN_STOCK' : 'OUT_OF_STOCK'
                    }
                    label={`Còn ${item.available ?? 0} sản phẩm`}
                  />
                </View>
              </Pressable>
            ))}
          </View>
          {sku ? (
            <>
              <View style={ui.card}>
                <Text style={ui.heading}>Thông số cấu hình</Text>
                {Object.entries(sku.specs ?? {}).map(([label, value]) => (
                  <View key={label} style={s.spec}>
                    <Text style={[ui.muted, { flex: 1 }]}>{label}</Text>
                    <Text style={[ui.body, { flex: 1, fontWeight: '600' }]}>
                      {value}
                    </Text>
                  </View>
                ))}
              </View>
              <View style={ui.card}>
                <View style={ui.row}>
                  <Icon name="shield-checkmark-outline" />
                  <Text style={ui.heading}>Bảo hành & giao hàng</Text>
                </View>
                <Text style={ui.body}>
                  {sku.warrantyPolicy ??
                    `Bảo hành ${sku.warrantyMonths ?? 0} tháng.`}
                </Text>
                <Text style={ui.muted}>
                  {sku.serialTracked
                    ? 'Cần đối chiếu số serial khi bàn giao sản phẩm.'
                    : 'Sản phẩm không yêu cầu quản lý serial.'}
                </Text>
              </View>
              <Button
                label={
                  (sku.available ?? 0) > 0
                    ? 'Thêm cấu hình vào giỏ'
                    : 'Cấu hình này đã hết hàng'
                }
                icon="bag-add-outline"
                disabled={(sku.available ?? 0) <= 0}
                onPress={() => {
                  add(data, sku);
                  router.push('/cart');
                }}
              />
            </>
          ) : (
            <Notice kind="info" text="Sản phẩm chưa có cấu hình đang bán." />
          )}
          {data.imageSourceUrl ? (
            <Button
              label="Nguồn ảnh minh họa"
              icon="open-outline"
              variant="ghost"
              onPress={() => {
                void Linking.openURL(data.imageSourceUrl!).catch(() =>
                  setError('Không mở được nguồn ảnh. Vui lòng thử lại.')
                );
              }}
            />
          ) : null}
          {error ? <Notice text={error} /> : null}
        </>
      ) : null}
    </Screen>
  );
}
const s = StyleSheet.create({
  photo: {
    backgroundColor: colors.surface,
    borderRadius: 20,
    padding: 16,
    gap: 12,
  },
  caption: {
    fontSize: 12,
    lineHeight: 18,
    textAlign: 'center',
    color: colors.muted,
  },
  price: {
    fontSize: 28,
    fontWeight: '800',
    color: colors.primary,
    marginVertical: 8,
    fontVariant: ['tabular-nums'],
  },
  sku: {
    backgroundColor: colors.surface,
    padding: 16,
    borderRadius: 14,
    borderWidth: 1,
    borderColor: colors.inputBorder,
    gap: 14,
  },
  skuSelected: {
    borderColor: colors.primary,
    backgroundColor: colors.primarySoft,
  },
  spec: {
    flexDirection: 'row',
    gap: 16,
    paddingVertical: 10,
    borderBottomWidth: StyleSheet.hairlineWidth,
    borderColor: colors.border,
  },
});
