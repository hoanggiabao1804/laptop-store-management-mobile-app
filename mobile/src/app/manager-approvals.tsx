import { useQuery } from '@tanstack/react-query';
import { Redirect, router } from 'expo-router';
import { useState } from 'react';
import { ActivityIndicator, FlatList, Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { pendingApprovals, reviewApproval, type ManagerApproval } from '@/features/orders/manager-api';
import { useSessionStore } from '@/store/session';

export default function ManagerApprovalsScreen() {
  const { hydrated, accessToken, profile } = useSessionStore();
  const [notes, setNotes] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState('');
  const approvals = useQuery({ queryKey: ['manager-approvals'], queryFn: pendingApprovals,
    enabled: Boolean(accessToken && (profile?.role === 'MANAGER' || profile?.role === 'ADMIN')), refetchInterval: 30_000 });
  if (!hydrated) return null;
  if (!accessToken) return <Redirect href="/login" />;
  if (profile?.role !== 'MANAGER' && profile?.role !== 'ADMIN') return <Redirect href="/(tabs)/home" />;
  const review = async (item: ManagerApproval, approve: boolean) => {
    const note = (notes[item.id] ?? '').trim();
    if (!approve && note.length < 3) { setError('Nhập lý do từ chối ít nhất 3 ký tự.'); return; }
    setBusy(item.id); setError('');
    try { await reviewApproval(item, approve, note); await approvals.refetch(); }
    catch (e) { setError(e instanceof Error ? e.message : 'Không xử lý được yêu cầu. Tải lại danh sách.'); }
    finally { setBusy(null); }
  };
  return <SafeAreaView style={styles.screen}>
    <View style={styles.header}><Pressable onPress={() => router.back()}><Text style={styles.link}>← Quay lại</Text></Pressable><Text style={styles.title}>Duyệt giảm giá</Text><Pressable onPress={() => void approvals.refetch()}><Text style={styles.link}>Tải lại</Text></Pressable>{error ? <Text style={styles.error}>{error}</Text> : null}</View>
    {approvals.isLoading ? <ActivityIndicator /> : approvals.isError ? <Text style={styles.error}>{approvals.error.message}</Text> : <FlatList data={approvals.data} keyExtractor={(item) => item.id} contentContainerStyle={styles.list} ListEmptyComponent={<Text>Không có yêu cầu chờ duyệt.</Text>}
      renderItem={({ item }) => <View style={styles.card}>
        <Text style={styles.heading}>{item.orderCode} · {item.requestedByName}</Text>
        <Text>{item.lines.join(', ')}</Text><Text>Lý do: {item.reason}</Text>
        <Text>Giảm {new Intl.NumberFormat('vi-VN').format(item.discountVnd)} đ từ {new Intl.NumberFormat('vi-VN').format(item.subtotalVnd)} đ</Text>
        <Text>Giá đề xuất: {new Intl.NumberFormat('vi-VN').format(item.proposedTotalVnd)} đ · phiên bản {item.orderVersion}</Text>
        <TextInput style={styles.input} placeholder="Ghi chú duyệt / lý do từ chối" value={notes[item.id] ?? ''} onChangeText={(text) => setNotes((current) => ({ ...current, [item.id]: text }))} />
        <View style={styles.actions}><Pressable disabled={busy !== null} onPress={() => void review(item, true)}><Text style={styles.link}>Duyệt</Text></Pressable><Pressable disabled={busy !== null} onPress={() => void review(item, false)}><Text style={styles.error}>Từ chối</Text></Pressable></View>
        {busy === item.id ? <ActivityIndicator /> : null}
      </View>} />}
  </SafeAreaView>;
}
const styles = StyleSheet.create({ screen: { flex: 1, backgroundColor: '#f2f5fa' }, header: { padding: 20, gap: 12 }, title: { fontSize: 28, fontWeight: '700' }, list: { padding: 20, gap: 12 }, card: { backgroundColor: '#fff', padding: 16, borderRadius: 14, gap: 10 }, heading: { fontWeight: '700', fontSize: 17 }, input: { borderColor: '#d0d5dd', borderWidth: 1, borderRadius: 10, padding: 10 }, actions: { flexDirection: 'row', gap: 28 }, link: { color: '#2457c5', fontWeight: '700' }, error: { color: '#b42318', paddingHorizontal: 4 } });
