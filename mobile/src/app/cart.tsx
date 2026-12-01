import { useState } from 'react';
import { Redirect, router } from 'expo-router';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { queryClient } from '@/api/query-client';
import { createDraft, updateDraft } from '@/features/orders/api';
import { useCart } from '@/features/orders/cart';
import { useSessionStore } from '@/store/session';

export default function CartScreen() {
  const cart = useCart();
  const session = useSessionStore();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const save = async () => {
    if (!cart.lines.length || cart.lines.some((line) => !Number.isSafeInteger(line.quantity) || line.quantity < 1)) { setError('Giỏ hàng cần ít nhất một SKU với số lượng hợp lệ.'); return; }
    setBusy(true); setError('');
    try {
      const input = { customerId: cart.customerId, items: cart.lines.map(({ skuId, quantity }) => ({ skuId, quantity })) };
      const result = cart.draftId ? await updateDraft(cart.draftId, { ...input, version: cart.version ?? undefined }) : await createDraft(input);
      cart.markSaved(result); await queryClient.invalidateQueries({ queryKey: ['orders'] });
      router.push({ pathname: '/order/[id]', params: { id: result.id } });
    } catch (e) { setError(e instanceof Error ? e.message : 'Không lưu được nháp. Nội dung giỏ vẫn được giữ.'); }
    finally { setBusy(false); }
  };
  if (!session.hydrated) return null;
  if (!session.accessToken) return <Redirect href="/login" />;
  return <SafeAreaView style={styles.screen}><ScrollView contentContainerStyle={styles.content}>
    <Pressable onPress={() => router.back()}><Text style={styles.link}>← Quay lại</Text></Pressable>
    <Text style={styles.title}>Giỏ hàng {cart.draftId ? '· nháp đã lưu' : ''}</Text>
    <Text>Khách: {cart.customerName}</Text>
    <View style={styles.row}><Pressable onPress={() => router.push('/(tabs)/customers')}><Text style={styles.link}>Chọn khách</Text></Pressable><Pressable onPress={() => cart.chooseCustomer(null, 'Khách lẻ')}><Text style={styles.link}>Khách lẻ</Text></Pressable></View>
    {cart.lines.length === 0 ? <Text>Giỏ trống. Chọn SKU trong phần Sản phẩm.</Text> : cart.lines.map((line) => <View key={line.skuId} style={styles.card}>
      <Text style={styles.name}>{line.productName} · {line.skuCode}</Text>
      <Text>Giá tham khảo: {new Intl.NumberFormat('vi-VN').format(line.displayPriceVnd)} đ. Giá chính thức do máy chủ tính khi xác nhận.</Text>
      <View style={styles.row}><Pressable onPress={() => cart.quantity(line.skuId, line.quantity - 1)}><Text style={styles.link}>−</Text></Pressable>
        <TextInput style={styles.input} keyboardType="number-pad" value={String(line.quantity)} onChangeText={(value) => cart.quantity(line.skuId, value === '' ? 0 : Number(value))} />
        <Pressable onPress={() => cart.quantity(line.skuId, line.quantity + 1)}><Text style={styles.link}>＋</Text></Pressable></View>
    </View>)}
    {error ? <Text style={styles.error}>{error}</Text> : null}
    <Pressable style={styles.button} disabled={busy || !cart.lines.length} onPress={() => void save()}>{busy ? <ActivityIndicator color="#fff" /> : <Text style={styles.buttonText}>Lưu đơn nháp</Text>}</Pressable>
  </ScrollView></SafeAreaView>;
}
const styles = StyleSheet.create({ screen: { flex: 1, backgroundColor: '#f2f5fa' }, content: { padding: 20, gap: 14 }, title: { fontSize: 28, fontWeight: '700' }, card: { padding: 16, borderRadius: 14, backgroundColor: '#fff', gap: 10 }, name: { fontWeight: '700' }, row: { flexDirection: 'row', alignItems: 'center', gap: 18 }, input: { borderWidth: 1, borderColor: '#d0d5dd', borderRadius: 8, width: 56, textAlign: 'center', height: 42 }, link: { color: '#2457c5', fontWeight: '700' }, button: { backgroundColor: '#2457c5', padding: 16, borderRadius: 12, alignItems: 'center' }, buttonText: { color: '#fff', fontWeight: '700' }, error: { color: '#b42318' } });
