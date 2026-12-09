import { Text, ActivityIndicator, StyleSheet, View } from 'react-native';
import { colores } from '../constants/theme';

// Mensaje cuando no hay datos, o indicador de carga
export default function Vacio({ texto = 'Sin datos', cargando = false }) {
  return (
    <View style={styles.caja}>
      {cargando ? <ActivityIndicator color={colores.claro} /> : <Text style={styles.texto}>{texto}</Text>}
    </View>
  );
}

const styles = StyleSheet.create({
  caja: { alignItems: 'center', paddingVertical: 28 },
  texto: { color: colores.gris, fontSize: 14, textAlign: 'center' },
});
