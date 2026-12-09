import { View, Text, TouchableOpacity, StyleSheet } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { useAuth } from '../context/AuthContext';
import { confirmar } from '../utils/confirmar';
import { colores } from '../constants/theme';

// Título de la pantalla con el botón para cerrar sesión
export default function Encabezado({ titulo, subtitulo }) {
  const { cerrarSesion } = useAuth();

  return (
    <View style={styles.barra}>
      <View style={{ flex: 1 }}>
        <Text style={styles.titulo}>{titulo}</Text>
        {!!subtitulo && <Text style={styles.subtitulo} numberOfLines={1}>{subtitulo}</Text>}
      </View>
      <TouchableOpacity
        style={styles.salir}
        onPress={() => confirmar('¿Cerrar sesión?', 'Salir', () => cerrarSesion())}
        accessibilityLabel="Cerrar sesión"
      >
        <Ionicons name="log-out-outline" size={20} color={colores.gris} />
      </TouchableOpacity>
    </View>
  );
}

const styles = StyleSheet.create({
  barra: { flexDirection: 'row', alignItems: 'center', marginBottom: 16, marginTop: 4 },
  titulo: { fontSize: 24, fontWeight: '700', color: colores.texto },
  subtitulo: { fontSize: 13, color: colores.gris, marginTop: 2 },
  salir: { padding: 8, borderRadius: 10, backgroundColor: colores.tarjeta },
});
