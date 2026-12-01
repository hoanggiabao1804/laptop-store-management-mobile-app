import { Redirect, Tabs } from 'expo-router';
import { Text } from 'react-native';
import { useSessionStore } from '@/store/session';

export default function TabsLayout() {
  const { hydrated, accessToken } = useSessionStore();
  if (hydrated && !accessToken) return <Redirect href="/login" />;
  if (!hydrated) return null;

  return (
    <Tabs screenOptions={{
      headerShown: false,
      tabBarActiveTintColor: '#2457c5',
      tabBarStyle: { height: 68, paddingTop: 7, paddingBottom: 9 },
    }}>
      <Tabs.Screen name="home" options={{ title: 'Trang chủ', tabBarIcon: () => <Text>⌂</Text> }} />
      <Tabs.Screen name="products" options={{ title: 'Sản phẩm', tabBarIcon: () => <Text>▦</Text> }} />
      <Tabs.Screen name="customers" options={{ title: 'Khách hàng', tabBarIcon: () => <Text>♙</Text> }} />
      <Tabs.Screen name="orders" options={{ title: 'Đơn hàng', tabBarIcon: () => <Text>▤</Text> }} />
      <Tabs.Screen name="profile" options={{ title: 'Cá nhân', tabBarIcon: () => <Text>●</Text> }} />
    </Tabs>
  );
}
