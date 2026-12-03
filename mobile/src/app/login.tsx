import { zodResolver } from '@hookform/resolvers/zod';
import { Redirect, router } from 'expo-router';
import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { StyleSheet, Text, View } from 'react-native';
import { z } from 'zod';
import { login } from '@/features/auth/api';
import { useSessionStore } from '@/store/session';
import {
  Button,
  Field,
  Icon,
  IconButton,
  Notice,
  Screen,
} from '@/components/ui';
import { colors, ui } from '@/theme/tokens';

const schema = z.object({
  username: z.string().trim().min(1, 'Nhập tên đăng nhập'),
  password: z.string().min(1, 'Nhập mật khẩu'),
});
export default function LoginScreen() {
  const { hydrated, accessToken, login: saveSession } = useSessionStore();
  const [serverError, setServerError] = useState('');
  const [visible, setVisible] = useState(false);
  const form = useForm({
    resolver: zodResolver(schema),
    defaultValues: { username: '', password: '' },
  });
  if (hydrated && accessToken) return <Redirect href="/(tabs)/home" />;
  const submit = form.handleSubmit(async (values) => {
    setServerError('');
    try {
      const result = await login(values.username, values.password);
      await saveSession(result.accessToken, result.refreshToken, result.user);
      router.replace('/(tabs)/home');
    } catch (error) {
      setServerError(
        error instanceof Error ? error.message : 'Không thể đăng nhập.'
      );
    }
  });
  return (
    <Screen>
      <View style={s.container}>
        <View style={ui.row}>
          <View style={s.mark}>
            <Icon name="laptop-outline" color={colors.surface} size={26} />
          </View>
          <Text style={s.brand}>Laptop Staff</Text>
        </View>
        <View style={s.intro}>
          <View style={s.symbol}>
            <Icon name="storefront-outline" size={54} color={colors.onDark} />
          </View>
          <Text style={s.introTitle}>Sẵn sàng cho{'\n'}ca bán hàng.</Text>
          <Text style={s.introText}>
            Tra sản phẩm, tạo đơn và chăm sóc khách hàng ngay tại quầy.
          </Text>
        </View>
        <View style={{ gap: 20 }}>
          <View style={{ gap: 6 }}>
            <Text accessibilityRole="header" style={ui.title}>
              Đăng nhập
            </Text>
            <Text style={ui.muted}>Sử dụng tài khoản được cửa hàng cấp.</Text>
          </View>
          <Controller
            control={form.control}
            name="username"
            render={({ field }) => (
              <Field
                label="Tên đăng nhập"
                placeholder="Ví dụ: staff.a"
                value={field.value}
                onChangeText={field.onChange}
                onBlur={field.onBlur}
                autoCapitalize="none"
                autoCorrect={false}
                autoComplete="username"
                editable={!form.formState.isSubmitting}
                error={form.formState.errors.username?.message}
              />
            )}
          />
          <View style={{ gap: 8 }}>
            <Controller
              control={form.control}
              name="password"
              render={({ field }) => (
                <Field
                  label="Mật khẩu"
                  placeholder="Nhập mật khẩu của bạn"
                  value={field.value}
                  onChangeText={field.onChange}
                  onBlur={field.onBlur}
                  secureTextEntry={!visible}
                  autoComplete="current-password"
                  autoCapitalize="none"
                  editable={!form.formState.isSubmitting}
                  onSubmitEditing={() => void submit()}
                  returnKeyType="go"
                  error={form.formState.errors.password?.message}
                />
              )}
            />
            <View style={[ui.row, { justifyContent: 'flex-end' }]}>
              <Text style={ui.muted}>
                {visible ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
              </Text>
              <IconButton
                icon={visible ? 'eye-off-outline' : 'eye-outline'}
                label={visible ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                onPress={() => setVisible(!visible)}
              />
            </View>
          </View>
          {serverError ? <Notice text={serverError} /> : null}
          <Button
            label="Đăng nhập"
            icon="arrow-forward"
            busy={form.formState.isSubmitting}
            onPress={() => void submit()}
          />
          <Text style={[ui.muted, { textAlign: 'center' }]}>
            Quên mật khẩu? Liên hệ quản lý cửa hàng.
          </Text>
        </View>
      </View>
    </Screen>
  );
}
const s = StyleSheet.create({
  container: {
    width: '100%',
    maxWidth: 440,
    alignSelf: 'center',
    gap: 28,
    paddingTop: 12,
  },
  mark: { padding: 10, borderRadius: 14, backgroundColor: colors.primary },
  brand: {
    fontSize: 22,
    fontWeight: '800',
    color: colors.ink,
    letterSpacing: -0.6,
  },
  intro: {
    backgroundColor: colors.dark,
    padding: 24,
    borderRadius: 24,
    gap: 12,
  },
  symbol: { alignSelf: 'flex-end', marginBottom: -24 },
  introTitle: {
    color: colors.surface,
    fontSize: 30,
    lineHeight: 38,
    fontWeight: '800',
    letterSpacing: -0.7,
  },
  introText: { color: colors.onDark, lineHeight: 22, fontSize: 15 },
});
