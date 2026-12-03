import Ionicons from '@expo/vector-icons/Ionicons';
import { router } from 'expo-router';
import { useState, type ComponentProps, type PropsWithChildren } from 'react';
import {
  ActivityIndicator,
  KeyboardAvoidingView,
  Modal,
  Platform,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  View,
  type TextInputProps,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { colors, statusLabel, ui } from '@/theme/tokens';

export type IconName = ComponentProps<typeof Ionicons>['name'];
export function Icon({
  name,
  color = colors.primary,
  size = 22,
}: {
  name: IconName;
  color?: ComponentProps<typeof Ionicons>['color'];
  size?: number;
}) {
  return (
    <Ionicons
      name={name}
      size={size}
      color={color}
      accessible={false}
      aria-hidden
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
    />
  );
}
export function Screen({
  children,
  tabs = false,
}: PropsWithChildren<{ tabs?: boolean }>) {
  return (
    <SafeAreaView
      style={ui.screen}
      edges={
        tabs ? ['top', 'left', 'right'] : ['top', 'bottom', 'left', 'right']
      }
    >
      <KeyboardAvoidingView
        style={{ flex: 1 }}
        behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      >
        <ScrollView
          keyboardShouldPersistTaps="handled"
          contentContainerStyle={ui.content}
        >
          {children}
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}
export function Header({
  title,
  subtitle,
  back = false,
  right,
}: {
  title: string;
  subtitle?: string;
  back?: boolean;
  right?: React.ReactNode;
}) {
  return (
    <View style={{ gap: 8 }}>
      {back ? (
        <View style={{ alignSelf: 'flex-start' }}>
          <Button
            label="Quay lại"
            icon="arrow-back"
            variant="ghost"
            onPress={() =>
              router.canGoBack()
                ? router.back()
                : router.replace('/(tabs)/home')
            }
          />
        </View>
      ) : null}
      <View style={ui.between}>
        <Text accessibilityRole="header" style={[ui.title, { flexShrink: 1 }]}>
          {title}
        </Text>
        {right}
      </View>
      {subtitle ? <Text style={ui.muted}>{subtitle}</Text> : null}
    </View>
  );
}
export function Button({
  label,
  onPress,
  variant = 'primary',
  icon,
  busy,
  disabled,
}: {
  label: string;
  onPress: () => void;
  variant?: 'primary' | 'secondary' | 'ghost' | 'danger';
  icon?: IconName;
  busy?: boolean;
  disabled?: boolean;
}) {
  const foreground =
    variant === 'primary'
      ? colors.surface
      : variant === 'danger'
        ? colors.danger
        : colors.primary;
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      accessibilityState={{ disabled: disabled || busy, busy }}
      disabled={disabled || busy}
      onPress={onPress}
      style={({ pressed }) => [
        s.button,
        {
          backgroundColor:
            variant === 'primary'
              ? colors.primary
              : variant === 'secondary'
                ? colors.primarySoft
                : variant === 'danger'
                  ? colors.dangerSoft
                  : colors.transparent,
          opacity: disabled || busy ? 0.5 : pressed ? 0.75 : 1,
        },
      ]}
    >
      {busy ? (
        <ActivityIndicator color={foreground} />
      ) : icon ? (
        <Icon name={icon} color={foreground} size={20} />
      ) : null}
      <Text style={[s.buttonText, { color: foreground }]}>{label}</Text>
    </Pressable>
  );
}
export function IconButton({
  icon,
  label,
  onPress,
}: {
  icon: IconName;
  label: string;
  onPress: () => void;
}) {
  return (
    <Pressable
      accessibilityLabel={label}
      accessibilityRole="button"
      onPress={onPress}
      style={({ pressed }) => [s.iconButton, { opacity: pressed ? 0.6 : 1 }]}
    >
      <Icon name={icon} />
    </Pressable>
  );
}
export function Field({
  label,
  error,
  ...props
}: TextInputProps & { label: string; error?: string }) {
  const [focused, setFocused] = useState(false);
  return (
    <View style={{ gap: 8 }}>
      <Text style={ui.label}>{label}</Text>
      <TextInput
        {...props}
        accessibilityLabel={label}
        placeholderTextColor={colors.muted}
        onFocus={(e) => {
          setFocused(true);
          props.onFocus?.(e);
        }}
        onBlur={(e) => {
          setFocused(false);
          props.onBlur?.(e);
        }}
        style={[
          s.input,
          {
            borderColor: error
              ? colors.danger
              : focused
                ? colors.primary
                : colors.inputBorder,
          },
          props.style,
        ]}
      />
      {error ? (
        <Text accessibilityLiveRegion="polite" style={{ color: colors.danger }}>
          {error}
        </Text>
      ) : null}
    </View>
  );
}
export function Notice({
  text,
  kind = 'error',
}: {
  text: string;
  kind?: 'error' | 'success' | 'info';
}) {
  return (
    <View
      accessibilityLiveRegion="polite"
      style={[
        s.notice,
        {
          backgroundColor:
            kind === 'error' ? colors.dangerSoft : colors.primarySoft,
        },
      ]}
    >
      <Icon
        name={
          kind === 'error'
            ? 'alert-circle-outline'
            : 'information-circle-outline'
        }
        color={kind === 'error' ? colors.danger : colors.primary}
      />
      <Text
        style={[
          ui.body,
          { flex: 1, color: kind === 'error' ? colors.danger : colors.primary },
        ]}
      >
        {text}
      </Text>
    </View>
  );
}
export function Empty({
  title,
  description,
  icon = 'search-outline',
  action,
  onAction,
}: {
  title: string;
  description: string;
  icon?: IconName;
  action?: string;
  onAction?: () => void;
}) {
  return (
    <View style={s.empty}>
      <View style={s.emptyIcon}>
        <Icon name={icon} size={32} />
      </View>
      <Text style={[ui.heading, { textAlign: 'center' }]}>{title}</Text>
      <Text style={[ui.muted, { textAlign: 'center' }]}>{description}</Text>
      {action && onAction ? (
        <Button label={action} variant="secondary" onPress={onAction} />
      ) : null}
    </View>
  );
}
export function Loading() {
  return (
    <View style={s.empty}>
      <ActivityIndicator size="large" color={colors.primary} />
      <Text style={ui.muted}>Đang tải dữ liệu…</Text>
    </View>
  );
}
export function Badge({ value, label }: { value: string; label?: string }) {
  const success = ['PAID', 'COMPLETED', 'APPROVED', 'IN_STOCK'].includes(value);
  const warning = ['PENDING', 'PENDING_VERIFICATION', 'LOW_STOCK'].includes(
    value
  );
  const danger = ['CANCELLED', 'REJECTED', 'OUT_OF_STOCK'].includes(value);
  return (
    <View
      style={[
        s.badge,
        {
          backgroundColor: success
            ? colors.successSoft
            : warning
              ? colors.warningSoft
              : danger
                ? colors.dangerSoft
                : colors.primarySoft,
        },
      ]}
    >
      <Text
        style={{
          fontSize: 12,
          fontWeight: '700',
          color: success
            ? colors.success
            : warning
              ? colors.warning
              : danger
                ? colors.danger
                : colors.primary,
        }}
      >
        {label ?? statusLabel[value] ?? value}
      </Text>
    </View>
  );
}
export function ConfirmDialog({
  title,
  description,
  confirmLabel,
  onConfirm,
  onClose,
  visible,
}: {
  title: string;
  description: string;
  confirmLabel: string;
  onConfirm: () => void;
  onClose: () => void;
  visible: boolean;
}) {
  return (
    <Modal
      transparent
      visible={visible}
      animationType="none"
      onRequestClose={onClose}
    >
      <SafeAreaView style={s.overlay}>
        <ScrollView contentContainerStyle={s.dialogScroll}>
          <View accessibilityViewIsModal style={s.dialog}>
            <Text accessibilityRole="header" style={ui.heading}>
              {title}
            </Text>
            <Text style={ui.body}>{description}</Text>
            <Button
              label={confirmLabel}
              onPress={() => {
                onClose();
                onConfirm();
              }}
            />
            <Button label="Quay lại" variant="secondary" onPress={onClose} />
          </View>
        </ScrollView>
      </SafeAreaView>
    </Modal>
  );
}
const s = StyleSheet.create({
  button: {
    minHeight: 50,
    borderRadius: 12,
    paddingHorizontal: 16,
    paddingVertical: 12,
    flexDirection: 'row',
    gap: 8,
    alignItems: 'center',
    justifyContent: 'center',
  },
  buttonText: {
    fontSize: 15,
    fontWeight: '700',
    textAlign: 'center',
    flexShrink: 1,
  },
  iconButton: {
    minWidth: 48,
    minHeight: 48,
    borderRadius: 14,
    backgroundColor: colors.primarySoft,
    alignItems: 'center',
    justifyContent: 'center',
  },
  input: {
    minHeight: 52,
    borderRadius: 12,
    paddingHorizontal: 14,
    paddingVertical: 12,
    borderWidth: 1,
    backgroundColor: colors.surface,
    color: colors.ink,
    fontSize: 16,
  },
  notice: {
    padding: 14,
    borderRadius: 12,
    flexDirection: 'row',
    gap: 10,
    alignItems: 'flex-start',
  },
  empty: {
    paddingVertical: 36,
    paddingHorizontal: 20,
    alignItems: 'center',
    gap: 12,
  },
  emptyIcon: {
    backgroundColor: colors.primarySoft,
    padding: 18,
    borderRadius: 24,
    marginBottom: 4,
  },
  badge: {
    alignSelf: 'flex-start',
    paddingHorizontal: 10,
    paddingVertical: 6,
    borderRadius: 7,
  },
  overlay: {
    flex: 1,
    justifyContent: 'center',
    padding: 24,
    backgroundColor: colors.overlay,
  },
  dialogScroll: { flexGrow: 1, justifyContent: 'center', paddingVertical: 24 },
  dialog: {
    width: '100%',
    maxWidth: 440,
    alignSelf: 'center',
    backgroundColor: colors.surface,
    borderRadius: 20,
    padding: 24,
    gap: 16,
  },
});
