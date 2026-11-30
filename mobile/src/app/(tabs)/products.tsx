import { useQuery } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { useState } from 'react';
import { ActivityIndicator, FlatList, Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { getProducts, type Product } from '@/features/products/api';

export default function ProductsScreen() {
  const router = useRouter();
  const [search, setSearch] = useState('');
  const products = useQuery({ queryKey: ['products', search], queryFn: () => getProducts(search), staleTime: 15_000 });

  const renderItem = ({ item }: { item: Product }) => (
    <Pressable style={styles.item} onPress={() => router.push({ pathname: '/product/[id]', params: { id: item.id } })}>
      <View style={styles.itemText}>
        <Text style={styles.name}>{item.name}</Text>
        <Text style={styles.meta}>{item.categoryName ?? 'Sản phẩm'}{item.available !== undefined ? ` • Tồn khả dụng: ${item.available}` : ''}</Text>
      </View>
      {item.salePriceVnd !== undefined || item.listPriceVnd !== undefined ?
        <Text style={styles.price}>{new Intl.NumberFormat('vi-VN').format(item.salePriceVnd ?? item.listPriceVnd ?? 0)} đ</Text> : null}
    </Pressable>
  );

  return (
    <SafeAreaView style={styles.screen}>
      <View style={styles.header}>
        <Text style={styles.title}>Sản phẩm</Text>
        <TextInput style={styles.search} value={search} onChangeText={setSearch} placeholder="Tên hoặc SKU..." autoCapitalize="none" />
      </View>
      {products.isLoading ? <ActivityIndicator style={styles.loading} /> : products.isError ?
        <View style={styles.center}><Text style={styles.error}>{products.error.message}</Text><Pressable onPress={() => void products.refetch()}><Text style={styles.retry}>Thử lại</Text></Pressable></View> :
        <FlatList data={products.data} keyExtractor={(item) => item.id} renderItem={renderItem}
          contentContainerStyle={styles.list} ListEmptyComponent={<Text style={styles.empty}>Không tìm thấy sản phẩm.</Text>} />}
    </SafeAreaView>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  header: { padding: 20, gap: 12 },
  title: { fontSize: 28, fontWeight: '700', color: '#14213d' },
  search: { height: 48, borderWidth: 1, borderColor: '#d0d5dd', backgroundColor: '#fff', borderRadius: 12, paddingHorizontal: 14 },
  loading: { marginTop: 40 },
  list: { paddingHorizontal: 20, paddingBottom: 20, gap: 10 },
  item: { backgroundColor: '#fff', borderRadius: 14, padding: 16, flexDirection: 'row', alignItems: 'center', gap: 10 },
  itemText: { flex: 1 },
  name: { color: '#101828', fontSize: 16, fontWeight: '700' },
  meta: { color: '#667085', marginTop: 5 },
  price: { color: '#2457c5', fontWeight: '800' },
  center: { alignItems: 'center', padding: 24, gap: 12 },
  error: { color: '#b42318', textAlign: 'center' },
  retry: { color: '#2457c5', fontWeight: '700' },
  empty: { color: '#667085', textAlign: 'center', marginTop: 32 },
});
