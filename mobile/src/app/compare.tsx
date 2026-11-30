import { useQuery } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { useState } from 'react';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { getProduct } from '@/features/products/api';

export default function CompareScreen() {
  const router = useRouter();
  const [ids, setIds] = useState(['', '']);
  const [submitted, setSubmitted] = useState(['', '']);
  const first = useQuery({ queryKey: ['compare', submitted[0]], queryFn: () => getProduct(submitted[0]), enabled: Boolean(submitted[0]) });
  const second = useQuery({ queryKey: ['compare', submitted[1]], queryFn: () => getProduct(submitted[1]), enabled: Boolean(submitted[1]) });

  return (
    <SafeAreaView style={styles.screen}>
      <View style={styles.top}><Pressable onPress={() => router.back()}><Text style={styles.back}>← Quay lại</Text></Pressable></View>
      <ScrollView contentContainerStyle={styles.content}>
        <Text style={styles.title}>So sánh SKU</Text>
        {ids.map((id, index) =>
          <TextInput key={index} style={styles.input} value={id} onChangeText={(value) => setIds((current) => current.map((item, i) => i === index ? value : item))}
            placeholder={`Mã sản phẩm ${index + 1}`} autoCapitalize="none" />)}
        <Pressable style={styles.primary} onPress={() => setSubmitted([...ids])}><Text style={styles.primaryText}>So sánh</Text></Pressable>
        {first.isLoading || second.isLoading ? <ActivityIndicator /> : (
          <View style={styles.row}>
            {[first, second].map((item, index) => <View key={index} style={styles.column}>
              {item.isError ? <Text style={styles.error}>{item.error.message}</Text> : item.data ? <>
                <Text style={styles.name}>{item.data.name}</Text>
                <Text style={styles.price}>{new Intl.NumberFormat('vi-VN').format(item.data.salePriceVnd ?? item.data.listPriceVnd ?? 0)} đ</Text>
                <Text style={styles.body}>Tồn: {item.data.available ?? '—'}</Text>
                <Text style={styles.body}>Bảo hành: {item.data.warrantyMonths ?? '—'} tháng</Text>
                {item.data.description ? <Text style={styles.body}>{item.data.description}</Text> : null}
              </> : <Text style={styles.body}>Chưa có dữ liệu</Text>}
            </View>)}
          </View>
        )}
      </ScrollView>
    </SafeAreaView>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  top: { padding: 12 },
  back: { color: '#2457c5', fontWeight: '700' },
  content: { padding: 20, gap: 10 },
  title: { fontSize: 28, fontWeight: '700', color: '#14213d', marginBottom: 6 },
  input: { height: 48, borderWidth: 1, borderColor: '#d0d5dd', backgroundColor: '#fff', borderRadius: 12, paddingHorizontal: 14 },
  primary: { height: 48, backgroundColor: '#2457c5', borderRadius: 12, alignItems: 'center', justifyContent: 'center' },
  primaryText: { color: '#fff', fontWeight: '700' },
  row: { flexDirection: 'row', gap: 10, marginTop: 8 },
  column: { flex: 1, backgroundColor: '#fff', borderRadius: 14, padding: 14, gap: 8 },
  name: { color: '#101828', fontWeight: '800' },
  price: { color: '#2457c5', fontWeight: '800' },
  body: { color: '#475467' },
  error: { color: '#b42318' },
});
