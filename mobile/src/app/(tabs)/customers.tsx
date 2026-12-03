import { useState } from 'react';
import { router } from 'expo-router';
import { Pressable, StyleSheet, Text, View } from 'react-native';
import {
  createCustomer,
  lookupCustomer,
  type Customer,
} from '@/features/customers/api';
import { useCart } from '@/features/orders/cart';
import {
  Button,
  Empty,
  Field,
  Header,
  Icon,
  Notice,
  Screen,
} from '@/components/ui';
import { colors, ui } from '@/theme/tokens';
export default function CustomersScreen() {
  const chooseCustomer = useCart((s) => s.chooseCustomer);
  const [phone, setPhone] = useState('');
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [fullName, setFullName] = useState('');
  const [creating, setCreating] = useState(false);
  const [searched, setSearched] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const lookup = async () => {
    if (!phone.trim()) {
      setError('Nhập số điện thoại để tìm khách hàng.');
      return;
    }
    setLoading(true);
    setError('');
    setMessage('');
    setCustomers([]);
    try {
      setCustomers(await lookupCustomer(phone));
      setSearched(true);
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không thể tra khách hàng.');
    } finally {
      setLoading(false);
    }
  };
  const create = async () => {
    if (!fullName.trim() || !phone.trim()) {
      setError('Nhập họ tên và số điện thoại.');
      return;
    }
    setLoading(true);
    setError('');
    setMessage('');
    try {
      const customer = await createCustomer({
        fullName: fullName.trim(),
        phone: phone.trim(),
      });
      setCustomers([customer]);
      setSearched(true);
      setCreating(false);
      setMessage('Đã tạo hồ sơ. Chọn khách hàng bên dưới để tiếp tục tạo đơn.');
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không thể tạo khách hàng.');
    } finally {
      setLoading(false);
    }
  };
  return (
    <Screen tabs>
      <Header
        title="Khách hàng"
        subtitle="Tìm hồ sơ để tư vấn và lập đơn nhanh hơn."
      />
      <View style={ui.card}>
        <View style={ui.row}>
          <Icon name="person-circle-outline" size={28} />
          <Text style={ui.heading}>
            {creating ? 'Thêm khách hàng mới' : 'Tra cứu khách hàng'}
          </Text>
        </View>
        <Field
          label="Số điện thoại"
          placeholder="Nhập số điện thoại khách hàng"
          value={phone}
          onChangeText={(value) => {
            setPhone(value);
            setCustomers([]);
            setSearched(false);
            setError('');
            setMessage('');
          }}
          keyboardType="phone-pad"
          autoComplete="tel"
          editable={!loading}
        />
        {creating ? (
          <Field
            label="Họ và tên"
            placeholder="Ví dụ: Nguyễn Minh Anh"
            value={fullName}
            onChangeText={setFullName}
            autoCapitalize="words"
            editable={!loading}
          />
        ) : null}
        <Button
          label={creating ? 'Tạo hồ sơ khách hàng' : 'Tìm khách hàng'}
          icon={creating ? 'person-add-outline' : 'search-outline'}
          busy={loading}
          onPress={() => void (creating ? create() : lookup())}
        />
        <Button
          label={creating ? 'Quay về tra cứu' : 'Thêm khách hàng mới'}
          variant="ghost"
          disabled={loading}
          onPress={() => {
            setCreating(!creating);
            setError('');
          }}
        />
      </View>
      {error ? <Notice text={error} /> : null}
      {message ? <Notice text={message} kind="success" /> : null}
      {customers.length ? (
        <>
          <Text style={ui.heading}>Kết quả tra cứu</Text>
          {customers.map((item) => (
            <Pressable
              accessibilityRole="button"
              key={item.id}
              style={({ pressed }) => [
                s.customer,
                { opacity: pressed ? 0.7 : 1 },
              ]}
              onPress={() => {
                chooseCustomer(item.id, item.fullName);
                router.push('/cart');
              }}
            >
              <View style={s.avatar}>
                <Text style={s.initial}>
                  {item.fullName.trim().split(' ').at(-1)?.charAt(0)}
                </Text>
              </View>
              <View style={{ flex: 1, gap: 4 }}>
                <Text style={ui.heading}>{item.fullName}</Text>
                <Text style={ui.muted}>{item.phone}</Text>
                <Text style={s.select}>Chọn cho đơn hàng</Text>
              </View>
              <Icon name="chevron-forward" />
            </Pressable>
          ))}
        </>
      ) : !creating && !loading && !error ? (
        <Empty
          icon="people-outline"
          title={
            searched
              ? 'Chưa có khách hàng phù hợp'
              : 'Tìm khách trước khi tạo đơn'
          }
          description={
            searched
              ? 'Kiểm tra lại số điện thoại hoặc tạo hồ sơ mới.'
              : 'Nhập số điện thoại để tìm hồ sơ đã lưu tại cửa hàng.'
          }
        />
      ) : null}
    </Screen>
  );
}
const s = StyleSheet.create({
  customer: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 14,
    padding: 20,
    backgroundColor: colors.surface,
    borderRadius: 18,
  },
  avatar: {
    width: 48,
    height: 48,
    backgroundColor: colors.primarySoft,
    borderRadius: 24,
    alignItems: 'center',
    justifyContent: 'center',
  },
  initial: { color: colors.primary, fontWeight: '800', fontSize: 20 },
  select: {
    fontSize: 13,
    color: colors.primary,
    fontWeight: '600',
    marginTop: 4,
  },
});
