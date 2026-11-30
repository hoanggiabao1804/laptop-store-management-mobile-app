import { Redirect } from 'expo-router';
import { useSessionStore } from '@/store/session';

export default function IndexScreen() {
  const { hydrated, accessToken } = useSessionStore();
  if (!hydrated) return null;
  return <Redirect href={accessToken ? '/(tabs)/home' : '/login'} />;
}
