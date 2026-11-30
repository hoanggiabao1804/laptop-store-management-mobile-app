import { CameraView, useCameraPermissions } from 'expo-camera';
import { useRouter } from 'expo-router';
import { useState } from 'react';
import { Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

export default function ScanScreen() {
  const router = useRouter();
  const [permission, requestPermission] = useCameraPermissions();
  const [code, setCode] = useState('');
  const [scanned, setScanned] = useState(false);

  const openCode = (value: string) => {
    const cleaned = value.trim();
    if (cleaned) router.push({ pathname: '/product/[id]', params: { id: cleaned } });
  };

  if (!permission) return <SafeAreaView style={styles.screen}><Text style={styles.body}>Đang kiểm tra quyền camera...</Text></SafeAreaView>;
  if (!permission.granted) return (
    <SafeAreaView style={styles.screen}>
      <View style={styles.permission}>
        <Text style={styles.title}>Quyền camera</Text>
        <Text style={styles.body}>Cho phép truy cập camera để quét mã SKU hoặc nhập tay nếu thiết bị không hỗ trợ.</Text>
        <Pressable style={styles.primary} onPress={requestPermission}><Text style={styles.primaryText}>Cho phép camera</Text></Pressable>
      </View>
    </SafeAreaView>
  );

  return (
    <SafeAreaView style={styles.screen}>
      <View style={styles.top}><Pressable onPress={() => router.back()}><Text style={styles.back}>← Quay lại</Text></Pressable></View>
      <CameraView style={styles.camera} barcodeScannerSettings={{ barcodeTypes: ['qr', 'ean13', 'ean8', 'code128'] }}
        onBarcodeScanned={scanned ? undefined : ({ data }) => { setScanned(true); openCode(data); }} />
      <View style={styles.footer}>
        {scanned && <Pressable onPress={() => setScanned(false)}><Text style={styles.back}>Quét lại</Text></Pressable>}
        <Text style={styles.label}>Hoặc nhập mã SKU/serial</Text>
        <TextInput style={styles.input} value={code} onChangeText={setCode} placeholder="Nhập mã..." autoCapitalize="none" />
        <Pressable style={styles.primary} onPress={() => openCode(code)}><Text style={styles.primaryText}>Tra mã</Text></Pressable>
      </View>
    </SafeAreaView>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#f2f5fa' },
  top: { padding: 12 },
  back: { color: '#2457c5', fontWeight: '700' },
  camera: { height: 320, width: '100%' },
  footer: { padding: 16, gap: 10 },
  label: { color: '#344054', fontWeight: '600' },
  input: { height: 48, borderWidth: 1, borderColor: '#d0d5dd', backgroundColor: '#fff', borderRadius: 12, paddingHorizontal: 14 },
  primary: { height: 48, backgroundColor: '#2457c5', borderRadius: 12, alignItems: 'center', justifyContent: 'center' },
  primaryText: { color: '#fff', fontWeight: '700' },
  permission: { flex: 1, justifyContent: 'center', padding: 24, gap: 16 },
  title: { fontSize: 28, fontWeight: '700', color: '#14213d' },
  body: { color: '#475467', lineHeight: 24 },
});
