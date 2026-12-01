import { useRouter } from 'expo-router';
import { useState } from 'react';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { queryClient } from '@/api/query-client';
import { apiRequest } from '@/api/client';
import { logout } from '@/features/auth/api';
import { useSessionStore } from '@/store/session';
import { useCart } from '@/features/orders/cart';

export default function ProfileScreen() {
  const router = useRouter();
  const profile = useSessionStore((state) => state.profile);
  const clearSession = useSessionStore((state) => state.clear);
  const clearCart = useCart((state) => state.clear);
  const [oldPassword, setOldPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [loading, setLoading] = useState(false);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');

  const changePassword = async () => {
    if (!oldPassword || !newPassword) { setError('Nhập đủ mật khẩu hiện tại và mật khẩu mới.'); return; }
    setLoading(true); setError(''); setMessage('');
    try {
      await apiRequest('/me/change-password', { method: 'POST', body: JSON.stringify({ currentPassword: oldPassword, newPassword }) });
      setOldPassword(''); setNewPassword(''); setMessage('Đổi mật khẩu thành công.');
    } catch (e) { setError(e instanceof Error ? e.message : 'Không thể đổi mật khẩu.'); }
    finally { setLoading(false); }
  };

  const signOut = async () => {
    await logout();
    await clearSession();
    clearCart();
    queryClient.clear();
    router.replace('/login');
  };

  return (
    <SafeAreaView style={styles.screen}>
      <ScrollView contentContainerStyle={styles.content}>
        <Text style={styles.title}>Hồ sơ cá nhân</Text>
        <View style={styles.card}>
          <Text style={styles.name}>{profile?.displayName}</Text>
          <Text style={styles.meta}>{profile?.username}</Text>
          <Text style={styles.meta}>Vai trò: {profile?.role}</Text>
        </View>
        <View style={styles.card}>
          <Text style={styles.heading}>Đổi mật khẩu</Text>
          <Text style={styles.label}>Mật khẩu hiện tại</Text>
          <TextInput style={styles.input} value={oldPassword} onChangeText={setOldPassword} secureTextEntry />
          <Text style={styles.label}>Mật khẩu mới</Text>
          <TextInput style={styles.input} value={newPassword} onChangeText={setNewPassword} secureTextEntry />
          {loading && <ActivityIndicator />}
          {error ? <Text style={styles.error}>{error}</Text> : null}
          {message ? <Text style={styles.success}>{message}</Text> : null}
          <Pressable style={styles.button} onPress={changePassword} disabled={loading}><Text style={styles.buttonText}>Cập nhật mật khẩu</Text></Pressable>
        </View>
        <Pressable style={styles.logout} onPress={signOut}><Text style={styles.logoutText}>Đăng xuất</Text></Pressable>
      </ScrollView>
    </SafeAreaView>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  content: { padding: 20, gap: 14, maxWidth: 720, width: '100%', alignSelf: 'center' },
  title: { fontSize: 28, fontWeight: '700', color: '#14213d' },
  card: { backgroundColor: '#fff', borderRadius: 16, padding: 18, gap: 10 },
  name: { fontSize: 20, fontWeight: '800', color: '#14213d' },
  meta: { color: '#667085' },
  heading: { fontSize: 18, fontWeight: '700', color: '#14213d' },
  label: { color: '#344054', fontWeight: '600', marginTop: 4 },
  input: { height: 48, borderWidth: 1, borderColor: '#d0d5dd', borderRadius: 12, paddingHorizontal: 14 },
  button: { height: 48, backgroundColor: '#2457c5', borderRadius: 12, alignItems: 'center', justifyContent: 'center', marginTop: 4 },
  buttonText: { color: '#fff', fontWeight: '700' },
  logout: { height: 48, backgroundColor: '#fff', borderWidth: 1, borderColor: '#fda29b', borderRadius: 12, alignItems: 'center', justifyContent: 'center' },
  logoutText: { color: '#b42318', fontWeight: '700' },
  error: { color: '#b42318' },
  success: { color: '#13734b' },
});
