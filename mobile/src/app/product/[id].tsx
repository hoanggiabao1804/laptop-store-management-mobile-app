import { useQuery } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { getProduct } from '@/features/products/api';
import { useCart } from '@/features/orders/cart';

export default function ProductDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const router = useRouter();
  const product = useQuery({ queryKey: ['product', id], queryFn: () => getProduct(id), enabled: Boolean(id) });
  const add = useCart((state) => state.add);

  return (
    <SafeAreaView style={styles.screen}>
      <View style={styles.top}><Pressable onPress={() => router.back()}><Text style={styles.back}>← Quay lại</Text></Pressable></View>
      {product.isLoading ? <ActivityIndicator style={{ marginTop: 40 }} /> : product.isError ?
        <Text style={styles.error}>{product.error.message}</Text> : product.data ?
          <ScrollView contentContainerStyle={styles.content}>
            <Text style={styles.title}>{product.data.name}</Text>
            <Text style={styles.category}>{product.data.categoryName ?? 'Sản phẩm'}</Text>
            {(product.data.salePriceVnd !== undefined || product.data.listPriceVnd !== undefined) &&
              <Text style={styles.price}>{new Intl.NumberFormat('vi-VN').format(product.data.salePriceVnd ?? product.data.listPriceVnd ?? 0)} đ</Text>}
            {product.data.description ? <Text style={styles.body}>{product.data.description}</Text> : null}
            <View style={styles.card}>
              <Text style={styles.heading}>Thông tin tồn kho</Text>
              <Text style={styles.body}>Tồn khả dụng: {product.data.available ?? 'Không hiển thị'}</Text>
              {product.data.warrantyMonths !== undefined && <Text style={styles.body}>Bảo hành: {product.data.warrantyMonths} tháng</Text>}
            </View>
            {product.data.skus?.length ? <View style={styles.card}><Text style={styles.heading}>SKU</Text>{product.data.skus.map((sku) =>
              <Pressable key={sku.id} onPress={() => { add(product.data!, sku); router.push('/cart'); }}><Text style={styles.body}>{sku.code ?? sku.id}{sku.serialTracked ? ' • cần serial' : ''} · Thêm vào giỏ</Text></Pressable>)}</View> : null}
          </ScrollView> : null}
    </SafeAreaView>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  top: { padding: 16 },
  back: { color: '#2457c5', fontWeight: '700' },
  content: { padding: 20, gap: 12, maxWidth: 720, width: '100%', alignSelf: 'center' },
  title: { fontSize: 28, fontWeight: '800', color: '#14213d' },
  category: { color: '#667085' },
  price: { color: '#2457c5', fontSize: 24, fontWeight: '800', marginVertical: 8 },
  body: { color: '#475467', fontSize: 16, lineHeight: 24 },
  card: { backgroundColor: '#fff', borderRadius: 16, padding: 18, gap: 8 },
  heading: { fontSize: 18, fontWeight: '700', color: '#14213d' },
  error: { color: '#b42318', textAlign: 'center', padding: 24 },
});
