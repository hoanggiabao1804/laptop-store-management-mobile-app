import { useQuery } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { apiUrl, apiRequest } from '@/api/client';
import { useSessionStore } from '@/store/session';

type Summary = { ordersCompleted?: number; revenueVnd?: number; completedOrders?: number };

export default function HomeScreen() {
  const router = useRouter();
  const profile = useSessionStore((state) => state.profile);
  const summary = useQuery({
    queryKey: ['me-sales-summary'],
    queryFn: () => apiRequest<Summary>('/me/sales-summary'),
  });
  return (
    <SafeAreaView style={styles.screen}>
      <ScrollView contentContainerStyle={styles.content}>
        <Text style={styles.eyebrow}>LAPTOP STAFF</Text>
        <Text style={styles.title}>Xin chào, {profile?.displayName ?? 'nhân viên'}</Text>
        <View style={styles.card}>
          <Text style={styles.heading}>Kết quả cá nhân</Text>
          {summary.isLoading ? <ActivityIndicator /> : summary.isError ?
            <Text style={styles.error}>{summary.error.message}</Text> :
            <View style={styles.metrics}>
              <View><Text style={styles.metricValue}>{summary.data?.ordersCompleted ?? summary.data?.completedOrders ?? 0}</Text><Text style={styles.metricLabel}>Đơn hoàn tất</Text></View>
              <View><Text style={styles.metricValue}>{new Intl.NumberFormat('vi-VN').format(summary.data?.revenueVnd ?? 0)} đ</Text><Text style={styles.metricLabel}>Doanh thu</Text></View>
            </View>}
        </View>
        <View style={styles.card}>
          <Text style={styles.heading}>Truy cập nhanh</Text>
          <View style={styles.actions}>
            <Pressable style={styles.action} onPress={() => router.push('/(tabs)/products')}><Text style={styles.actionText}>Tra sản phẩm</Text></Pressable>
            <Pressable style={styles.action} onPress={() => router.push('/scan')}><Text style={styles.actionText}>Quét mã</Text></Pressable>
            <Pressable style={styles.action} onPress={() => router.push('/(tabs)/customers')}><Text style={styles.actionText}>Tìm khách</Text></Pressable>
            <Pressable style={styles.action} onPress={() => router.push('/compare')}><Text style={styles.actionText}>So sánh SKU</Text></Pressable>
            <Pressable style={styles.action} onPress={() => router.push('/warranty')}><Text style={styles.actionText}>Tra bảo hành</Text></Pressable>
            <Pressable style={styles.action} onPress={() => router.push('/notifications')}><Text style={styles.actionText}>Thông báo nội bộ</Text></Pressable>
            {(profile?.role === 'MANAGER' || profile?.role === 'ADMIN') ? <Pressable style={styles.action} onPress={() => router.push('/manager-approvals')}><Text style={styles.actionText}>Duyệt giảm giá</Text></Pressable> : null}
          </View>
        </View>
        <Text selectable style={styles.api}>API: {apiUrl ?? 'chưa cấu hình'}</Text>
      </ScrollView>
    </SafeAreaView>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  content: { padding: 20, gap: 16, maxWidth: 720, width: '100%', alignSelf: 'center' },
  eyebrow: { color: '#2457c5', fontWeight: '800', letterSpacing: 2, marginTop: 12 },
  title: { fontSize: 28, fontWeight: '700', color: '#14213d' },
  card: { backgroundColor: '#fff', borderRadius: 18, padding: 18, gap: 14 },
  heading: { fontSize: 18, fontWeight: '700', color: '#14213d' },
  metrics: { flexDirection: 'row', gap: 32 },
  metricValue: { fontSize: 22, fontWeight: '800', color: '#2457c5' },
  metricLabel: { color: '#667085', marginTop: 4 },
  actions: { gap: 10 },
  action: { backgroundColor: '#edf3ff', padding: 14, borderRadius: 12 },
  actionText: { color: '#2457c5', fontWeight: '700' },
  error: { color: '#b42318' },
  api: { color: '#98a2b3', fontSize: 12 },
});
