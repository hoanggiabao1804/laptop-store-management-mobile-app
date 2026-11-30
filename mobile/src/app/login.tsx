import { zodResolver } from '@hookform/resolvers/zod';
import { Redirect, useRouter } from 'expo-router';
import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { ActivityIndicator, Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { z } from 'zod';
import { login } from '@/features/auth/api';
import { useSessionStore } from '@/store/session';

const schema = z.object({
  username: z.string().trim().min(1, 'Nhập tên đăng nhập'),
  password: z.string().min(1, 'Nhập mật khẩu'),
});

export default function LoginScreen() {
  const router = useRouter();
  const { hydrated, accessToken, login: saveSession } = useSessionStore();
  const [serverError, setServerError] = useState('');
  const form = useForm({ resolver: zodResolver(schema), defaultValues: { username: '', password: '' } });

  if (hydrated && accessToken) return <Redirect href="/(tabs)/home" />;

  const submit = form.handleSubmit(async (values) => {
    setServerError('');
    try {
      const result = await login(values.username, values.password);
      await saveSession(result.accessToken, result.refreshToken, result.user);
      router.replace('/(tabs)/home');
    } catch (error) {
      setServerError(error instanceof Error ? error.message : 'Không thể đăng nhập.');
    }
  });

  return (
    <SafeAreaView style={styles.screen}>
      <View style={styles.container}>
        <Text style={styles.eyebrow}>LAPTOP STAFF</Text>
        <Text style={styles.title}>Đăng nhập</Text>
        <Controller control={form.control} name="username" render={({ field: { onChange, onBlur, value } }) => (
          <View style={styles.field}>
            <Text style={styles.label}>Tên đăng nhập</Text>
            <TextInput style={styles.input} value={value} onChangeText={onChange} onBlur={onBlur}
              autoCapitalize="none" autoCorrect={false} editable={!form.formState.isSubmitting} />
            {form.formState.errors.username && <Text style={styles.fieldError}>{form.formState.errors.username.message}</Text>}
          </View>
        )} />
        <Controller control={form.control} name="password" render={({ field: { onChange, onBlur, value } }) => (
          <View style={styles.field}>
            <Text style={styles.label}>Mật khẩu</Text>
            <TextInput style={styles.input} value={value} onChangeText={onChange} onBlur={onBlur}
              secureTextEntry editable={!form.formState.isSubmitting} />
            {form.formState.errors.password && <Text style={styles.fieldError}>{form.formState.errors.password.message}</Text>}
          </View>
        )} />
        {serverError ? <Text accessibilityLiveRegion="polite" style={styles.error}>{serverError}</Text> : null}
        <Pressable accessibilityRole="button" disabled={form.formState.isSubmitting} onPress={() => { void submit(); }}
          style={({ pressed }) => [styles.button, { opacity: pressed || form.formState.isSubmitting ? 0.6 : 1 }]}>
          {form.formState.isSubmitting ? <ActivityIndicator color="#fff" /> : <Text style={styles.buttonText}>Đăng nhập</Text>}
        </Pressable>
      </View>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  container: { flex: 1, justifyContent: 'center', width: '100%', maxWidth: 480, alignSelf: 'center', padding: 24, gap: 18 },
  eyebrow: { color: '#2457c5', fontWeight: '800', letterSpacing: 2 },
  title: { fontSize: 32, fontWeight: '700', color: '#14213d' },
  field: { gap: 7 },
  label: { color: '#344054', fontWeight: '600' },
  input: { backgroundColor: '#fff', borderWidth: 1, borderColor: '#d0d5dd', borderRadius: 12, paddingHorizontal: 14, height: 52, color: '#101828' },
  fieldError: { color: '#b42318' },
  error: { color: '#b42318', backgroundColor: '#fee4e2', borderRadius: 10, padding: 12 },
  button: { height: 52, backgroundColor: '#2457c5', borderRadius: 12, alignItems: 'center', justifyContent: 'center' },
  buttonText: { color: '#fff', fontSize: 16, fontWeight: '700' },
});
