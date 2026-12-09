import { View, Text, StyleSheet } from 'react-native';
import { colores } from '../constants/theme';

// Gráfica de barras hecha con Views. Si se manda "valores2" dibuja dos barras por grupo.
export default function BarrasGrafica({ etiquetas = [], valores = [], valores2 = null, color = colores.claro, color2 = '#6b6b6b', coloresBarras = null, alto = 140 }) {
  if (valores.length === 0) {
    return <Text style={[styles.etiqueta, { textAlign: 'center', marginVertical: 30 }]}>Sin datos todavía</Text>;
  }
  const maximo = Math.max(1, ...valores, ...(valores2 || []));
  const delgada = valores.length > 8;

  return (
    <View style={[styles.grafica, { height: alto }]}>
      {valores.map((v, i) => (
        <View key={i} style={styles.grupo}>
          <View style={styles.barras}>
            {valores2 && <View style={[styles.barra, delgada && styles.delgada, { height: `${(valores2[i] / maximo) * 100}%`, backgroundColor: color2 }]} />}
            <View style={[styles.barra, delgada && styles.delgada, { height: `${(v / maximo) * 100}%`, backgroundColor: coloresBarras?.[i] || color }]} />
          </View>
          <Text style={styles.etiqueta} numberOfLines={1}>{etiquetas[i]}</Text>
        </View>
      ))}
    </View>
  );
}

const styles = StyleSheet.create({
  grafica: { flexDirection: 'row', alignItems: 'flex-end', marginTop: 14 },
  grupo: { flex: 1, height: '100%', alignItems: 'center', justifyContent: 'flex-end' },
  barras: { flex: 1, flexDirection: 'row', alignItems: 'flex-end', gap: 2, width: '100%', justifyContent: 'center' },
  barra: { width: 14, minHeight: 2, borderTopLeftRadius: 4, borderTopRightRadius: 4 },
  delgada: { width: 9 },
  etiqueta: { fontSize: 10, color: colores.gris, marginTop: 6 },
});
