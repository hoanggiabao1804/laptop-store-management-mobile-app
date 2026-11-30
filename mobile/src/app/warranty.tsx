import { useState } from 'react';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useRouter } from 'expo-router';
import { apiRequest } from '@/api/client';

export default function WarrantyScreen() {
  const router = useRouter();
  const [serial, setSerial] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [result, setResult] = useState<Record<string, unknown> | null>(null);
  const lookup = async () => {
    setLoading(true); setError(''); setResult(null);
    try { setResult(await apiRequest(`/warranties/lookup?serial=${encodeURIComponent(serial.trim())}`)); }
    catch (e) { setError(e instanceof Error ? e.message : 'Không thể tra bảo hành.'); }
    finally { setLoading(false); }
  };
  return (
    <SafeAreaView style={styles.screen}>
      <View style={styles.top}><Pressable onPress={() => router.back()}><Text style={styles.back}>← Quay lại</Text></Pressable></View>
      <ScrollView contentContainerStyle={styles.content}>
        <Text style={styles.title}>Tra cứu bảo hành</Text>
        <TextInput style={styles.input} value={serial} onChangeText={setSerial} placeholder="Nhập serial" autoCapitalize="characters" />
        <Pressable style={styles.primary} onPress={lookup} disabled={loading || !serial.trim()}>
          {loading ? <ActivityIndicator color="#fff" /> : <Text style={styles.primaryText}>Tra cứu</Text>}
        </Pressable>
        {error ? <Text style={styles.error}>{error}</Text> : null}
        {result ? <View style={styles.card}>{Object.entries(result).map(([key, value]) =>
          <Text key={key} style={styles.body}><Text style={styles.key}>{key}: </Text>{typeof value === 'object' ? JSON.stringify(value) : String(value)}</Text>)}</View> : null}
      </ScrollView>
    </SafeAreaView>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  top: { padding: 12 },
  back: { color: '#2457c5', fontWeight: '700' },
  content: { padding: 20, gap: 12 },
  title: { fontSize: 28, fontWeight: '700', color: '#14213d' },
  input: { height: 48, borderWidth: 1, borderColor: '#d0d5dd', backgroundColor: '#fff', borderRadius: 12, paddingHorizontal: 14 },
  primary: { height: 48, backgroundColor: '#2457c5', borderRadius: 12, alignItems: 'center', justifyContent: 'center' },
  primaryText: { color: '#fff', fontWeight: '700' },
  card: { backgroundColor: '#fff', borderRadius: 14, padding: 16, gap: 8 },
  body: { color: '#475467', lineHeight: 22 },
  key: { fontWeight: '700', color: '#344054' },
  error: { color: '#b42318' },
});
