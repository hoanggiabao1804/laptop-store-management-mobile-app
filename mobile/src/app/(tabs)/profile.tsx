import { router } from 'expo-router';
import { useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { queryClient } from '@/api/query-client';
import { apiRequest } from '@/api/client';
import { logout, type LoginResult } from '@/features/auth/api';
import { useSessionStore } from '@/store/session';
import { useCart } from '@/features/orders/cart';
import {
  Badge,
  Button,
  ConfirmDialog,
  Field,
  Header,
  Icon,
  Notice,
  Screen,
} from '@/components/ui';
import { colors, ui } from '@/theme/tokens';
export default function ProfileScreen() {
  const session = useSessionStore();
  const clearCart = useCart((s) => s.clear);
  const [oldPassword, setOldPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [loading, setLoading] = useState(false);
  const [signingOut, setSigningOut] = useState(false);
  const [confirmLogout, setConfirmLogout] = useState(false);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');
  const changePassword = async () => {
    if (!oldPassword || !newPassword) {
      setError('Nhập đủ mật khẩu hiện tại và mật khẩu mới.');
      return;
    }
    setLoading(true);
    setError('');
    setMessage('');
    try {
      const result = await apiRequest<LoginResult>('/me/change-password', {
        method: 'POST',
        body: JSON.stringify({ currentPassword: oldPassword, newPassword }),
      });
      await session.login(result.accessToken, result.refreshToken, result.user);
      setOldPassword('');
      setNewPassword('');
      setMessage('Mật khẩu đã được cập nhật.');
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không thể đổi mật khẩu.');
    } finally {
      setLoading(false);
    }
  };
  const signOut = async () => {
    setSigningOut(true);
    try {
      await logout();
      await session.clear();
      clearCart();
      queryClient.clear();
      router.replace('/login');
    } catch {
      setError('Chưa đăng xuất được. Vui lòng thử lại.');
    } finally {
      setSigningOut(false);
    }
  };
  return (
    <Screen tabs>
      <Header title="Cá nhân" subtitle="Thông tin tài khoản và bảo mật" />
      <View style={s.identity}>
        <View style={s.avatar}>
          <Icon name="person-outline" color={colors.onDark} size={36} />
        </View>
        <Text style={s.name}>{session.profile?.displayName}</Text>
        <Text style={s.username}>@{session.profile?.username}</Text>
        <Badge value={session.profile?.role ?? 'STAFF'} />
      </View>
      <View style={ui.card}>
        <View style={ui.row}>
          <Icon name="lock-closed-outline" />
          <Text style={ui.heading}>Đổi mật khẩu</Text>
        </View>
        <Text style={ui.muted}>
          Dùng mật khẩu riêng để bảo vệ tài khoản bán hàng của bạn.
        </Text>
        <Field
          label="Mật khẩu hiện tại"
          value={oldPassword}
          onChangeText={setOldPassword}
          secureTextEntry
          autoComplete="current-password"
          editable={!loading}
        />
        <Field
          label="Mật khẩu mới"
          value={newPassword}
          onChangeText={setNewPassword}
          secureTextEntry
          autoComplete="new-password"
          editable={!loading}
        />
        {error ? <Notice text={error} /> : null}
        {message ? <Notice text={message} kind="success" /> : null}
        <Button
          label="Cập nhật mật khẩu"
          busy={loading}
          onPress={() => void changePassword()}
        />
      </View>
      <Button
        label="Đăng xuất"
        icon="log-out-outline"
        variant="danger"
        busy={signingOut}
        disabled={loading}
        onPress={() => setConfirmLogout(true)}
      />
      <ConfirmDialog
        visible={confirmLogout}
        title="Đăng xuất tài khoản?"
        description="Giỏ hàng chưa lưu trên thiết bị sẽ được xóa. Các đơn nháp đã lưu vẫn được giữ."
        confirmLabel="Đăng xuất"
        onClose={() => setConfirmLogout(false)}
        onConfirm={() => void signOut()}
      />
    </Screen>
  );
}
const s = StyleSheet.create({
  identity: {
    backgroundColor: colors.dark,
    borderRadius: 22,
    padding: 24,
    gap: 12,
  },
  avatar: {
    width: 64,
    height: 64,
    alignItems: 'center',
    justifyContent: 'center',
    borderRadius: 20,
    borderWidth: 1,
    borderColor: colors.onDark,
    marginBottom: 4,
  },
  name: { color: colors.surface, fontSize: 24, fontWeight: '800' },
  username: { color: colors.onDark, fontSize: 15 },
});
