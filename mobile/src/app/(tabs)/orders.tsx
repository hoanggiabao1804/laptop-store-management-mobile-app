import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useState } from 'react';
import { FlatList, Pressable, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { listOrders } from '@/features/orders/api';
import { Badge, Button, Empty, Header, Icon, Loading } from '@/components/ui';
import { colors, money, ui } from '@/theme/tokens';
const date = new Intl.DateTimeFormat('vi-VN', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
});
export default function OrdersScreen() {
  const [page, setPage] = useState(1);
  const orders = useQuery({
    queryKey: ['orders', page],
    queryFn: () => listOrders(page),
  });
  return (
    <SafeAreaView style={ui.screen} edges={['top', 'left', 'right']}>
      <View style={s.container}>
        <View style={s.header}>
          <Header
            title="Đơn hàng"
            subtitle="Theo dõi từ đơn nháp đến khi bàn giao."
          />
          <Button
            label="Giỏ hàng / Tạo đơn"
            icon="add-outline"
            onPress={() => router.push('/cart')}
          />
        </View>
        {orders.isLoading ? (
          <Loading />
        ) : orders.isError ? (
          <Empty
            title="Chưa tải được đơn hàng"
            description={orders.error.message}
            action="Thử lại"
            onAction={() => void orders.refetch()}
          />
        ) : (
          <FlatList
            data={orders.data?.items}
            keyExtractor={(item) => item.id}
            contentContainerStyle={s.list}
            refreshing={orders.isRefetching}
            onRefresh={() => void orders.refetch()}
            ListHeaderComponent={
              <Text style={ui.muted}>
                {orders.data?.total ?? 0} đơn hàng được phép xem
              </Text>
            }
            ListFooterComponent={
              <View style={{ gap: 12, paddingTop: 8 }}>
                <Text style={[ui.muted, { textAlign: 'center' }]}>
                  Trang {page} /{' '}
                  {Math.max(
                    1,
                    Math.ceil(
                      (orders.data?.total ?? 0) / (orders.data?.pageSize ?? 20)
                    )
                  )}
                </Text>
                <View style={ui.between}>
                  <Button
                    label="Trang trước"
                    variant="secondary"
                    icon="chevron-back"
                    disabled={page <= 1}
                    onPress={() => setPage(page - 1)}
                  />
                  <Button
                    label="Trang sau"
                    variant="secondary"
                    icon="chevron-forward"
                    disabled={
                      page * (orders.data?.pageSize ?? 20) >=
                      (orders.data?.total ?? 0)
                    }
                    onPress={() => setPage(page + 1)}
                  />
                </View>
              </View>
            }
            ListEmptyComponent={
              <Empty
                icon="receipt-outline"
                title="Chưa có đơn hàng"
                description="Tạo đơn nháp đầu tiên từ giỏ hàng của bạn."
              />
            }
            renderItem={({ item }) => (
              <Pressable
                accessibilityRole="button"
                style={({ pressed }) => [
                  s.card,
                  { opacity: pressed ? 0.7 : 1 },
                ]}
                onPress={() =>
                  router.push({
                    pathname: '/order/[id]',
                    params: { id: item.id },
                  })
                }
              >
                <View style={ui.between}>
                  <Text style={s.code}>#{item.code}</Text>
                  <Badge value={item.status} />
                </View>
                <View style={ui.row}>
                  <Icon name="person-outline" color={colors.muted} size={16} />
                  <Text style={ui.body}>{item.customerName ?? 'Khách lẻ'}</Text>
                </View>
                <View style={ui.between}>
                  <Text style={ui.price}>{money(item.totalVnd)}</Text>
                  <Badge value={item.paymentStatus} />
                </View>
                {item.createdAt ? (
                  <Text style={ui.muted}>
                    {date.format(new Date(item.createdAt))}
                  </Text>
                ) : null}
              </Pressable>
            )}
          />
        )}
      </View>
    </SafeAreaView>
  );
}
const s = StyleSheet.create({
  container: { flex: 1, maxWidth: 900, width: '100%', alignSelf: 'center' },
  header: { padding: 20, gap: 16 },
  list: { padding: 20, paddingTop: 0, gap: 14 },
  card: {
    backgroundColor: colors.surface,
    padding: 20,
    borderRadius: 18,
    gap: 16,
  },
  code: { fontSize: 16, fontWeight: '800', color: colors.ink },
});
