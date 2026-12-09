import { View, StyleSheet } from 'react-native';
import { colores } from '../constants/theme';

export default function Tarjeta({ children, style }) {
  return <View style={[styles.tarjeta, style]}>{children}</View>;
}

const styles = StyleSheet.create({
  tarjeta: { backgroundColor: colores.tarjeta, borderRadius: 14, padding: 16, marginBottom: 12 },
});
