import { Image } from 'expo-image';
import { useState } from 'react';
import { ActivityIndicator, StyleSheet, Text, View } from 'react-native';
import { Icon } from './ui';
import { colors } from '@/theme/tokens';

export function ProductImage({
  uri,
  name,
  large = false,
}: {
  uri?: string | null;
  name: string;
  large?: boolean;
}) {
  // Keyed child resets loading/error whenever the URL changes or a list row is reused.
  return <Picture key={uri ?? 'missing'} uri={uri} name={name} large={large} />;
}
function Picture({
  uri,
  name,
  large,
}: {
  uri?: string | null;
  name: string;
  large: boolean;
}) {
  const [failed, setFailed] = useState(false);
  const [loading, setLoading] = useState(Boolean(uri));
  return (
    <View style={[s.frame, large ? s.large : s.small]}>
      {!uri || failed ? (
        <View style={s.fallback}>
          <Icon
            name="laptop-outline"
            size={large ? 56 : 32}
            color={colors.muted}
          />
          <Text style={s.caption}>
            {failed ? 'Ảnh tạm thời không tải được' : 'Chưa có ảnh'}
          </Text>
        </View>
      ) : (
        <>
          <Image
            source={{ uri }}
            accessibilityLabel={name}
            style={s.image}
            contentFit="contain"
            cachePolicy="memory-disk"
            recyclingKey={uri}
            onLoad={() => setLoading(false)}
            onError={() => {
              setFailed(true);
              setLoading(false);
            }}
          />
          {loading ? (
            <ActivityIndicator
              color={colors.primary}
              style={StyleSheet.absoluteFill}
            />
          ) : null}
        </>
      )}
    </View>
  );
}
const s = StyleSheet.create({
  frame: {
    backgroundColor: colors.surface,
    borderRadius: 14,
    overflow: 'hidden',
    alignItems: 'center',
    justifyContent: 'center',
  },
  small: { width: 106, height: 106 },
  large: { width: '100%', height: 260 },
  image: { width: '100%', height: '100%' },
  fallback: { alignItems: 'center', gap: 8, padding: 8 },
  caption: { color: colors.muted, fontSize: 11, textAlign: 'center' },
});
