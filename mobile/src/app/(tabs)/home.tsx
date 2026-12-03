import { useQuery } from '@tanstack/react-query';
import { router, type Href } from 'expo-router';
import { Pressable, StyleSheet, Text, View } from 'react-native';
import { apiRequest } from '@/api/client';
import { useSessionStore } from '@/store/session';
import { useCart } from '@/features/orders/cart';
import {
  Button,
  Empty,
  Header,
  Icon,
  IconButton,
  Loading,
  Screen,
  type IconName,
} from '@/components/ui';
import { colors, money, ui } from '@/theme/tokens';
type Summary = {
  ordersCompleted?: number;
  revenueVnd?: number;
  completedOrders?: number;
};
const tools: { title: string; detail: string; icon: IconName; href: Href }[] = [
  {
    title: 'Tra sản phẩm',
    detail: 'Giá bán, cấu hình & tồn kho',
    icon: 'laptop-outline',
    href: '/(tabs)/products',
  },
  {
    title: 'Quét mã',
    detail: 'Tìm nhanh bằng mã vạch',
    icon: 'scan-outline',
    href: '/scan',
  },
  {
    title: 'Tìm khách hàng',
    detail: 'Tra cứu & tạo hồ sơ',
    icon: 'people-outline',
    href: '/(tabs)/customers',
  },
  {
    title: 'So sánh cấu hình',
    detail: 'Tư vấn các lựa chọn SKU',
    icon: 'git-compare-outline',
    href: '/compare',
  },
  {
    title: 'Tra bảo hành',
    detail: 'Kiểm tra theo số serial',
    icon: 'shield-checkmark-outline',
    href: '/warranty',
  },
];
export default function HomeScreen() {
  const profile = useSessionStore((s) => s.profile);
  const count = useCart((s) =>
    s.lines.reduce((sum, line) => sum + line.quantity, 0)
  );
  const summary = useQuery({
    queryKey: ['me-sales-summary'],
    queryFn: () => apiRequest<Summary>('/me/sales-summary'),
  });
  return (
    <Screen tabs>
      <View style={ui.between}>
        <View style={ui.row}>
          <View style={s.logo}>
            <Icon name="laptop-outline" color={colors.surface} />
          </View>
          <Text style={s.brand}>Laptop Staff</Text>
        </View>
        <IconButton
          icon="notifications-outline"
          label="Thông báo nội bộ"
          onPress={() => router.push('/notifications')}
        />
      </View>
      <Header
        title="Quầy bán hàng"
        subtitle={`Xin chào, ${profile?.displayName ?? 'nhân viên'}`}
      />
      <View style={s.sale}>
        <View style={ui.between}>
          <Text style={s.saleTitle}>
            {count ? 'Tiếp tục đơn đang tạo' : 'Bắt đầu đơn hàng mới'}
          </Text>
          <Icon name="bag-handle-outline" color={colors.onDark} size={32} />
        </View>
        <Text style={s.saleText}>
          {count
            ? `Giỏ hàng có ${count} sản phẩm. Kiểm tra thông tin trước khi lưu nháp.`
            : 'Chọn sản phẩm và khách hàng để tạo đơn tại quầy.'}
        </Text>
        <Button
          label={count ? 'Mở giỏ hàng' : 'Chọn sản phẩm'}
          variant="secondary"
          icon="arrow-forward"
          onPress={() => router.push(count ? '/cart' : '/(tabs)/products')}
        />
      </View>
      <View style={{ gap: 12 }}>
        <Text style={ui.heading}>Công cụ bán hàng</Text>
        <View style={s.tools}>
          {tools.map((item) => (
            <Pressable
              key={item.title}
              accessibilityRole="button"
              onPress={() => router.push(item.href)}
              style={({ pressed }) => [s.tool, { opacity: pressed ? 0.65 : 1 }]}
            >
              <View style={s.toolIcon}>
                <Icon name={item.icon} />
              </View>
              <View style={{ flex: 1, gap: 4 }}>
                <Text style={s.toolTitle}>{item.title}</Text>
                <Text style={ui.muted}>{item.detail}</Text>
              </View>
              <Icon name="chevron-forward" color={colors.muted} size={18} />
            </Pressable>
          ))}
        </View>
      </View>
      <View style={ui.card}>
        <View style={ui.between}>
          <Text style={ui.heading}>Kết quả cá nhân</Text>
          <Text style={ui.muted}>Tháng này</Text>
        </View>
        {summary.isLoading ? (
          <Loading />
        ) : summary.isError ? (
          <Empty
            title="Chưa tải được kết quả"
            description={summary.error.message}
            action="Thử lại"
            onAction={() => void summary.refetch()}
          />
        ) : (
          <View style={s.metrics}>
            <View style={{ gap: 6 }}>
              <Text style={ui.muted}>Đơn hoàn tất</Text>
              <Text style={s.value}>
                {summary.data?.ordersCompleted ??
                  summary.data?.completedOrders ??
                  0}
              </Text>
            </View>
            <View style={{ gap: 6 }}>
              <Text style={ui.muted}>Doanh thu</Text>
              <Text style={s.value}>
                {money(summary.data?.revenueVnd ?? 0)}
              </Text>
            </View>
          </View>
        )}
      </View>
      {['MANAGER', 'ADMIN'].includes(profile?.role ?? '') ? (
        <Button
          label="Duyệt yêu cầu giảm giá"
          variant="secondary"
          icon="checkmark-done-outline"
          onPress={() => router.push('/manager-approvals')}
        />
      ) : null}
    </Screen>
  );
}
const s = StyleSheet.create({
  logo: { backgroundColor: colors.primary, borderRadius: 12, padding: 9 },
  brand: { fontSize: 20, fontWeight: '800', color: colors.ink },
  sale: {
    backgroundColor: colors.dark,
    padding: 24,
    borderRadius: 22,
    gap: 16,
  },
  saleTitle: {
    color: colors.surface,
    fontSize: 22,
    fontWeight: '700',
    flex: 1,
  },
  saleText: { color: colors.onDark, fontSize: 15, lineHeight: 23 },
  tools: {
    backgroundColor: colors.surface,
    borderRadius: 18,
    overflow: 'hidden',
  },
  tool: {
    padding: 16,
    minHeight: 80,
    flexDirection: 'row',
    alignItems: 'center',
    gap: 14,
    borderBottomColor: colors.border,
    borderBottomWidth: StyleSheet.hairlineWidth,
  },
  toolIcon: {
    width: 46,
    height: 46,
    borderRadius: 13,
    backgroundColor: colors.primarySoft,
    justifyContent: 'center',
    alignItems: 'center',
  },
  toolTitle: { fontSize: 16, fontWeight: '700', color: colors.ink },
  metrics: { flexDirection: 'row', flexWrap: 'wrap', gap: 28 },
  value: {
    fontSize: 24,
    fontWeight: '800',
    color: colors.ink,
    fontVariant: ['tabular-nums'],
  },
});
