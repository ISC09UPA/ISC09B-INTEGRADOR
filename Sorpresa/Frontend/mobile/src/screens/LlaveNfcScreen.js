import { useCallback, useEffect, useState } from 'react';
import { AppState, Button, Linking, Platform, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

let HceKey = null;

if (Platform.OS === 'android') {
  try {
    HceKey = require('../../modules/hce-key').default;
  } catch {
    HceKey = null;
  }
}

const C = {
  tinta: '#16302f', gris: '#5f7776', fondo: '#f4f8f8', linea: '#d5e0e0',
  verde: '#0f766e', verdeClaro: '#d9f0ec',
  ok: '#15803d', okClaro: '#dcf5e3', malo: '#c2321f', maloClaro: '#fbe3df',
};

export default function AccesoSensorScreen({ tag }) {
  const [sensorActivo, setSensorActivo] = useState(null);
  const [error, setError] = useState('');
  const soportado = HceKey !== null;

  const revisarSensor = useCallback(() => {
    if (HceKey) setSensorActivo(HceKey.isNfcEnabled());
  }, []);

  useEffect(() => {
    if (!HceKey) return;
    if (!tag) {
      setError('Tu cuenta aún no tiene un tag de acceso asignado. Pídelo al administrador del consultorio.');
      return;
    }
    try {
      HceKey.setUser(tag);
      setError('');
    } catch {
      setError('No se pudo configurar la llave NFC en este teléfono.');
    }
    revisarSensor();
  }, [tag, revisarSensor]);

  useEffect(() => {
    const sub = AppState.addEventListener('change', (estado) => {
      if (estado === 'active') revisarSensor();
    });
    return () => sub.remove();
  }, [revisarSensor]);

  const activarSensor = () => {
    if (Platform.OS === 'android') {
      Linking.sendIntent('android.settings.NFC_SETTINGS');
    } else {
      Linking.openSettings();
    }
  };

  const activo = sensorActivo === true && !error;
  const textoEstado = !soportado
    ? 'No disponible'
    : sensorActivo === null ? 'Verificando...' : activo ? 'Teléfono listo' : 'Sensor apagado';
  const colorEstado = !soportado ? C.malo : sensorActivo === null ? C.gris : activo ? C.ok : C.malo;
  const fondoEstado = !soportado ? C.maloClaro : sensorActivo === null ? C.linea : activo ? C.okClaro : C.maloClaro;

  return (
    <SafeAreaView style={styles.pantalla} edges={['left', 'right', 'bottom']}>
      <ScrollView contentContainerStyle={styles.contenido}>
        <Text style={styles.etiqueta}>Consultorio Inteligente</Text>
        <Text style={styles.titulo}>Acceso automático</Text>

        <View style={[styles.tarjeta, { alignItems: 'center', paddingVertical: 24 }]}>
          <View style={[styles.circulo, { backgroundColor: fondoEstado, borderColor: colorEstado }]}>
            <Text style={[styles.textoCirculo, { color: colorEstado }]}>Sensor</Text>
          </View>
          <Text style={[styles.estado, { color: colorEstado, backgroundColor: fondoEstado }]}>
            {textoEstado}
          </Text>

          {!soportado ? (
            <Text style={styles.centrado}>
              Este teléfono no admite la llave NFC (se requiere Android con NFC).
            </Text>
          ) : activo ? (
            <Text style={styles.centrado}>Acerca tu teléfono (con la pantalla encendida) al sensor de la puerta para entrar.</Text>
          ) : (
            <>
              <Text style={styles.centrado}>Habilita el sensor de tu teléfono para que la puerta pueda registrar tu llegada.</Text>
              <View style={styles.boton}>
                <Button title="Habilitar sensor" color={C.verde} onPress={activarSensor} />
              </View>
              <View style={[styles.boton, styles.botonClaro]}>
                <Button title="Ya lo habilité, verificar" color={C.gris} onPress={revisarSensor} />
              </View>
            </>
          )}
        </View>

        {!!error && (
          <View style={[styles.tarjeta, { borderColor: C.malo }]}>
            <Text style={{ color: C.malo }}>{error}</Text>
          </View>
        )}
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  pantalla: { flex: 1, backgroundColor: C.fondo },
  contenido: { padding: 16, gap: 12 },
  titulo: { fontSize: 26, fontWeight: '700', color: C.tinta },
  subtitulo: { fontSize: 16, fontWeight: '700', color: C.tinta },
  etiqueta: { fontSize: 13, color: C.gris },
  centrado: { textAlign: 'center', color: C.tinta, fontSize: 15 },
  tarjeta: { backgroundColor: '#fff', borderWidth: 1, borderColor: C.linea, borderRadius: 12, padding: 14, gap: 10 },
  circulo: { width: 100, height: 100, borderRadius: 50, borderWidth: 4, alignItems: 'center', justifyContent: 'center' },
  textoCirculo: { fontSize: 22, fontWeight: '800' },
  estado: { fontWeight: '700', paddingHorizontal: 14, paddingVertical: 4, borderRadius: 99, overflow: 'hidden' },
  boton: { borderRadius: 10, alignSelf: 'stretch', borderWidth: 1, borderColor: C.verde, overflow: 'hidden' },
  botonClaro: { borderColor: C.gris },
});