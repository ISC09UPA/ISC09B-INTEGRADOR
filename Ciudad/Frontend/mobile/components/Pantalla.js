import { ScrollView, Text, RefreshControl, StyleSheet } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { colores } from '../constants/theme';

// Contenedor de todas las pantallas: respeta el notch, hace scroll,
// permite jalar para refrescar y muestra el error de la API arriba.
export default function Pantalla({ children, error = '', onRefrescar }) {
  return (
    <SafeAreaView style={styles.pantalla} edges={['top']}>
      <ScrollView
        contentContainerStyle={styles.contenedor}
        keyboardShouldPersistTaps="handled"
        refreshControl={onRefrescar ? <RefreshControl refreshing={false} onRefresh={onRefrescar} tintColor={colores.claro} /> : undefined}
      >
        {error !== '' && <Text style={styles.error}>{error}</Text>}
        {children}
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  pantalla: { flex: 1, backgroundColor: colores.fondo },
  contenedor: { padding: 18, paddingBottom: 32 },
  error: {
    color: colores.texto,
    backgroundColor: colores.tarjeta2,
    borderLeftWidth: 3,
    borderLeftColor: colores.rojo,
    borderRadius: 8,
    padding: 12,
    marginBottom: 12,
    fontSize: 13,
  },
});
