import { useQuery } from '@tanstack/react-query';
import { Redirect } from 'expo-router';
import { useState } from 'react';
import { FlatList, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import {
  pendingApprovals,
  reviewApproval,
  type ManagerApproval,
} from '@/features/orders/manager-api';
import { useSessionStore } from '@/store/session';
import {
  Badge,
  Button,
  ConfirmDialog,
  Empty,
  Field,
  Header,
  Loading,
  Notice,
} from '@/components/ui';
import { money, ui } from '@/theme/tokens';
export default function ManagerApprovalsScreen() {
  const { hydrated, accessToken, profile } = useSessionStore();
  const [notes, setNotes] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState('');
  const [confirm, setConfirm] = useState<{
    item: ManagerApproval;
    approve: boolean;
  } | null>(null);
  const approvals = useQuery({
    queryKey: ['manager-approvals'],
    queryFn: pendingApprovals,
    enabled: Boolean(
      accessToken && (profile?.role === 'MANAGER' || profile?.role === 'ADMIN')
    ),
    refetchInterval: 30_000,
  });
  if (!hydrated) return null;
  if (!accessToken) return <Redirect href="/login" />;
  if (profile?.role !== 'MANAGER' && profile?.role !== 'ADMIN')
    return <Redirect href="/(tabs)/home" />;
  const review = async (item: ManagerApproval, approve: boolean) => {
    const note = (notes[item.id] ?? '').trim();
    if (!approve && note.length < 3) {
      setError('Nhập lý do từ chối ít nhất 3 ký tự.');
      return;
    }
    setBusy(item.id);
    setError('');
    try {
      await reviewApproval(item, approve, note);
      await approvals.refetch();
    } catch (e) {
      setError(
        e instanceof Error
          ? e.message
          : 'Không xử lý được yêu cầu. Tải lại danh sách.'
      );
    } finally {
      setBusy(null);
    }
  };
  return (
    <SafeAreaView style={ui.screen}>
      <View
        style={{ flex: 1, width: '100%', maxWidth: 900, alignSelf: 'center' }}
      >
        <View style={{ padding: 20, gap: 12 }}>
          <Header
            back
            title="Duyệt giảm giá"
            subtitle="Kiểm tra số tiền và lý do trước khi duyệt."
          />
          <Button
            label="Cập nhật danh sách"
            variant="ghost"
            icon="refresh-outline"
            onPress={() => void approvals.refetch()}
          />
          {error ? <Notice text={error} /> : null}
        </View>
        {approvals.isLoading ? (
          <Loading />
        ) : approvals.isError ? (
          <Empty
            title="Chưa tải được yêu cầu"
            description={approvals.error.message}
            action="Thử lại"
            onAction={() => void approvals.refetch()}
          />
        ) : (
          <FlatList
            data={approvals.data}
            keyExtractor={(item) => item.id}
            keyboardShouldPersistTaps="handled"
            contentContainerStyle={{ padding: 20, paddingTop: 0, gap: 16 }}
            ListEmptyComponent={
              <Empty
                icon="checkmark-done-outline"
                title="Đã xử lý hết yêu cầu"
                description="Các yêu cầu giảm giá mới của nhân viên sẽ xuất hiện tại đây."
              />
            }
            renderItem={({ item }) => (
              <View style={ui.card}>
                <View style={ui.between}>
                  <Text style={ui.heading}>#{item.orderCode}</Text>
                  <Badge value="PENDING" />
                </View>
                <Text style={ui.muted}>
                  Người đề xuất: {item.requestedByName ?? 'Nhân viên'}
                </Text>
                <Text style={ui.body}>{item.lines.join(', ')}</Text>
                <Text style={ui.body}>Lý do: {item.reason}</Text>
                <View style={ui.divider} />
                <View style={ui.between}>
                  <Text style={ui.muted}>Mức giảm đề xuất</Text>
                  <Text style={ui.price}>{money(item.discountVnd)}</Text>
                </View>
                <Text style={ui.body}>
                  Tổng sau giảm: {money(item.proposedTotalVnd)}
                </Text>
                <Field
                  label="Ghi chú duyệt / lý do từ chối"
                  value={notes[item.id] ?? ''}
                  onChangeText={(text) =>
                    setNotes((current) => ({ ...current, [item.id]: text }))
                  }
                />
                <Button
                  label="Duyệt mức giảm"
                  busy={busy === item.id}
                  disabled={busy !== null}
                  onPress={() => setConfirm({ item, approve: true })}
                />
                <Button
                  label="Từ chối yêu cầu"
                  variant="danger"
                  disabled={busy !== null}
                  onPress={() => setConfirm({ item, approve: false })}
                />
              </View>
            )}
          />
        )}
        <ConfirmDialog
          visible={Boolean(confirm)}
          title={
            confirm?.approve ? 'Duyệt yêu cầu giảm giá?' : 'Từ chối yêu cầu?'
          }
          description={
            confirm
              ? `Đơn ${confirm.item.orderCode} · Giảm ${money(confirm.item.discountVnd)}`
              : ''
          }
          confirmLabel={confirm?.approve ? 'Duyệt giảm giá' : 'Từ chối yêu cầu'}
          onClose={() => setConfirm(null)}
          onConfirm={() => {
            if (confirm) void review(confirm.item, confirm.approve);
          }}
        />
      </View>
    </SafeAreaView>
  );
}
