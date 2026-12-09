import { View, Text, TouchableOpacity, StyleSheet } from 'react-native';
import { colores } from '../constants/theme';

// Selector de opciones. opciones: [{ valor, texto }]
export default function Segmentado({ opciones, valor, onCambiar }) {
  return (
    <View style={styles.tabs}>
      {opciones.map((o) => {
        const activa = o.valor === valor;
        return (
          <TouchableOpacity key={o.valor} style={[styles.tab, activa && styles.activa]} onPress={() => onCambiar(o.valor)}>
            <Text style={[styles.texto, activa && styles.textoActivo]} numberOfLines={1}>{o.texto}</Text>
          </TouchableOpacity>
        );
      })}
    </View>
  );
}

const styles = StyleSheet.create({
  tabs: { flexDirection: 'row', backgroundColor: colores.tarjeta, borderRadius: 12, padding: 4, marginBottom: 14 },
  tab: { flex: 1, paddingVertical: 9, borderRadius: 9, alignItems: 'center' },
  activa: { backgroundColor: colores.claro },
  texto: { color: colores.gris, fontWeight: '600', fontSize: 13 },
  textoActivo: { color: colores.oscuro },
});
