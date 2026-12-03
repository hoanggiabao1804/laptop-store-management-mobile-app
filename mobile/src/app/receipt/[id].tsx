import { useQuery } from '@tanstack/react-query';
import { Redirect, useLocalSearchParams } from 'expo-router';
import { StyleSheet, Text, View } from 'react-native';
import { getReceipt } from '@/features/orders/api';
import { useSessionStore } from '@/store/session';
import { Badge, Empty, Header, Icon, Loading, Screen } from '@/components/ui';
import { colors, money, ui } from '@/theme/tokens';

export default function ReceiptScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { hydrated, accessToken } = useSessionStore();
  const receipt = useQuery({
    queryKey: ['receipt', id],
    queryFn: () => getReceipt(id),
    enabled: Boolean(id && accessToken),
  });
  if (!hydrated) return null;
  if (!accessToken) return <Redirect href="/login" />;
  const data = receipt.data;
  return (
    <Screen>
      <Header
        title="Phiếu bán hàng"
        back
        subtitle="Phiếu nội bộ lưu thông tin tại thời điểm bán."
      />
      {receipt.isLoading ? (
        <Loading />
      ) : receipt.isError ? (
        <Empty
          title="Chưa tải được phiếu"
          description={receipt.error.message}
          action="Thử lại"
          onAction={() => void receipt.refetch()}
        />
      ) : data ? (
        <>
          <View style={s.receipt}>
            <View style={ui.row}>
              <Icon name="receipt-outline" size={32} />
              <Text style={[ui.heading, { flex: 1 }]}>{data.storeName}</Text>
            </View>
            <Text style={ui.muted}>{data.storeAddress}</Text>
            <View style={ui.between}>
              <Text style={s.code}>#{data.orderCode}</Text>
              <Badge value="COMPLETED" />
            </View>
            <View style={ui.divider} />
            <Text style={ui.body}>Nhân viên: {data.salesStaffName}</Text>
            <Text style={ui.body}>Khách hàng: {data.customerName}</Text>
            {data.customerPhoneMasked ? (
              <Text style={ui.muted}>{data.customerPhoneMasked}</Text>
            ) : null}
            <Text style={ui.muted}>
              Bàn giao:{' '}
              {data.completedAt
                ? new Date(data.completedAt).toLocaleString('vi-VN')
                : '—'}
            </Text>
          </View>
          <Text style={ui.heading}>Sản phẩm đã bàn giao</Text>
          {data.lines.map((line, index) => (
            <View key={`${line.skuCode}-${index}`} style={ui.card}>
              <Text style={ui.heading}>{line.productName}</Text>
              <Text style={ui.body}>{line.skuName}</Text>
              <Text selectable style={ui.muted}>
                {line.skuCode}
              </Text>
              <View style={ui.between}>
                <Text style={ui.body}>
                  {line.quantity} × {money(line.unitPriceVnd)}
                </Text>
                <Text style={ui.price}>{money(line.lineTotalVnd)}</Text>
              </View>
              {line.serials.length ? (
                <Text selectable style={ui.body}>
                  Serial: {line.serials.join(', ')}
                </Text>
              ) : null}
              <View style={ui.divider} />
              <Text style={ui.label}>Bảo hành {line.warrantyMonths} tháng</Text>
              {line.warrantyEndsAt ? (
                <Text style={ui.body}>
                  Đến{' '}
                  {new Date(line.warrantyEndsAt).toLocaleDateString('vi-VN')}
                </Text>
              ) : null}
              {line.warrantyPolicy ? (
                <Text style={ui.muted}>{line.warrantyPolicy}</Text>
              ) : null}
            </View>
          ))}
          <View style={ui.card}>
            <View style={ui.between}>
              <Text style={ui.muted}>Tạm tính</Text>
              <Text style={ui.body}>{money(data.subtotalVnd)}</Text>
            </View>
            <View style={ui.between}>
              <Text style={ui.muted}>Giảm giá</Text>
              <Text style={ui.body}>{money(data.discountVnd)}</Text>
            </View>
            <View style={ui.divider} />
            <View style={ui.between}>
              <Text style={ui.heading}>Tổng thanh toán</Text>
              <Text style={ui.price}>{money(data.totalVnd)}</Text>
            </View>
            {data.payment ? (
              <Text style={ui.muted}>
                {data.payment.method === 'CASH' ? 'Tiền mặt' : 'Chuyển khoản'}:{' '}
                {money(data.payment.amountVnd)}
                {data.payment.confirmedBy
                  ? ` · Xác nhận bởi ${data.payment.confirmedBy}`
                  : ''}
              </Text>
            ) : null}
          </View>
          <Text style={ui.muted}>{data.note}</Text>
        </>
      ) : null}
    </Screen>
  );
}
const s = StyleSheet.create({
  receipt: {
    backgroundColor: colors.surface,
    padding: 24,
    borderRadius: 18,
    gap: 12,
    borderTopWidth: 4,
    borderTopColor: colors.primary,
  },
  code: { fontSize: 22, fontWeight: '800', color: colors.ink },
});
