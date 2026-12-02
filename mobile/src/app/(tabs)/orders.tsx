import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { ActivityIndicator, FlatList, Pressable, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { listOrders } from '@/features/orders/api';
import { useState } from 'react';

export default function OrdersScreen() {
  const [page, setPage] = useState(1);
  const orders = useQuery({ queryKey: ['orders', page], queryFn: () => listOrders(page) });
  return <SafeAreaView style={styles.screen}>
    <View style={styles.header}><Text style={styles.title}>Đơn hàng</Text><Pressable onPress={() => router.push('/cart')}><Text style={styles.link}>Giỏ hàng / tạo đơn</Text></Pressable></View>
    {orders.isLoading ? <ActivityIndicator /> : orders.isError ? <View style={styles.header}><Text style={styles.error}>{orders.error.message}</Text><Pressable onPress={() => void orders.refetch()}><Text style={styles.link}>Thử lại</Text></Pressable></View> :
      <FlatList data={orders.data?.items} keyExtractor={(item) => item.id} contentContainerStyle={styles.list}
        ListFooterComponent={<View style={styles.header}><Text>Trang {page} · {orders.data?.total ?? 0} đơn</Text><View style={{ flexDirection: 'row', gap: 20 }}><Pressable disabled={page <= 1} onPress={() => setPage(page - 1)}><Text style={styles.link}>Trang trước</Text></Pressable><Pressable disabled={page * (orders.data?.pageSize ?? 20) >= (orders.data?.total ?? 0)} onPress={() => setPage(page + 1)}><Text style={styles.link}>Trang sau</Text></Pressable></View></View>}
        ListEmptyComponent={<Text>Chưa có đơn hàng được phép xem.</Text>}
        renderItem={({ item }) => <Pressable style={styles.card} onPress={() => router.push({ pathname: '/order/[id]', params: { id: item.id } })}>
          <Text style={styles.name}>Đơn {item.id.slice(0, 8)} · {item.status}</Text>
          <Text>{item.customerName ?? 'Khách lẻ'} · {item.paymentStatus}</Text>
          <Text style={styles.name}>{new Intl.NumberFormat('vi-VN').format(item.totalVnd)} đ</Text>
        </Pressable>} />}
  </SafeAreaView>;
}
const styles = StyleSheet.create({ screen: { flex: 1, backgroundColor: '#f2f5fa' }, header: { padding: 20, gap: 10 }, title: { fontSize: 28, fontWeight: '700' }, link: { color: '#2457c5', fontWeight: '700' }, error: { color: '#b42318' }, list: { padding: 20, gap: 10 }, card: { padding: 16, borderRadius: 14, backgroundColor: '#fff', gap: 6 }, name: { fontWeight: '700' } });
