import { useState } from 'react';
import { ActivityIndicator, FlatList, Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { createCustomer, lookupCustomer, type Customer } from '@/features/customers/api';
import { useCart } from '@/features/orders/cart';
import { useRouter } from 'expo-router';

export default function CustomersScreen() {
  const router = useRouter();
  const chooseCustomer = useCart((state) => state.chooseCustomer);
  const [phone, setPhone] = useState('');
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [fullName, setFullName] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');

  const lookup = async () => {
    setLoading(true); setError(''); setMessage('');
    try { setCustomers(await lookupCustomer(phone)); } catch (e) { setError(e instanceof Error ? e.message : 'Không thể tra khách hàng.'); }
    finally { setLoading(false); }
  };
  const create = async () => {
    if (!fullName.trim() || !phone.trim()) { setError('Nhập tên và số điện thoại.'); return; }
    setLoading(true); setError(''); setMessage('');
    try {
      const customer = await createCustomer({ fullName: fullName.trim(), phone: phone.trim() });
      setCustomers([customer]); setMessage('Đã tạo hồ sơ khách hàng.');
    } catch (e) { setError(e instanceof Error ? e.message : 'Không thể tạo khách hàng.'); }
    finally { setLoading(false); }
  };

  return (
    <SafeAreaView style={styles.screen}>
      <FlatList data={customers} keyExtractor={(item) => item.id}
        contentContainerStyle={styles.content}
        ListHeaderComponent={
          <View style={styles.header}>
            <Text style={styles.title}>Khách hàng</Text>
            <Text style={styles.label}>Số điện thoại</Text>
            <TextInput style={styles.input} value={phone} onChangeText={setPhone} keyboardType="phone-pad" />
            <View style={styles.row}>
              <Pressable style={styles.secondary} onPress={lookup} disabled={loading}><Text style={styles.secondaryText}>Tra cứu</Text></Pressable>
              <Pressable style={styles.primary} onPress={create} disabled={loading}><Text style={styles.primaryText}>Tạo khách</Text></Pressable>
            </View>
            <Text style={styles.label}>Tên khách mới</Text>
            <TextInput style={styles.input} value={fullName} onChangeText={setFullName} />
            {loading && <ActivityIndicator />}
            {error ? <Text style={styles.error}>{error}</Text> : null}
            {message ? <Text style={styles.success}>{message}</Text> : null}
          </View>}
        renderItem={({ item }) => <Pressable style={styles.customer} onPress={() => { chooseCustomer(item.id, item.fullName); router.push('/cart'); }}><Text style={styles.name}>{item.fullName}</Text><Text style={styles.meta}>{item.phone} · Chọn cho đơn hàng</Text></Pressable>}
        ListEmptyComponent={<Text style={styles.empty}>Chưa có kết quả tra cứu.</Text>} />
    </SafeAreaView>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  content: { padding: 20, gap: 10 },
  header: { gap: 10, marginBottom: 8 },
  title: { fontSize: 28, fontWeight: '700', color: '#14213d', marginBottom: 8 },
  label: { color: '#344054', fontWeight: '600' },
  input: { height: 48, borderWidth: 1, borderColor: '#d0d5dd', backgroundColor: '#fff', borderRadius: 12, paddingHorizontal: 14 },
  row: { flexDirection: 'row', gap: 10 },
  primary: { flex: 1, height: 48, backgroundColor: '#2457c5', borderRadius: 12, alignItems: 'center', justifyContent: 'center' },
  primaryText: { color: '#fff', fontWeight: '700' },
  secondary: { flex: 1, height: 48, backgroundColor: '#edf3ff', borderRadius: 12, alignItems: 'center', justifyContent: 'center' },
  secondaryText: { color: '#2457c5', fontWeight: '700' },
  customer: { backgroundColor: '#fff', borderRadius: 14, padding: 16 },
  name: { color: '#101828', fontWeight: '700', fontSize: 16 },
  meta: { color: '#667085', marginTop: 4 },
  error: { color: '#b42318' },
  success: { color: '#13734b' },
  empty: { color: '#667085', textAlign: 'center', marginTop: 24 },
});
