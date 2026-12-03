import { Redirect, Tabs } from 'expo-router';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { useSessionStore } from '@/store/session';
import { Icon, type IconName } from '@/components/ui';
import { colors } from '@/theme/tokens';
const tabs: {
  name: string;
  title: string;
  icon: IconName;
  active: IconName;
}[] = [
  { name: 'home', title: 'Trang chủ', icon: 'home-outline', active: 'home' },
  {
    name: 'products',
    title: 'Sản phẩm',
    icon: 'laptop-outline',
    active: 'laptop',
  },
  {
    name: 'customers',
    title: 'Khách hàng',
    icon: 'people-outline',
    active: 'people',
  },
  {
    name: 'orders',
    title: 'Đơn hàng',
    icon: 'receipt-outline',
    active: 'receipt',
  },
  {
    name: 'profile',
    title: 'Cá nhân',
    icon: 'person-circle-outline',
    active: 'person-circle',
  },
];
export default function TabsLayout() {
  const { hydrated, accessToken } = useSessionStore();
  const insets = useSafeAreaInsets();
  if (hydrated && !accessToken) return <Redirect href="/login" />;
  if (!hydrated) return null;
  return (
    <Tabs
      screenOptions={{
        headerShown: false,
        tabBarActiveTintColor: colors.primary,
        tabBarInactiveTintColor: colors.muted,
        tabBarHideOnKeyboard: true,
        tabBarLabelStyle: { fontSize: 11, fontWeight: '600' },
        tabBarStyle: {
          backgroundColor: colors.surface,
          borderTopColor: colors.border,
          height: 64 + insets.bottom,
          paddingTop: 6,
          paddingBottom: Math.max(insets.bottom, 8),
        },
      }}
    >
      {tabs.map((tab) => (
        <Tabs.Screen
          key={tab.name}
          name={tab.name}
          options={{
            title: tab.title,
            tabBarIcon: ({ focused }) => (
              <Icon
                name={focused ? tab.active : tab.icon}
                color={focused ? colors.primary : colors.muted}
                size={23}
              />
            ),
          }}
        />
      ))}
    </Tabs>
  );
}
