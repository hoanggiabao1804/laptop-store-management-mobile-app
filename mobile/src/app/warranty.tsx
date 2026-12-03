import { useState } from 'react';
import { router } from 'expo-router';
import { Text, View } from 'react-native';
import { apiRequest } from '@/api/client';
import {
  Badge,
  Button,
  Empty,
  Field,
  Header,
  Icon,
  Notice,
  Screen,
} from '@/components/ui';
import { ui } from '@/theme/tokens';
type Warranty = {
  serial: string;
  productName: string;
  skuName: string;
  skuCode: string;
  orderId: string;
  orderCode: string;
  customerName: string;
  deliveredAt: string;
  warrantyMonths: number;
  warrantyEndsAt: string;
  status: string;
  daysRemaining: number;
  warrantyPolicy?: string;
};
const date = (value: string) => new Date(value).toLocaleDateString('vi-VN');
export default function WarrantyScreen() {
  const [serial, setSerial] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [result, setResult] = useState<Warranty | null>(null);
  const lookup = async () => {
    setLoading(true);
    setError('');
    setResult(null);
    try {
      setResult(
        await apiRequest<Warranty>(
          `/warranties/lookup?serial=${encodeURIComponent(serial.trim())}`
        )
      );
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không thể tra bảo hành.');
    } finally {
      setLoading(false);
    }
  };
  return (
    <Screen>
      <Header
        title="Tra cứu bảo hành"
        back
        subtitle="Kiểm tra thời hạn bảo hành từ số serial đã bàn giao."
      />
      <View style={ui.card}>
        <Field
          label="Số serial sản phẩm"
          value={serial}
          onChangeText={setSerial}
          placeholder="Nhập serial trên sản phẩm"
          autoCapitalize="characters"
        />
        <Button
          label="Kiểm tra bảo hành"
          icon="search-outline"
          busy={loading}
          disabled={!serial.trim()}
          onPress={() => void lookup()}
        />
      </View>
      {error ? <Notice text={error} /> : null}
      {result ? (
        <View style={ui.card}>
          <View style={ui.row}>
            <Icon name="shield-checkmark-outline" />
            <Text style={ui.heading}>{result.productName}</Text>
          </View>
          <Badge
            value={result.status === 'ACTIVE' ? 'IN_STOCK' : 'OUT_OF_STOCK'}
            label={
              result.status === 'ACTIVE'
                ? `Còn bảo hành · ${result.daysRemaining} ngày`
                : 'Đã hết bảo hành'
            }
          />
          <Text style={ui.body}>{result.skuName}</Text>
          <Text selectable style={ui.muted}>
            Serial: {result.serial}
          </Text>
          <View style={ui.divider} />
          <Text style={ui.body}>Khách hàng: {result.customerName}</Text>
          <Text style={ui.body}>Ngày bàn giao: {date(result.deliveredAt)}</Text>
          <Text style={ui.body}>
            Hạn bảo hành: {date(result.warrantyEndsAt)}
          </Text>
          <Text style={ui.body}>{result.warrantyPolicy}</Text>
          <Button
            label={`Xem đơn ${result.orderCode}`}
            variant="secondary"
            onPress={() =>
              router.push({
                pathname: '/order/[id]',
                params: { id: result.orderId },
              })
            }
          />
        </View>
      ) : !loading && !error ? (
        <Empty
          icon="shield-checkmark-outline"
          title="Theo dõi sau bán hàng"
          description="Kết quả hiển thị sản phẩm, ngày bàn giao và chính sách bảo hành trong các đơn bạn được phép xem."
        />
      ) : null}
    </Screen>
  );
}
