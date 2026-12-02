import { useQuery } from '@tanstack/react-query';
import { Redirect, router, useLocalSearchParams } from 'expo-router';
import { useState } from 'react';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { queryClient } from '@/api/query-client';
import { cancelApproval, cancelOrder, confirmOrder, fulfillOrder, getOrder, listApprovals, payOrder, requestDiscount, verifyTransfer, type Order } from '@/features/orders/api';
import type { ApiError } from '@/api/client';
import { useCart } from '@/features/orders/cart';
import { clearOperationKey, operationKey } from '@/features/orders/idempotency';
import { useSessionStore } from '@/store/session';

export default function OrderScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const session = useSessionStore();
  const order = useQuery({ queryKey: ['order', id], queryFn: () => getOrder(id), enabled: Boolean(id && session.accessToken) });
  const approvals = useQuery({ queryKey: ['approvals', id], queryFn: () => listApprovals(id), enabled: Boolean(id && session.accessToken && order.data?.status === 'DRAFT') });
  const loadDraft = useCart((state) => state.loadDraft);
  const clearCart = useCart((state) => state.clear);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [cancelReason, setCancelReason] = useState('');
  const [transferReason, setTransferReason] = useState('');
  const [serialText, setSerialText] = useState<Record<string, string>>({});
  const [priceReview, setPriceReview] = useState(false);
  const [discount, setDiscount] = useState('');
  const [discountReason, setDiscountReason] = useState('');

  const run = async (action: (value: Order) => Promise<Order>, operation?: string) => {
    if (!order.data) return;
    setBusy(true); setError(''); setNotice('');
    try {
      const result = await action(order.data);
      if (operation) await clearOperationKey(operation, id);
      if ((result.status === 'CONFIRMED' || result.status === 'COMPLETED') && useCart.getState().draftId === id) clearCart();
      queryClient.setQueryData(['order', id], result);
      await Promise.all([queryClient.invalidateQueries({ queryKey: ['orders'] }), queryClient.invalidateQueries({ queryKey: ['approvals', id] })]);
      setPriceReview(false);
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không thực hiện được thao tác.');
      if ((e as ApiError).status === 409) {
        if (operation) await clearOperationKey(operation, id);
        const apiError = e as ApiError;
        const details = apiError.details as { newTotalVnd?: number } | undefined;
        setNotice(details?.newTotalVnd !== undefined ? `Giá mới: ${new Intl.NumberFormat('vi-VN').format(details.newTotalVnd)} đ. Tải lại đơn trước khi xác nhận.` : 'Đơn đã thay đổi hoặc hết hàng. Hãy tải lại trước khi tiếp tục.');
        setPriceReview(apiError.code === 'PRICE_CHANGED');
        await order.refetch();
      } else if (operation) {
        setNotice('Nếu vừa mất mạng, hãy tải lại đơn để kiểm tra kết quả trước khi thử lại.');
      }
    } finally { setBusy(false); }
  };

  const confirm = () => void run(async (value) => confirmOrder(value.id, value.version, await operationKey('confirm', id), value.totalVnd), 'confirm');
  const payment = (method: 'CASH' | 'BANK_TRANSFER') => void run(async (value) => payOrder(value.id, value.version, method, await operationKey(`payment-${method}`, id)), `payment-${method}`);
  const verify = (approved: boolean) => void run(async (value) => verifyTransfer(value.id, value.version, approved, transferReason.trim(), await operationKey(`verify-${approved}`, id)), `verify-${approved}`);
  const fulfill = () => void run(async (value) => {
    const lines = value.items.filter((item) => item.serialTracked).map((item) => ({
      skuId: item.skuId, serials: (serialText[item.skuId] ?? '').split(/[\n,]+/).map((serial) => serial.trim()).filter(Boolean),
    }));
    if (lines.some((line) => line.serials.length !== value.items.find((item) => item.skuId === line.skuId)?.quantity)) {
      throw new Error('Nhập đủ serial cho từng SKU cần theo dõi.');
    }
    const all = lines.flatMap((line) => line.serials);
    if (new Set(all).size !== all.length) throw new Error('Serial bị trùng trong đơn.');
    return fulfillOrder(value.id, value.version, lines, await operationKey('fulfill', id));
  }, 'fulfill');
  const askDiscount = async () => {
    if (!order.data || !Number.isSafeInteger(Number(discount)) || Number(discount) <= 0 || discountReason.trim().length < 3) { setError('Nhập số tiền giảm hợp lệ và lý do ít nhất 3 ký tự.'); return; }
    setBusy(true); setError('');
    try { await requestDiscount(id, order.data.version, Number(discount), discountReason.trim()); await approvals.refetch(); await order.refetch(); setNotice('Đã gửi yêu cầu đến quản lý.'); }
    catch (e) { setError(e instanceof Error ? e.message : 'Không gửi được yêu cầu.'); }
    finally { setBusy(false); }
  };

  if (!session.hydrated) return null;
  if (!session.accessToken) return <Redirect href="/login" />;
  return <SafeAreaView style={styles.screen}><ScrollView contentContainerStyle={styles.content}>
    <Pressable onPress={() => router.back()}><Text style={styles.link}>← Quay lại</Text></Pressable>
    <Text style={styles.title}>Chi tiết đơn</Text>
    {order.isLoading ? <ActivityIndicator /> : order.isError ? <View><Text style={styles.error}>{order.error.message}</Text><Pressable onPress={() => void order.refetch()}><Text style={styles.link}>Thử lại</Text></Pressable></View> : order.data ? <>
      <View style={styles.card}><Text style={styles.name}>#{order.data.code}</Text><Text>{order.data.status} · {order.data.paymentStatus}</Text><Text>{order.data.customerName ?? 'Khách lẻ'}</Text>
        {order.data.items.map((item) => <Text key={item.skuId}>{item.productName} · {item.skuCode} × {item.quantity} · {new Intl.NumberFormat('vi-VN').format(item.unitPriceVnd)} đ</Text>)}
        {order.data.discountVnd > 0 ? <Text>Giảm giá đã duyệt: {new Intl.NumberFormat('vi-VN').format(order.data.discountVnd)} đ</Text> : null}
        <Text style={styles.name}>Tổng do máy chủ tính: {new Intl.NumberFormat('vi-VN').format(order.data.totalVnd)} đ</Text>
      </View>
      {notice ? <Text style={styles.notice}>{notice}</Text> : null}{error ? <Text style={styles.error}>{error}</Text> : null}
      <Pressable onPress={() => void order.refetch()}><Text style={styles.link}>Tải lại trạng thái đơn</Text></Pressable>
      {order.data.status === 'DRAFT' ? <>
        <Pressable style={styles.button} onPress={() => { loadDraft(order.data!); router.push('/cart'); }}><Text style={styles.buttonText}>Mở lại nháp để sửa</Text></Pressable>
        <Text>Nháp chưa giữ hàng và giá có thể thay đổi. Kiểm tra tổng tiền trước khi xác nhận.</Text>
        <Pressable style={styles.button} disabled={busy} onPress={confirm}><Text style={styles.buttonText}>{priceReview ? 'Xác nhận lại tổng tiền hiện tại' : 'Xác nhận đơn và giữ hàng'}</Text></Pressable>
        <View style={styles.card}><Text style={styles.name}>Yêu cầu giảm giá (tối đa 30%)</Text>
          <TextInput style={styles.input} keyboardType="number-pad" placeholder="Số tiền giảm VND" value={discount} onChangeText={setDiscount} />
          <TextInput style={styles.input} placeholder="Lý do" value={discountReason} onChangeText={setDiscountReason} />
          <Pressable style={styles.button} disabled={busy} onPress={() => void askDiscount()}><Text style={styles.buttonText}>Gửi yêu cầu duyệt</Text></Pressable>
          {approvals.isError ? <Text style={styles.error}>{approvals.error.message}</Text> : approvals.data?.map((approval) => <View key={approval.id}>
            <Text>{approval.status}: {new Intl.NumberFormat('vi-VN').format(approval.discountVnd)} đ</Text>
            {approval.reviewNote ? <Text>{approval.reviewNote}</Text> : null}
            {(approval.status === 'PENDING' || approval.status === 'APPROVED') ? <Pressable onPress={() => void cancelApproval(id, approval.id).then(() => approvals.refetch()).catch((e: Error) => setError(e.message))}><Text style={styles.link}>Rút yêu cầu</Text></Pressable> : null}
          </View>)}
        </View>
      </> : null}
      {order.data.status === 'COMPLETED' ? <Pressable style={styles.button} onPress={() => router.push({ pathname: '/receipt/[id]', params: { id } })}><Text style={styles.buttonText}>Xem phiếu bán hàng</Text></Pressable> : null}
      {order.data.status === 'CONFIRMED' && order.data.paymentStatus === 'UNPAID' ? <View style={styles.card}>
        <Text style={styles.name}>Thanh toán đủ một lần</Text><Text>Chỉ xác nhận sau khi đã kiểm tra tiền thực nhận. Chuyển khoản cần xác minh thủ công; QR/ảnh không tự đánh dấu đã trả.</Text>
        <Pressable style={styles.button} disabled={busy} onPress={() => payment('CASH')}><Text style={styles.buttonText}>Xác nhận đã nhận tiền mặt</Text></Pressable>
        <Pressable style={styles.button} disabled={busy} onPress={() => payment('BANK_TRANSFER')}><Text style={styles.buttonText}>Ghi nhận chuyển khoản</Text></Pressable>
      </View> : null}
      {order.data.status === 'CONFIRMED' && order.data.paymentStatus === 'PENDING_VERIFICATION' ? <View style={styles.card}>
        <Text style={styles.name}>Xác minh chuyển khoản thủ công</Text>
        <Text>Chỉ xác nhận sau khi kiểm tra tiền vào tài khoản. Máy chủ ghi người và thời gian xác minh.</Text>
        <TextInput style={styles.input} placeholder="Ghi chú hoặc lý do từ chối" value={transferReason} onChangeText={setTransferReason} />
        <Pressable style={styles.button} disabled={busy} onPress={() => verify(true)}><Text style={styles.buttonText}>Đã nhận đủ tiền</Text></Pressable>
        <Pressable disabled={busy || !transferReason.trim()} onPress={() => verify(false)}><Text style={styles.error}>Từ chối xác minh</Text></Pressable>
      </View> : null}
      {order.data.status === 'CONFIRMED' && order.data.paymentStatus === 'PAID' ? <View style={styles.card}>
        <Text style={styles.name}>Bàn giao đầy đủ</Text>
        {order.data.items.filter((item) => item.serialTracked).map((item) => <View key={item.skuId}>
          <Text>{item.skuCode}: nhập {item.quantity} serial, mỗi dòng một mã</Text>
          <TextInput multiline style={styles.input} value={serialText[item.skuId] ?? ''} onChangeText={(text) => setSerialText((current) => ({ ...current, [item.skuId]: text }))} />
        </View>)}
        <Pressable style={styles.button} disabled={busy} onPress={fulfill}><Text style={styles.buttonText}>Xác nhận bàn giao toàn bộ</Text></Pressable>
      </View> : null}
      {(order.data.status === 'DRAFT' || (order.data.status === 'CONFIRMED' && order.data.paymentStatus === 'UNPAID')) ? <View style={styles.card}>
        <Text style={styles.name}>Hủy đơn</Text><TextInput style={styles.input} placeholder="Lý do bắt buộc" value={cancelReason} onChangeText={setCancelReason} />
        <Pressable disabled={busy || !cancelReason.trim()} onPress={() => void run(async (value) => { const result = await cancelOrder(value.id, value.version, cancelReason.trim()); clearCart(); return result; })}><Text style={styles.error}>Hủy đơn chưa thanh toán</Text></Pressable>
      </View> : null}
      {busy ? <ActivityIndicator /> : null}
    </> : null}
  </ScrollView></SafeAreaView>;
}
const styles = StyleSheet.create({ screen: { flex: 1, backgroundColor: '#f2f5fa' }, content: { padding: 20, gap: 14 }, title: { fontSize: 28, fontWeight: '700' }, card: { padding: 16, borderRadius: 14, backgroundColor: '#fff', gap: 12 }, name: { fontWeight: '700' }, link: { color: '#2457c5', fontWeight: '700' }, button: { backgroundColor: '#2457c5', padding: 16, borderRadius: 12, alignItems: 'center' }, buttonText: { color: '#fff', fontWeight: '700' }, input: { minHeight: 48, borderWidth: 1, borderColor: '#d0d5dd', borderRadius: 10, padding: 10 }, error: { color: '#b42318' }, notice: { color: '#895800' } });
