import { useState } from 'react';
import { Redirect, router } from 'expo-router';
import { StyleSheet, Text, View } from 'react-native';
import { queryClient } from '@/api/query-client';
import { createDraft, updateDraft } from '@/features/orders/api';
import { useCart } from '@/features/orders/cart';
import { useSessionStore } from '@/store/session';
import {
  Button,
  ConfirmDialog,
  Empty,
  Header,
  Icon,
  IconButton,
  Notice,
  Screen,
} from '@/components/ui';
import { colors, money, ui } from '@/theme/tokens';
export default function CartScreen() {
  const cart = useCart();
  const session = useSessionStore();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [remove, setRemove] = useState<string | null>(null);
  const save = async () => {
    if (
      !cart.lines.length ||
      cart.lines.some(
        (line) => !Number.isSafeInteger(line.quantity) || line.quantity < 1
      )
    ) {
      setError('Giỏ hàng cần ít nhất một SKU với số lượng hợp lệ.');
      return;
    }
    setBusy(true);
    setError('');
    try {
      const input = {
        customerId: cart.customerId,
        items: cart.lines.map(({ skuId, quantity }) => ({ skuId, quantity })),
      };
      const result = cart.draftId
        ? await updateDraft(cart.draftId, {
            ...input,
            version: cart.version ?? undefined,
          })
        : await createDraft(input);
      cart.markSaved(result);
      await queryClient.invalidateQueries({ queryKey: ['orders'] });
      router.push({ pathname: '/order/[id]', params: { id: result.id } });
    } catch (e) {
      setError(
        e instanceof Error
          ? e.message
          : 'Không lưu được nháp. Nội dung giỏ vẫn được giữ.'
      );
    } finally {
      setBusy(false);
    }
  };
  if (!session.hydrated) return null;
  if (!session.accessToken) return <Redirect href="/login" />;
  const total = cart.lines.reduce(
    (sum, line) => sum + line.displayPriceVnd * line.quantity,
    0
  );
  return (
    <Screen>
      <Header
        title="Giỏ hàng"
        back
        subtitle={
          cart.draftId
            ? 'Đang chỉnh sửa đơn nháp đã lưu'
            : 'Chọn cấu hình, kiểm tra số lượng và lưu đơn nháp.'
        }
      />
      <View style={ui.card}>
        <View style={ui.row}>
          <Icon name="person-circle-outline" size={30} />
          <View style={{ flex: 1 }}>
            <Text style={ui.muted}>Khách hàng</Text>
            <Text style={ui.heading}>{cart.customerName}</Text>
          </View>
        </View>
        <View style={ui.between}>
          <Button
            label="Chọn khách"
            variant="secondary"
            onPress={() => router.push('/(tabs)/customers')}
          />
          <Button
            label="Khách lẻ"
            variant="ghost"
            onPress={() => cart.chooseCustomer(null, 'Khách lẻ')}
          />
        </View>
      </View>
      {cart.lines.length === 0 ? (
        <Empty
          icon="bag-outline"
          title="Giỏ hàng đang trống"
          description="Chọn sản phẩm và cấu hình phù hợp để bắt đầu đơn hàng."
          action="Chọn sản phẩm"
          onAction={() => router.push('/(tabs)/products')}
        />
      ) : (
        cart.lines.map((line) => (
          <View key={line.skuId} style={ui.card}>
            <View style={ui.between}>
              <Text style={[ui.heading, { flex: 1 }]}>{line.productName}</Text>
              <IconButton
                icon="trash-outline"
                label={`Bỏ ${line.productName} khỏi giỏ`}
                onPress={() => setRemove(line.skuId)}
              />
            </View>
            <Text selectable style={ui.muted}>
              {line.skuCode}
            </Text>
            <Text style={ui.price}>{money(line.displayPriceVnd)}</Text>
            <View style={ui.between}>
              <View style={ui.row}>
                <IconButton
                  icon="remove"
                  label="Giảm số lượng"
                  onPress={() =>
                    line.quantity > 1
                      ? cart.quantity(line.skuId, line.quantity - 1)
                      : setRemove(line.skuId)
                  }
                />
                <Text
                  accessibilityLabel={`Số lượng ${line.quantity}`}
                  style={s.quantity}
                >
                  {line.quantity}
                </Text>
                <IconButton
                  icon="add"
                  label="Tăng số lượng"
                  onPress={() => cart.quantity(line.skuId, line.quantity + 1)}
                />
              </View>
              <Text style={ui.label}>
                {money(line.displayPriceVnd * line.quantity)}
              </Text>
            </View>
          </View>
        ))
      )}
      {cart.lines.length ? (
        <>
          <Button
            label="Thêm sản phẩm"
            variant="secondary"
            icon="add-outline"
            onPress={() => router.push('/(tabs)/products')}
          />
          <View style={ui.card}>
            <View style={ui.between}>
              <Text style={ui.heading}>Tạm tính</Text>
              <Text style={ui.price}>{money(total)}</Text>
            </View>
            <Text style={ui.muted}>
              Giá và tồn kho sẽ được kiểm tra lại khi xác nhận đơn. Lưu nháp
              chưa giữ hàng.
            </Text>
          </View>
        </>
      ) : null}
      {error ? <Notice text={error} /> : null}
      <Button
        label="Lưu đơn nháp"
        icon="save-outline"
        busy={busy}
        disabled={!cart.lines.length}
        onPress={() => void save()}
      />
      <ConfirmDialog
        visible={Boolean(remove)}
        title="Bỏ sản phẩm khỏi giỏ?"
        description={
          cart.lines.find((line) => line.skuId === remove)?.productName ?? ''
        }
        confirmLabel="Bỏ khỏi giỏ"
        onClose={() => setRemove(null)}
        onConfirm={() => {
          if (remove) cart.quantity(remove, 0);
        }}
      />
    </Screen>
  );
}
const s = StyleSheet.create({
  quantity: {
    fontSize: 20,
    fontWeight: '700',
    color: colors.ink,
    minWidth: 28,
    textAlign: 'center',
  },
});
