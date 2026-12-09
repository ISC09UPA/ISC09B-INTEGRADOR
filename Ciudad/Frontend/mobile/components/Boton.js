import { Text, TouchableOpacity, StyleSheet, ActivityIndicator } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { colores } from '../constants/theme';

// variante: 'primario' (gris claro) | 'secundario' (gris medio) | 'peligro' (borde rojo, para emergencias)
export default function Boton({ titulo, onPress, variante = 'primario', icono, cargando = false, deshabilitado = false, style }) {
  const colorTexto = variante === 'primario' ? colores.oscuro : colores.texto;
  const inactivo = cargando || deshabilitado;

  return (
    <TouchableOpacity
      style={[styles.boton, styles[variante], inactivo && styles.inactivo, style]}
      onPress={onPress}
      disabled={inactivo}
      accessibilityRole="button"
    >
      {cargando ? (
        <ActivityIndicator color={colorTexto} />
      ) : (
        <>
          {icono && <Ionicons name={icono} size={18} color={variante === 'peligro' ? colores.rojo : colorTexto} />}
          <Text style={[styles.texto, { color: colorTexto }]}>{titulo}</Text>
        </>
      )}
    </TouchableOpacity>
  );
}

const styles = StyleSheet.create({
  boton: {
    minHeight: 46,
    borderRadius: 12,
    paddingHorizontal: 16,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    gap: 8,
  },
  primario: { backgroundColor: colores.claro },
  secundario: { backgroundColor: colores.tarjeta2 },
  peligro: { backgroundColor: colores.tarjeta2, borderWidth: 1, borderColor: colores.rojo },
  inactivo: { opacity: 0.5 },
  texto: { fontWeight: '700', fontSize: 14 },
});
