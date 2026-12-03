import { useQuery } from '@tanstack/react-query';
import { Redirect, router, useLocalSearchParams } from 'expo-router';
import { useState } from 'react';
import { Text, View } from 'react-native';
import {
  Badge,
  Button,
  ConfirmDialog,
  Empty,
  Field,
  Header,
  Icon,
  Loading,
  Notice,
  Screen,
} from '@/components/ui';
import { money, ui } from '@/theme/tokens';
import { queryClient } from '@/api/query-client';
import {
  cancelApproval,
  cancelOrder,
  confirmOrder,
  fulfillOrder,
  getOrder,
  listApprovals,
  payOrder,
  requestDiscount,
  verifyTransfer,
  type Order,
} from '@/features/orders/api';
import type { ApiError } from '@/api/client';
import { useCart } from '@/features/orders/cart';
import { clearOperationKey, operationKey } from '@/features/orders/idempotency';
import { useSessionStore } from '@/store/session';

export default function OrderScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const session = useSessionStore();
  const order = useQuery({
    queryKey: ['order', id],
    queryFn: () => getOrder(id),
    enabled: Boolean(id && session.accessToken),
  });
  const approvals = useQuery({
    queryKey: ['approvals', id],
    queryFn: () => listApprovals(id),
    enabled: Boolean(
      id && session.accessToken && order.data?.status === 'DRAFT'
    ),
  });
  const loadDraft = useCart((state) => state.loadDraft);
  const clearCart = useCart((state) => state.clear);
  const [confirmation, setConfirmation] = useState<{
    title: string;
    description: string;
    action: () => void;
  } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [cancelReason, setCancelReason] = useState('');
  const [transferReason, setTransferReason] = useState('');
  const [serialText, setSerialText] = useState<Record<string, string>>({});
  const [priceReview, setPriceReview] = useState(false);
  const [discount, setDiscount] = useState('');
  const [discountReason, setDiscountReason] = useState('');

  const run = async (
    action: (value: Order) => Promise<Order>,
    operation?: string
  ) => {
    if (!order.data) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const result = await action(order.data);
      if (operation) await clearOperationKey(operation, id);
      if (
        (result.status === 'CONFIRMED' || result.status === 'COMPLETED') &&
        useCart.getState().draftId === id
      )
        clearCart();
      queryClient.setQueryData(['order', id], result);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['orders'] }),
        queryClient.invalidateQueries({ queryKey: ['approvals', id] }),
      ]);
      setPriceReview(false);
    } catch (e) {
      setError(
        e instanceof Error ? e.message : 'Không thực hiện được thao tác.'
      );
      if ((e as ApiError).status === 409) {
        if (operation) await clearOperationKey(operation, id);
        const apiError = e as ApiError;
        const details = apiError.details as
          { newTotalVnd?: number } | undefined;
        setNotice(
          details?.newTotalVnd !== undefined
            ? `Giá mới: ${new Intl.NumberFormat('vi-VN').format(details.newTotalVnd)} đ. Tải lại đơn trước khi xác nhận.`
            : 'Đơn đã thay đổi hoặc hết hàng. Hãy tải lại trước khi tiếp tục.'
        );
        setPriceReview(apiError.code === 'PRICE_CHANGED');
        await order.refetch();
      } else if (operation) {
        setNotice(
          'Nếu vừa mất mạng, hãy tải lại đơn để kiểm tra kết quả trước khi thử lại.'
        );
      }
    } finally {
      setBusy(false);
    }
  };

  const confirm = () =>
    void run(
      async (value) =>
        confirmOrder(
          value.id,
          value.version,
          await operationKey('confirm', id),
          value.totalVnd
        ),
      'confirm'
    );
  const payment = (method: 'CASH' | 'BANK_TRANSFER') =>
    void run(
      async (value) =>
        payOrder(
          value.id,
          value.version,
          method,
          await operationKey(`payment-${method}`, id)
        ),
      `payment-${method}`
    );
  const verify = (approved: boolean) =>
    void run(
      async (value) =>
        verifyTransfer(
          value.id,
          value.version,
          approved,
          transferReason.trim(),
          await operationKey(`verify-${approved}`, id)
        ),
      `verify-${approved}`
    );
  const fulfill = () =>
    void run(async (value) => {
      const lines = value.items
        .filter((item) => item.serialTracked)
        .map((item) => ({
          skuId: item.skuId,
          serials: (serialText[item.skuId] ?? '')
            .split(/[\n,]+/)
            .map((serial) => serial.trim())
            .filter(Boolean),
        }));
      if (
        lines.some(
          (line) =>
            line.serials.length !==
            value.items.find((item) => item.skuId === line.skuId)?.quantity
        )
      ) {
        throw new Error('Nhập đủ serial cho từng SKU cần theo dõi.');
      }
      const all = lines.flatMap((line) => line.serials);
      if (
        new Set(all.map((serial) => serial.toUpperCase())).size !== all.length
      )
        throw new Error('Serial bị trùng trong đơn.');
      return fulfillOrder(
        value.id,
        value.version,
        lines,
        await operationKey('fulfill', id)
      );
    }, 'fulfill');
  const askDiscount = async () => {
    if (
      !order.data ||
      !Number.isSafeInteger(Number(discount)) ||
      Number(discount) <= 0 ||
      discountReason.trim().length < 3
    ) {
      setError('Nhập số tiền giảm hợp lệ và lý do ít nhất 3 ký tự.');
      return;
    }
    setBusy(true);
    setError('');
    try {
      await requestDiscount(
        id,
        order.data.version,
        Number(discount),
        discountReason.trim()
      );
      await approvals.refetch();
      await order.refetch();
      setNotice('Đã gửi yêu cầu đến quản lý.');
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không gửi được yêu cầu.');
    } finally {
      setBusy(false);
    }
  };

  const withdraw = async (approvalId: string) => {
    setBusy(true);
    setError('');
    try {
      await cancelApproval(id, approvalId);
      await approvals.refetch();
      await order.refetch();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không rút được yêu cầu.');
    } finally {
      setBusy(false);
    }
  };
  if (!session.hydrated) return null;
  if (!session.accessToken) return <Redirect href="/login" />;
  const value = order.data;
  const ask = (title: string, description: string, action: () => void) =>
    setConfirmation({ title, description, action });
  return (
    <Screen>
      <Header
        title={value ? `Đơn #${value.code}` : 'Chi tiết đơn hàng'}
        back
        subtitle="Kiểm tra thông tin và thực hiện bước tiếp theo."
      />
      {order.isLoading ? (
        <Loading />
      ) : order.isError ? (
        <Empty
          title="Chưa tải được đơn hàng"
          description={order.error.message}
          action="Thử lại"
          onAction={() => void order.refetch()}
        />
      ) : value ? (
        <>
          <View style={ui.card}>
            <View style={ui.between}>
              <Badge value={value.status} />
              <Badge value={value.paymentStatus} />
            </View>
            <View style={ui.row}>
              <Icon name="person-circle-outline" />
              <Text style={ui.heading}>{value.customerName ?? 'Khách lẻ'}</Text>
            </View>
            <View style={ui.divider} />
            {value.items.map((item) => (
              <View key={item.skuId} style={{ gap: 6, paddingVertical: 8 }}>
                <Text style={ui.label}>{item.productName}</Text>
                <Text style={ui.muted}>{item.skuName}</Text>
                <View style={ui.between}>
                  <Text style={ui.muted}>
                    {item.quantity} × {money(item.unitPriceVnd)}
                  </Text>
                  <Text style={ui.label}>{money(item.lineTotalVnd)}</Text>
                </View>
              </View>
            ))}
            <View style={ui.divider} />
            <View style={ui.between}>
              <Text style={ui.muted}>Tạm tính</Text>
              <Text style={ui.body}>{money(value.subtotalVnd)}</Text>
            </View>
            {value.discountVnd > 0 ? (
              <View style={ui.between}>
                <Text style={ui.muted}>Giảm giá đã duyệt</Text>
                <Text style={ui.body}>−{money(value.discountVnd)}</Text>
              </View>
            ) : null}
            <View style={ui.between}>
              <Text style={ui.heading}>Tổng thanh toán</Text>
              <Text style={ui.price}>{money(value.totalVnd)}</Text>
            </View>
          </View>
          {notice ? <Notice kind="info" text={notice} /> : null}
          {error ? <Notice text={error} /> : null}
          <Button
            label="Cập nhật trạng thái đơn"
            variant="ghost"
            icon="refresh-outline"
            busy={order.isRefetching}
            disabled={busy}
            onPress={() => void order.refetch()}
          />
          {value.status === 'DRAFT' ? (
            <>
              <View style={ui.card}>
                <Text style={ui.heading}>1. Kiểm tra & xác nhận</Text>
                <Text style={ui.muted}>
                  Đơn nháp chưa giữ hàng. Giá và tồn kho sẽ được kiểm tra lại
                  khi xác nhận.
                </Text>
                <Button
                  label={
                    priceReview
                      ? 'Xác nhận lại tổng tiền hiện tại'
                      : 'Xác nhận đơn và giữ hàng'
                  }
                  busy={busy}
                  icon="checkmark-circle-outline"
                  onPress={() =>
                    ask(
                      'Xác nhận đơn hàng?',
                      `Giữ hàng cho đơn ${value.code}, tổng ${money(value.totalVnd)}.`,
                      confirm
                    )
                  }
                />
                <Button
                  label="Chỉnh sửa đơn nháp"
                  variant="secondary"
                  disabled={busy}
                  icon="create-outline"
                  onPress={() => {
                    loadDraft(value);
                    router.push('/cart');
                  }}
                />
              </View>
              <View style={ui.card}>
                <Text style={ui.heading}>Yêu cầu giảm giá</Text>
                <Text style={ui.muted}>
                  Quản lý duyệt mức giảm tối đa 30% trước khi xác nhận đơn.
                </Text>
                <Field
                  label="Số tiền muốn giảm (VND)"
                  keyboardType="number-pad"
                  placeholder="Ví dụ: 200000"
                  value={discount}
                  onChangeText={setDiscount}
                  editable={!busy}
                />
                <Field
                  label="Lý do giảm giá"
                  placeholder="Nhập lý do gửi quản lý"
                  value={discountReason}
                  onChangeText={setDiscountReason}
                  editable={!busy}
                />
                <Button
                  label="Gửi quản lý duyệt"
                  variant="secondary"
                  busy={busy}
                  onPress={() => void askDiscount()}
                />
                {approvals.isError ? (
                  <Notice text={approvals.error.message} />
                ) : (
                  approvals.data?.map((approval) => (
                    <View
                      key={approval.id}
                      style={{ gap: 8, paddingVertical: 8 }}
                    >
                      <View style={ui.between}>
                        <Badge value={approval.status} />
                        <Text style={ui.label}>
                          {money(approval.discountVnd)}
                        </Text>
                      </View>
                      {approval.reviewNote ? (
                        <Text style={ui.body}>{approval.reviewNote}</Text>
                      ) : null}
                      {['PENDING', 'APPROVED'].includes(approval.status) ? (
                        <Button
                          label="Rút yêu cầu giảm giá"
                          variant="ghost"
                          disabled={busy}
                          onPress={() =>
                            ask(
                              'Rút yêu cầu giảm giá?',
                              'Yêu cầu này sẽ không còn được áp dụng cho đơn hàng.',
                              () => {
                                void withdraw(approval.id);
                              }
                            )
                          }
                        />
                      ) : null}
                    </View>
                  ))
                )}
              </View>
            </>
          ) : null}
          {value.status === 'COMPLETED' ? (
            <>
              <Notice
                kind="success"
                text="Đơn hàng đã hoàn tất bàn giao. Phiếu bán hàng lưu cấu hình và bảo hành tại thời điểm bán."
              />
              <Button
                label="Xem phiếu bán hàng"
                icon="receipt-outline"
                onPress={() =>
                  router.push({ pathname: '/receipt/[id]', params: { id } })
                }
              />
            </>
          ) : null}
          {value.status === 'CONFIRMED' && value.paymentStatus === 'UNPAID' ? (
            <View style={ui.card}>
              <Text style={ui.heading}>2. Ghi nhận thanh toán</Text>
              <Text style={ui.muted}>
                Chỉ xác nhận tiền mặt sau khi nhận đủ tiền. Chuyển khoản cần
                kiểm tra giao dịch vào tài khoản.
              </Text>
              <Button
                label="Đã nhận đủ tiền mặt"
                busy={busy}
                icon="cash-outline"
                onPress={() =>
                  ask(
                    'Đã nhận đủ tiền mặt?',
                    `Xác nhận đã nhận ${money(value.totalVnd)} cho đơn ${value.code}.`,
                    () => payment('CASH')
                  )
                }
              />
              <Button
                label="Ghi nhận chuyển khoản"
                variant="secondary"
                disabled={busy}
                icon="swap-horizontal-outline"
                onPress={() =>
                  ask(
                    'Ghi nhận chuyển khoản?',
                    'Đơn sẽ chuyển sang chờ xác minh tiền vào tài khoản.',
                    () => payment('BANK_TRANSFER')
                  )
                }
              />
            </View>
          ) : null}
          {value.status === 'CONFIRMED' &&
          value.paymentStatus === 'PENDING_VERIFICATION' ? (
            <View style={ui.card}>
              <Text style={ui.heading}>2. Xác minh chuyển khoản</Text>
              <Notice
                kind="info"
                text="Kiểm tra tiền thực nhận trong tài khoản. Ảnh chụp hay mã QR không xác nhận thanh toán."
              />
              <Field
                label="Ghi chú xác minh / lý do từ chối"
                value={transferReason}
                onChangeText={setTransferReason}
                editable={!busy}
              />
              <Button
                label="Xác nhận đã nhận đủ tiền"
                busy={busy}
                onPress={() =>
                  ask(
                    'Xác nhận tiền đã vào tài khoản?',
                    `Đánh dấu đã thanh toán đủ ${money(value.totalVnd)}.`,
                    () => verify(true)
                  )
                }
              />
              <Button
                label="Từ chối xác minh"
                variant="danger"
                disabled={busy || !transferReason.trim()}
                onPress={() =>
                  ask(
                    'Từ chối giao dịch chuyển khoản?',
                    transferReason.trim(),
                    () => verify(false)
                  )
                }
              />
            </View>
          ) : null}
          {value.status === 'CONFIRMED' && value.paymentStatus === 'PAID' ? (
            <View style={ui.card}>
              <Text style={ui.heading}>3. Bàn giao sản phẩm</Text>
              <Text style={ui.muted}>
                Đối chiếu sản phẩm và nhập đủ serial trước khi bàn giao.
              </Text>
              {value.items
                .filter((item) => item.serialTracked)
                .map((item) => (
                  <Field
                    key={item.skuId}
                    label={`${item.skuCode} · ${item.quantity} serial`}
                    placeholder="Mỗi dòng một mã serial"
                    multiline
                    value={serialText[item.skuId] ?? ''}
                    onChangeText={(text) =>
                      setSerialText((current) => ({
                        ...current,
                        [item.skuId]: text,
                      }))
                    }
                    editable={!busy}
                  />
                ))}
              <Button
                label="Hoàn tất bàn giao"
                icon="checkmark-done-outline"
                busy={busy}
                onPress={() =>
                  ask(
                    'Bàn giao toàn bộ đơn hàng?',
                    'Xác nhận khách đã nhận đủ sản phẩm và số serial đã được đối chiếu.',
                    fulfill
                  )
                }
              />
            </View>
          ) : null}
          {value.status === 'DRAFT' ||
          (value.status === 'CONFIRMED' && value.paymentStatus === 'UNPAID') ? (
            <View style={ui.card}>
              <Text style={ui.heading}>Hủy đơn hàng</Text>
              <Field
                label="Lý do hủy"
                placeholder="Nhập lý do bắt buộc"
                value={cancelReason}
                onChangeText={setCancelReason}
                editable={!busy}
              />
              <Button
                label="Hủy đơn chưa thanh toán"
                variant="danger"
                disabled={busy || !cancelReason.trim()}
                onPress={() =>
                  ask(
                    'Hủy đơn hàng này?',
                    'Đơn sẽ được hủy và hàng đã giữ sẽ được giải phóng.',
                    () =>
                      void run(async (current) => {
                        const result = await cancelOrder(
                          current.id,
                          current.version,
                          cancelReason.trim()
                        );
                        if (useCart.getState().draftId === id) clearCart();
                        return result;
                      })
                  )
                }
              />
            </View>
          ) : null}
        </>
      ) : null}
      <ConfirmDialog
        visible={Boolean(confirmation)}
        title={confirmation?.title ?? ''}
        description={confirmation?.description ?? ''}
        confirmLabel="Xác nhận"
        onClose={() => setConfirmation(null)}
        onConfirm={() => confirmation?.action()}
      />
    </Screen>
  );
}
