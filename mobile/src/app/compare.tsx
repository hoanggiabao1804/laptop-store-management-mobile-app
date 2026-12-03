import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { FlatList, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import {
  getProductPage,
  type Product,
  type Sku,
} from '@/features/products/api';
import { ProductImage } from '@/components/product-image';
import { Button, Empty, Field, Header, Loading } from '@/components/ui';
import { colors, money, ui } from '@/theme/tokens';
type Choice = { product: Product; sku: Sku };
export default function CompareScreen() {
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const [choices, setChoices] = useState<Choice[]>([]);
  useEffect(() => {
    const timer = setTimeout(() => setTerm(search), 300);
    return () => clearTimeout(timer);
  }, [search]);
  const products = useQuery({
    queryKey: ['compare-products', term],
    queryFn: () => getProductPage(term),
    enabled: choices.length < 2,
  });
  const specs = [
    ...new Set(
      choices.flatMap((choice) => Object.keys(choice.sku.specs ?? {}))
    ),
  ];
  return (
    <SafeAreaView style={ui.screen}>
      <FlatList
        contentContainerStyle={ui.content}
        data={choices.length < 2 ? (products.data?.items ?? []) : []}
        keyExtractor={(product) => product.id}
        keyboardShouldPersistTaps="handled"
        ListHeaderComponent={
          <View style={{ gap: 20 }}>
            <Header
              title="So sánh cấu hình"
              back
              subtitle="Chọn hai SKU để đối chiếu giá, tồn kho và thông số."
            />
            {choices.length ? (
              <ScrollView horizontal contentContainerStyle={{ gap: 12 }}>
                {choices.map((choice) => (
                  <View key={choice.sku.id} style={[ui.card, { width: 230 }]}>
                    <ProductImage
                      uri={choice.product.imageUrl}
                      name={choice.product.name}
                    />
                    <Text style={ui.heading}>{choice.product.name}</Text>
                    <Text style={ui.muted}>{choice.sku.name}</Text>
                    <Button
                      label="Bỏ lựa chọn"
                      variant="ghost"
                      onPress={() =>
                        setChoices(
                          choices.filter(
                            (item) => item.sku.id !== choice.sku.id
                          )
                        )
                      }
                    />
                  </View>
                ))}
              </ScrollView>
            ) : null}
            {choices.length === 2 ? (
              <>
                <Text style={ui.heading}>Đối chiếu hai cấu hình</Text>
                <Text style={ui.muted}>Vuốt ngang để xem đầy đủ bảng.</Text>
                <ScrollView horizontal>
                  <View style={s.table}>
                    {[
                      [
                        'Cấu hình',
                        ...choices.map((c) => c.sku.name ?? c.sku.code ?? ''),
                      ],
                      [
                        'Giá bán',
                        ...choices.map((c) => money(c.sku.priceVnd ?? 0)),
                      ],
                      [
                        'Tồn khả dụng',
                        ...choices.map((c) => String(c.sku.available ?? 0)),
                      ],
                      [
                        'Bảo hành',
                        ...choices.map(
                          (c) => `${c.sku.warrantyMonths ?? 0} tháng`
                        ),
                      ],
                      ...specs.map((key) => [
                        key,
                        ...choices.map(
                          (c) => c.sku.specs?.[key] ?? 'Chưa có thông tin'
                        ),
                      ]),
                    ].map(([label, ...values]) => (
                      <View key={label} style={s.row}>
                        <Text style={[s.cell, s.label]}>{label}</Text>
                        {values.map((value, index) => (
                          <Text key={index} style={s.cell}>
                            {value}
                          </Text>
                        ))}
                      </View>
                    ))}
                  </View>
                </ScrollView>
              </>
            ) : (
              <>
                <Field
                  label={`Tìm cấu hình thứ ${choices.length + 1}`}
                  value={search}
                  onChangeText={setSearch}
                  placeholder="Tên sản phẩm hoặc mã SKU"
                />
                <Text style={ui.muted}>
                  Tối đa 20 sản phẩm mỗi lần tìm. Nhập từ khóa để tìm chính xác
                  hơn.
                </Text>
                {products.isLoading ? (
                  <Loading />
                ) : products.isError ? (
                  <Empty
                    title="Chưa tải được sản phẩm"
                    description={products.error.message}
                    action="Thử lại"
                    onAction={() => void products.refetch()}
                  />
                ) : !products.data?.items.length ? (
                  <Empty
                    title="Không có sản phẩm phù hợp"
                    description="Thử tìm theo thương hiệu hoặc mã SKU."
                  />
                ) : null}
              </>
            )}
          </View>
        }
        renderItem={({ item: product }) => (
          <View style={ui.card}>
            <Text style={ui.heading}>{product.name}</Text>
            {product.skus?.map((sku) => (
              <Button
                key={sku.id}
                label={sku.name ?? sku.code ?? 'Chọn cấu hình'}
                variant="secondary"
                disabled={choices.some((choice) => choice.sku.id === sku.id)}
                onPress={() => setChoices([...choices, { product, sku }])}
              />
            ))}
          </View>
        )}
      />
    </SafeAreaView>
  );
}
const s = StyleSheet.create({
  table: {
    backgroundColor: colors.surface,
    borderRadius: 16,
    overflow: 'hidden',
  },
  row: {
    flexDirection: 'row',
    borderBottomWidth: 1,
    borderColor: colors.border,
  },
  cell: {
    width: 190,
    padding: 16,
    color: colors.ink,
    fontSize: 15,
    lineHeight: 23,
  },
  label: { width: 130, backgroundColor: colors.primarySoft, fontWeight: '600' },
});
