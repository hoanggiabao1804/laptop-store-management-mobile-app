import { StyleSheet } from 'react-native';

// Light surfaces for staff working at the counter. Keep color decisions here.
export const colors = {
  background: '#F4F6F5',
  surface: '#FFFFFF',
  ink: '#172D32',
  muted: '#52676C',
  primary: '#086B62',
  primarySoft: '#E4F2EE',
  dark: '#153D3B',
  onDark: '#C9E3DD',
  border: '#DCE4E1',
  inputBorder: '#7D918C',
  danger: '#AD302E',
  dangerSoft: '#FFF0EE',
  warning: '#825011',
  warningSoft: '#FFF3DD',
  success: '#226644',
  successSoft: '#E9F4EC',
  overlay: '#172D3280',
  transparent: 'transparent',
} as const;
export const ui = StyleSheet.create({
  screen: { flex: 1, backgroundColor: colors.background },
  content: {
    padding: 20,
    paddingBottom: 32,
    gap: 20,
    width: '100%',
    maxWidth: 900,
    alignSelf: 'center',
  },
  title: {
    fontSize: 28,
    fontWeight: '800',
    letterSpacing: -0.7,
    color: colors.ink,
  },
  heading: { fontSize: 18, fontWeight: '700', color: colors.ink },
  body: { fontSize: 15, lineHeight: 23, color: colors.ink },
  muted: { fontSize: 14, lineHeight: 21, color: colors.muted },
  label: { fontSize: 14, fontWeight: '600', color: colors.ink },
  card: {
    padding: 20,
    borderRadius: 18,
    backgroundColor: colors.surface,
    gap: 12,
  },
  row: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  between: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: 12,
    flexWrap: 'wrap',
  },
  divider: { borderBottomWidth: 1, borderColor: colors.border },
  price: {
    fontSize: 20,
    fontWeight: '800',
    color: colors.primary,
    fontVariant: ['tabular-nums'],
  },
});
const currency = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});
export const money = (value: number) => currency.format(value);
export const statusLabel: Record<string, string> = {
  DRAFT: 'Đơn nháp',
  CONFIRMED: 'Đã xác nhận',
  COMPLETED: 'Hoàn tất',
  CANCELLED: 'Đã hủy',
  UNPAID: 'Chưa thanh toán',
  PENDING_VERIFICATION: 'Chờ xác minh',
  PAID: 'Đã thanh toán',
  PENDING: 'Chờ duyệt',
  APPROVED: 'Đã duyệt',
  REJECTED: 'Từ chối',
  APPLIED: 'Đã áp dụng',
  INVALIDATED: 'Hết hiệu lực',
  STAFF: 'Nhân viên bán hàng',
  MANAGER: 'Quản lý cửa hàng',
  ADMIN: 'Quản trị viên',
};
