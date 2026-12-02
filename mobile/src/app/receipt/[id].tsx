import { useQuery } from '@tanstack/react-query';
import { Redirect, router, useLocalSearchParams } from 'expo-router';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { getReceipt } from '@/features/orders/api';
import { useSessionStore } from '@/store/session';

const money = (value: number) => `${new Intl.NumberFormat('vi-VN').format(value)} đ`;
export default function ReceiptScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { hydrated, accessToken } = useSessionStore();
  const receipt = useQuery({ queryKey: ['receipt', id], queryFn: () => getReceipt(id), enabled: Boolean(id && accessToken) });
  if (!hydrated) return null;
  if (!accessToken) return <Redirect href="/login" />;
  return <SafeAreaView style={styles.screen}><ScrollView contentContainerStyle={styles.content}>
    <Pressable onPress={() => router.back()}><Text style={styles.link}>← Quay lại</Text></Pressable>
    <Text style={styles.title}>Phiếu bán hàng nội bộ</Text>
    {receipt.isLoading ? <ActivityIndicator /> : receipt.isError ? <View><Text style={styles.error}>{receipt.error.message}</Text><Pressable onPress={() => void receipt.refetch()}><Text style={styles.link}>Thử lại</Text></Pressable></View> : receipt.data ? <>
      <View style={styles.card}><Text style={styles.heading}>{receipt.data.storeName}</Text><Text>{receipt.data.storeAddress}</Text><Text>Đơn: {receipt.data.orderCode}</Text><Text>Nhân viên: {receipt.data.salesStaffName}</Text><Text>Khách: {receipt.data.customerName} {receipt.data.customerPhoneMasked ?? ''}</Text><Text>Bàn giao: {receipt.data.completedAt ? new Date(receipt.data.completedAt).toLocaleString('vi-VN') : '—'}</Text></View>
      {receipt.data.lines.map((line, index) => <View key={`${line.skuCode}-${index}`} style={styles.card}>
        <Text style={styles.heading}>{line.productName} · {line.skuName}</Text><Text>{line.skuCode} × {line.quantity}</Text><Text>Đơn giá: {money(line.unitPriceVnd)} · Thành tiền: {money(line.lineTotalVnd)}</Text>
        {line.serials.length ? <Text>Serial: {line.serials.join(', ')}</Text> : null}
        <Text>Bảo hành: {line.warrantyMonths} tháng{line.warrantyEndsAt ? `, đến ${new Date(line.warrantyEndsAt).toLocaleDateString('vi-VN')}` : ''}</Text>
        {line.warrantyPolicy ? <Text>{line.warrantyPolicy}</Text> : null}
      </View>)}
      <View style={styles.card}><Text>Tạm tính: {money(receipt.data.subtotalVnd)}</Text><Text>Giảm giá: {money(receipt.data.discountVnd)}</Text><Text style={styles.heading}>Tổng: {money(receipt.data.totalVnd)}</Text>
        {receipt.data.payment ? <Text>Thanh toán: {receipt.data.payment.method} · {money(receipt.data.payment.amountVnd)}{receipt.data.payment.confirmedBy ? ` · ${receipt.data.payment.confirmedBy}` : ''}</Text> : null}</View>
      <Text style={styles.note}>{receipt.data.note}</Text>
    </> : null}
  </ScrollView></SafeAreaView>;
}
const styles = StyleSheet.create({ screen: { flex: 1, backgroundColor: '#f2f5fa' }, content: { padding: 20, gap: 14 }, title: { fontSize: 28, fontWeight: '700' }, card: { backgroundColor: '#fff', borderRadius: 14, padding: 16, gap: 8 }, heading: { fontSize: 17, fontWeight: '700' }, link: { color: '#2457c5', fontWeight: '700' }, error: { color: '#b42318' }, note: { color: '#667085' } });
