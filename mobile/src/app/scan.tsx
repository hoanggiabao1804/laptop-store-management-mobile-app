import { CameraView, useCameraPermissions } from 'expo-camera';
import { router, useFocusEffect } from 'expo-router';
import { useCallback, useRef, useState } from 'react';
import { Linking, Platform, StyleSheet, Text, View } from 'react-native';
import { apiRequest } from '@/api/client';
import { Button, Field, Header, Icon, Notice, Screen } from '@/components/ui';
import { colors, ui } from '@/theme/tokens';
export default function ScanScreen() {
  const [permission, requestPermission] = useCameraPermissions();
  const [code, setCode] = useState('');
  const [busy, setBusy] = useState(false);
  const [scanned, setScanned] = useState(false);
  const [focused, setFocused] = useState(false);
  const [error, setError] = useState('');
  const lock = useRef(false);
  useFocusEffect(
    useCallback(() => {
      setFocused(true);
      return () => setFocused(false);
    }, [])
  );
  const openCode = async (value: string) => {
    if (!value.trim() || lock.current) return;
    lock.current = true;
    setScanned(true);
    setBusy(true);
    setError('');
    try {
      const result = await apiRequest<{ productId: string }>(
        `/skus/lookup?code=${encodeURIComponent(value.trim())}`
      );
      router.push({
        pathname: '/product/[id]',
        params: { id: result.productId },
      });
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không tìm thấy mã sản phẩm.');
    } finally {
      setBusy(false);
      lock.current = false;
    }
  };
  return (
    <Screen>
      <Header
        title="Quét mã sản phẩm"
        back
        subtitle="Quét barcode hoặc nhập mã SKU để mở sản phẩm."
      />
      {Platform.OS !== 'web' && permission?.granted && focused ? (
        <View style={s.cameraFrame}>
          <CameraView
            style={s.camera}
            barcodeScannerSettings={{
              barcodeTypes: ['qr', 'ean13', 'ean8', 'code128'],
            }}
            onBarcodeScanned={
              scanned
                ? undefined
                : ({ data }) => {
                    setCode(data);
                    void openCode(data);
                  }
            }
          />
        </View>
      ) : (
        <View style={[ui.card, { alignItems: 'center' }]}>
          <Icon name="scan-outline" size={64} />
          <Text style={[ui.muted, { textAlign: 'center' }]}>
            {Platform.OS === 'web'
              ? 'Trên trình duyệt, nhập mã SKU hoặc dùng máy quét mã vạch như bàn phím.'
              : 'Camera dùng để đọc mã sản phẩm. Bạn vẫn có thể nhập mã bên dưới.'}
          </Text>
          {Platform.OS !== 'web' ? (
            <Button
              label={
                permission?.canAskAgain === false
                  ? 'Mở cài đặt camera'
                  : 'Cho phép camera'
              }
              variant="secondary"
              onPress={() => {
                void (
                  permission?.canAskAgain === false
                    ? Linking.openSettings()
                    : requestPermission()
                ).catch(() =>
                  setError(
                    'Chưa mở được quyền camera. Bạn có thể nhập mã bên dưới.'
                  )
                );
              }}
            />
          ) : null}
        </View>
      )}
      {scanned ? (
        <Button
          label="Quét lại"
          variant="secondary"
          disabled={busy}
          onPress={() => {
            setScanned(false);
            setError('');
          }}
        />
      ) : null}
      <View style={ui.card}>
        <Field
          label="Mã SKU hoặc barcode"
          placeholder="Ví dụ: LT-ASUS-VB15-I5"
          value={code}
          onChangeText={setCode}
          autoCapitalize="characters"
          onSubmitEditing={() => void openCode(code)}
        />
        <Button
          label="Tra mã sản phẩm"
          icon="search-outline"
          busy={busy}
          disabled={!code.trim()}
          onPress={() => void openCode(code)}
        />
      </View>
      {error ? <Notice text={error} /> : null}
    </Screen>
  );
}
const s = StyleSheet.create({
  cameraFrame: {
    borderRadius: 20,
    overflow: 'hidden',
    backgroundColor: colors.dark,
  },
  camera: { height: 300, width: '100%' },
});
