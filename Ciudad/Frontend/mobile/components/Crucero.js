import { View, Text, StyleSheet } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { colores, colorNivel } from '../constants/theme';

const buscar = (carriles, nombre) => carriles.find((c) => c.nombre === nombre);

// Semáforo de 3 luces; solo se prende la luz actual
function Semaforo({ color, estilo }) {
  return (
    <View style={[styles.semaforo, estilo]}>
      <View style={[styles.foco, color === 'red' && { backgroundColor: colores.rojo }]} />
      <View style={[styles.foco, color === 'yellow' && { backgroundColor: colores.amarillo }]} />
      <View style={[styles.foco, color === 'green' && { backgroundColor: colores.verde }]} />
    </View>
  );
}

function Autos({ cantidad, estilo }) {
  if (cantidad == null) return null;
  return (
    <View style={[styles.autos, estilo]}>
      <Ionicons name="car" size={11} color={colores.texto} />
      <Text style={styles.autosTexto}>{cantidad}</Text>
    </View>
  );
}

// Dibujo del cruce con los carriles que manda el backend.
// Maqueta: calle 1 = Norte (baja de norte a sur) y calle 2 = Este (va de este a oeste).
// modo "admin": semáforos y autos en fila · modo "ciudadano": cada calle pintada según su tráfico.
export default function Crucero({ carriles = [], modo = 'admin', emergencia = false, peatonal = false }) {
  const norte = buscar(carriles, 'Norte');
  const sur = buscar(carriles, 'Sur');
  const este = buscar(carriles, 'Este');
  const oeste = buscar(carriles, 'Oeste');
  const tono = (c) => (c ? colorNivel[c.nivelDensidad] || colores.verde : colores.linea);

  return (
    <View style={[styles.mapa, emergencia && { borderColor: colores.rojo }]}>
      <View style={styles.calleV} />
      <View style={styles.calleH} />

      {modo === 'admin' ? (
        <>
          {norte && <Semaforo color={norte.semaforo} estilo={{ bottom: 12, left: 16 }} />}
          {norte && <Text style={[styles.numero, { bottom: 14, left: 36 }]}>1</Text>}
          {este && <Semaforo color={este.semaforo} estilo={{ top: 12, right: 16 }} />}
          {este && <Text style={[styles.numero, { top: 14, right: 36 }]}>2</Text>}
          {oeste && <Semaforo color={oeste.semaforo} estilo={{ bottom: 12, left: 16 }} />}
          {sur && <Semaforo color={sur.semaforo} estilo={{ bottom: 12, right: 16 }} />}
          <Autos cantidad={norte?.vehiculos} estilo={{ top: 24, left: '50%', marginLeft: -16 }} />
          <Autos cantidad={sur?.vehiculos} estilo={{ bottom: 24, left: '50%', marginLeft: -16 }} />
          <Autos cantidad={este?.vehiculos} estilo={{ top: '50%', marginTop: -10, right: 24 }} />
          <Autos cantidad={oeste?.vehiculos} estilo={{ top: '50%', marginTop: -10, left: 24 }} />
        </>
      ) : (
        <>
          {/* una calle de un solo sentido se pinta completa con el color de su carril */}
          <View style={[styles.lineaV, { top: 0, backgroundColor: tono(norte || sur) }]} />
          <View style={[styles.lineaV, { bottom: 0, backgroundColor: tono(sur || norte) }]} />
          <View style={[styles.lineaH, { right: 0, backgroundColor: tono(este || oeste) }]} />
          <View style={[styles.lineaH, { left: 0, backgroundColor: tono(oeste || este) }]} />
        </>
      )}

      {!!norte !== !!sur && (
        <Ionicons name={norte ? 'arrow-down' : 'arrow-up'} size={16} color={colores.gris} style={[styles.flecha, { bottom: 6, left: '50%', marginLeft: -8 }]} />
      )}
      {!!este !== !!oeste && (
        <Ionicons name={este ? 'arrow-back' : 'arrow-forward'} size={16} color={colores.gris} style={[styles.flecha, { left: 6, top: '50%', marginTop: -8 }]} />
      )}
      {peatonal && <Ionicons name="walk" size={18} color={colores.texto} style={[styles.flecha, { top: '50%', left: '50%', marginTop: -9, marginLeft: -9 }]} />}
    </View>
  );
}

const ANCHO = 56;

const styles = StyleSheet.create({
  mapa: { height: 200, borderRadius: 12, backgroundColor: colores.tarjeta2, overflow: 'hidden', borderWidth: 2, borderColor: 'transparent' },
  calleV: { position: 'absolute', left: '50%', marginLeft: -ANCHO / 2, width: ANCHO, top: 0, bottom: 0, backgroundColor: '#4a4a4a' },
  calleH: { position: 'absolute', top: '50%', marginTop: -ANCHO / 2, height: ANCHO, left: 0, right: 0, backgroundColor: '#4a4a4a' },
  semaforo: { position: 'absolute', backgroundColor: colores.oscuro, borderRadius: 7, padding: 4, gap: 3 },
  foco: { width: 10, height: 10, borderRadius: 5, backgroundColor: '#3a3a3a' },
  autos: {
    position: 'absolute',
    flexDirection: 'row',
    alignItems: 'center',
    gap: 3,
    backgroundColor: colores.oscuro,
    borderRadius: 8,
    paddingHorizontal: 6,
    paddingVertical: 2,
  },
  autosTexto: { color: colores.texto, fontSize: 11, fontWeight: '700' },
  lineaV: { position: 'absolute', left: '50%', marginLeft: -3, width: 6, height: 64, borderRadius: 3 },
  lineaH: { position: 'absolute', top: '50%', marginTop: -3, height: 6, width: 64, borderRadius: 3 },
  flecha: { position: 'absolute' },
  numero: { position: 'absolute', color: colores.texto, fontSize: 12, fontWeight: '800' },
});
