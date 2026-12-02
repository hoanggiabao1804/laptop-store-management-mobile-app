import { useQuery } from '@tanstack/react-query';
import { Redirect, router } from 'expo-router';
import { ActivityIndicator, FlatList, Pressable, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { getNotifications, markRead } from '@/features/notifications/api';
import { useSessionStore } from '@/store/session';

export default function NotificationsScreen() {
  const { hydrated, accessToken } = useSessionStore();
  const inbox = useQuery({ queryKey: ['notifications'], queryFn: getNotifications, enabled: Boolean(accessToken), refetchInterval: 30_000 });
  if (!hydrated) return null;
  if (!accessToken) return <Redirect href="/login" />;
  return <SafeAreaView style={styles.screen}>
    <View style={styles.header}><Pressable onPress={() => router.back()}><Text style={styles.link}>← Quay lại</Text></Pressable><Text style={styles.title}>Thông báo {inbox.data?.unreadCount ? `(${inbox.data.unreadCount} mới)` : ''}</Text><Pressable onPress={() => void inbox.refetch()}><Text style={styles.link}>Tải lại</Text></Pressable></View>
    {inbox.isLoading ? <ActivityIndicator /> : inbox.isError ? <Text style={styles.error}>{inbox.error.message}</Text> : <FlatList data={inbox.data?.items} keyExtractor={(item) => item.id} contentContainerStyle={styles.list} ListEmptyComponent={<Text>Chưa có thông báo.</Text>}
      renderItem={({ item }) => <Pressable style={styles.card} onPress={() => void (async () => { try { if (!item.readAt) await markRead(item.id); await inbox.refetch(); if (item.orderId) router.push({ pathname: '/order/[id]', params: { id: item.orderId } }); } catch { await inbox.refetch(); } })()}>
        <Text style={styles.heading}>{item.readAt ? '' : '● '}{item.title}</Text><Text>{item.body}</Text><Text style={styles.meta}>{new Date(item.createdAt).toLocaleString('vi-VN')}</Text>
      </Pressable>} />}
  </SafeAreaView>;
}
const styles = StyleSheet.create({ screen: { flex: 1, backgroundColor: '#f2f5fa' }, header: { padding: 20, gap: 10 }, list: { padding: 20, gap: 10 }, title: { fontSize: 28, fontWeight: '700' }, link: { color: '#2457c5', fontWeight: '700' }, error: { color: '#b42318', padding: 20 }, card: { backgroundColor: '#fff', padding: 16, borderRadius: 14, gap: 8 }, heading: { fontWeight: '700' }, meta: { color: '#667085' } });
