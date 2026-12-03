import { useQuery } from '@tanstack/react-query';
import { Redirect, router } from 'expo-router';
import { useState } from 'react';
import { FlatList, Pressable, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { getNotifications, markRead } from '@/features/notifications/api';
import { useSessionStore } from '@/store/session';
import { Badge, Button, Empty, Header, Loading, Notice } from '@/components/ui';
import { colors, ui } from '@/theme/tokens';
export default function NotificationsScreen() {
  const { hydrated, accessToken } = useSessionStore();
  const [error, setError] = useState('');
  const inbox = useQuery({
    queryKey: ['notifications'],
    queryFn: getNotifications,
    enabled: Boolean(accessToken),
    refetchInterval: 30_000,
  });
  if (!hydrated) return null;
  if (!accessToken) return <Redirect href="/login" />;
  return (
    <SafeAreaView style={ui.screen}>
      <View style={s.container}>
        <View style={s.header}>
          <Header
            back
            title="Thông báo"
            subtitle={`${inbox.data?.unreadCount ?? 0} thông báo chưa đọc`}
          />
          <Button
            label="Tải lại thông báo"
            variant="ghost"
            icon="refresh-outline"
            onPress={() => void inbox.refetch()}
          />
          {error ? <Notice text={error} /> : null}
        </View>
        {inbox.isLoading ? (
          <Loading />
        ) : inbox.isError ? (
          <Empty
            title="Chưa tải được thông báo"
            description={inbox.error.message}
            action="Thử lại"
            onAction={() => void inbox.refetch()}
          />
        ) : (
          <FlatList
            data={inbox.data?.items}
            keyExtractor={(item) => item.id}
            contentContainerStyle={s.list}
            ListEmptyComponent={
              <Empty
                icon="notifications-outline"
                title="Chưa có thông báo"
                description="Thông tin duyệt giảm giá và cập nhật đơn hàng sẽ xuất hiện ở đây."
              />
            }
            renderItem={({ item }) => (
              <Pressable
                accessibilityRole="button"
                style={({ pressed }) => [
                  s.card,
                  !item.readAt && s.unread,
                  { opacity: pressed ? 0.7 : 1 },
                ]}
                onPress={() =>
                  void (async () => {
                    setError('');
                    try {
                      if (!item.readAt) await markRead(item.id);
                      await inbox.refetch();
                      if (item.orderId)
                        router.push({
                          pathname: '/order/[id]',
                          params: { id: item.orderId },
                        });
                    } catch (e) {
                      setError(
                        e instanceof Error
                          ? e.message
                          : 'Chưa mở được thông báo.'
                      );
                    }
                  })()
                }
              >
                {!item.readAt ? (
                  <Badge value="PENDING" label="Chưa đọc" />
                ) : null}
                <Text style={ui.heading}>{item.title}</Text>
                <Text style={ui.body}>{item.body}</Text>
                <Text style={ui.muted}>
                  {new Date(item.createdAt).toLocaleString('vi-VN')}
                </Text>
              </Pressable>
            )}
          />
        )}
      </View>
    </SafeAreaView>
  );
}
const s = StyleSheet.create({
  container: { flex: 1, width: '100%', maxWidth: 900, alignSelf: 'center' },
  header: { padding: 20, gap: 12 },
  list: { padding: 20, paddingTop: 0, gap: 12 },
  card: {
    backgroundColor: colors.surface,
    padding: 20,
    borderRadius: 16,
    gap: 10,
    borderLeftWidth: 4,
    borderLeftColor: colors.transparent,
  },
  unread: { borderLeftColor: colors.primary },
});
