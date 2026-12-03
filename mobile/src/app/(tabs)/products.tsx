import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { memo, useEffect, useState } from 'react';
import {
  FlatList,
  Pressable,
  ScrollView,
  StyleSheet,
  Switch,
  Text,
  TextInput,
  View,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import {
  getCategories,
  getProductPage,
  type Product,
} from '@/features/products/api';
import { ProductImage } from '@/components/product-image';
import {
  Badge,
  Button,
  Empty,
  Header,
  Icon,
  IconButton,
  Loading,
} from '@/components/ui';
import { colors, money, ui } from '@/theme/tokens';

const ProductRow = memo(function ProductRow({ item }: { item: Product }) {
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`Xem ${item.name}`}
      style={({ pressed }) => [s.item, { opacity: pressed ? 0.7 : 1 }]}
      onPress={() =>
        router.push({ pathname: '/product/[id]', params: { id: item.id } })
      }
    >
      <ProductImage uri={item.imageUrl} name={item.imageAlt ?? item.name} />
      <View style={s.itemText}>
        <Text style={s.brand}>{item.brand ?? item.categoryName}</Text>
        <Text style={s.name}>{item.name}</Text>
        <Text style={s.specs} numberOfLines={2}>
          {item.skus?.[0]?.name ?? item.categoryName}
        </Text>
        <Text style={s.price}>
          {(item.maxPriceVnd ?? 0) > (item.salePriceVnd ?? 0) ? 'Từ ' : ''}
          {money(item.salePriceVnd ?? item.listPriceVnd ?? 0)}
        </Text>
        <Badge
          value={
            !item.available
              ? 'OUT_OF_STOCK'
              : item.available <= 2
                ? 'LOW_STOCK'
                : 'IN_STOCK'
          }
          label={
            item.available === undefined
              ? 'Chưa rõ tồn kho'
              : item.available === 0
                ? 'Hết hàng'
                : `Còn ${item.available} sản phẩm`
          }
        />
      </View>
    </Pressable>
  );
});
const renderProduct = ({ item }: { item: Product }) => (
  <ProductRow item={item} />
);
export default function ProductsScreen() {
  const [search, setSearch] = useState('');
  const [debounced, setDebounced] = useState('');
  const [category, setCategory] = useState('');
  const [inStock, setInStock] = useState(false);
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(search), 300);
    return () => clearTimeout(timer);
  }, [search]);
  const categories = useQuery({
    queryKey: ['categories'],
    queryFn: getCategories,
    staleTime: 300_000,
  });
  const products = useInfiniteQuery({
    queryKey: ['products', debounced, category, inStock],
    initialPageParam: 1,
    queryFn: ({ pageParam }) =>
      getProductPage(debounced, category, pageParam, inStock),
    getNextPageParam: (last) =>
      last.page * last.pageSize < last.total ? last.page + 1 : undefined,
    staleTime: 15_000,
  });
  const items = products.data?.pages.flatMap((page) => page.items) ?? [];
  return (
    <SafeAreaView style={ui.screen} edges={['top', 'left', 'right']}>
      <View style={s.container}>
        <View style={s.header}>
          <Header
            title="Sản phẩm"
            subtitle="Tra cứu giá bán và tồn kho tại cửa hàng"
            right={
              <IconButton
                icon="bag-handle-outline"
                label="Mở giỏ hàng"
                onPress={() => router.push('/cart')}
              />
            }
          />
          <View style={s.search}>
            <Icon name="search-outline" color={colors.muted} />
            <TextInput
              accessibilityLabel="Tìm tên, thương hiệu hoặc SKU"
              placeholder="Tên sản phẩm, thương hiệu, SKU…"
              placeholderTextColor={colors.muted}
              value={search}
              onChangeText={setSearch}
              autoCapitalize="none"
              style={s.searchInput}
              returnKeyType="search"
            />
            {search ? (
              <IconButton
                icon="close"
                label="Xóa tìm kiếm"
                onPress={() => setSearch('')}
              />
            ) : null}
          </View>
          <ScrollView
            horizontal
            showsHorizontalScrollIndicator={false}
            contentContainerStyle={{ gap: 8 }}
          >
            {[
              { id: '', name: 'Tất cả', slug: '' },
              ...(categories.data?.items ?? []),
            ].map((item) => (
              <Pressable
                key={item.id}
                accessibilityRole="button"
                accessibilityState={{ selected: category === item.slug }}
                onPress={() => setCategory(item.slug)}
                style={[s.chip, category === item.slug && s.selectedChip]}
              >
                <Text
                  style={[
                    s.chipText,
                    category === item.slug && { color: colors.surface },
                  ]}
                >
                  {item.name}
                </Text>
              </Pressable>
            ))}
          </ScrollView>
          {categories.isError ? (
            <Button
              label="Tải lại danh mục"
              variant="ghost"
              onPress={() => void categories.refetch()}
            />
          ) : null}
          <View style={ui.between}>
            <Text style={ui.muted}>
              {products.data
                ? `${products.data.pages[0].total} sản phẩm`
                : 'Danh mục sản phẩm'}
            </Text>
            <View style={ui.row}>
              <Text style={ui.label}>Còn hàng</Text>
              <Switch
                accessibilityLabel="Chỉ hiện sản phẩm còn hàng"
                value={inStock}
                onValueChange={setInStock}
                trackColor={{ true: colors.primary, false: colors.inputBorder }}
              />
            </View>
          </View>
        </View>
        {products.isLoading ? (
          <Loading />
        ) : products.isError && !items.length ? (
          <Empty
            title="Chưa tải được sản phẩm"
            description={products.error.message}
            action="Thử lại"
            onAction={() => void products.refetch()}
          />
        ) : (
          <FlatList
            data={items}
            keyExtractor={(item) => item.id}
            renderItem={renderProduct}
            contentContainerStyle={s.list}
            keyboardShouldPersistTaps="handled"
            refreshing={products.isRefetching && !products.isFetchingNextPage}
            onRefresh={() => void products.refetch()}
            ListEmptyComponent={
              <Empty
                title="Không tìm thấy sản phẩm"
                description="Thử từ khóa khác hoặc bỏ bộ lọc để xem thêm sản phẩm."
                action="Bỏ bộ lọc"
                onAction={() => {
                  setSearch('');
                  setCategory('');
                  setInStock(false);
                }}
              />
            }
            ListFooterComponent={
              products.hasNextPage ? (
                <Button
                  label={
                    products.isFetchNextPageError
                      ? 'Thử tải thêm lần nữa'
                      : 'Xem thêm sản phẩm'
                  }
                  variant="secondary"
                  busy={products.isFetchingNextPage}
                  onPress={() => void products.fetchNextPage()}
                />
              ) : undefined
            }
          />
        )}
      </View>
    </SafeAreaView>
  );
}
const s = StyleSheet.create({
  container: { flex: 1, width: '100%', maxWidth: 900, alignSelf: 'center' },
  header: { padding: 20, paddingBottom: 12, gap: 16 },
  search: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingLeft: 14,
    gap: 10,
    borderRadius: 12,
    borderWidth: 1,
    borderColor: colors.inputBorder,
    backgroundColor: colors.surface,
  },
  searchInput: {
    flex: 1,
    minHeight: 52,
    color: colors.ink,
    fontSize: 15,
    paddingVertical: 12,
    paddingRight: 12,
  },
  chip: {
    minHeight: 48,
    justifyContent: 'center',
    borderRadius: 12,
    paddingHorizontal: 16,
    backgroundColor: colors.surface,
    borderWidth: 1,
    borderColor: colors.border,
  },
  selectedChip: {
    backgroundColor: colors.primary,
    borderColor: colors.primary,
  },
  chipText: { color: colors.muted, fontWeight: '600', fontSize: 14 },
  list: { paddingHorizontal: 20, paddingBottom: 24, gap: 12 },
  item: {
    backgroundColor: colors.surface,
    borderRadius: 18,
    padding: 14,
    flexDirection: 'row',
    gap: 14,
    alignItems: 'center',
  },
  itemText: { flex: 1, gap: 6 },
  brand: { fontSize: 12, fontWeight: '600', color: colors.muted },
  name: { color: colors.ink, fontSize: 16, lineHeight: 22, fontWeight: '700' },
  specs: { color: colors.muted, fontSize: 12, lineHeight: 18 },
  price: {
    color: colors.primary,
    fontSize: 17,
    fontWeight: '800',
    fontVariant: ['tabular-nums'],
  },
});
