import { useState, useCallback } from 'react';
import { View, Text, Switch, StyleSheet } from 'react-native';
import { useFocusEffect } from '@react-navigation/native';
import Pantalla from '../components/Pantalla';
import Encabezado from '../components/Encabezado';
import Tarjeta from '../components/Tarjeta';
import Boton from '../components/Boton';
import Crucero from '../components/Crucero';
import Vacio from '../components/Vacio';
import { confirmar, haceTiempo } from '../utils/confirmar';
import { getCruce, cambiarModo, forzarFase, emergencia } from '../services/cruceService';
import { useAlertas } from '../context/AlertasContext';
import { mensajeError } from '../api/client';
import { colores, colorSemaforo } from '../constants/theme';
import { FASES, nombreFase, nombreCalle, soloMaqueta, CALLES } from '../constants/maqueta';

// Administrador: estado del cruce en tiempo real y control del semáforo
export default function CruceScreen() {
  const [cruce, setCruce] = useState(null);
  const [error, setError] = useState('');
  const [enviando, setEnviando] = useState(false);
  const { refrescar: refrescarAlertas } = useAlertas();

  async function cargar() {
    try {
      setCruce(await getCruce());
      setError('');
    } catch (err) {
      setError(mensajeError(err, 'No se pudo cargar el estado del cruce'));
    }
  }

  // Se actualiza cada 3 segundos mientras la pantalla está abierta
  useFocusEffect(
    useCallback(() => {
      cargar();
      const id = setInterval(cargar, 2000);
      return () => clearInterval(id);
    }, [])
  );

  // Manda la orden y muestra el estado que regresa la API
  async function ejecutar(accion, mensajeFalla) {
    try {
      setEnviando(true);
      setCruce(await accion());
      setError('');
      refrescarAlertas();
    } catch (err) {
      setError(mensajeError(err, mensajeFalla));
    } finally {
      setEnviando(false);
    }
  }

  function darVerde(fase) {
    confirmar(`¿Dar verde a ${nombreFase(fase)}? El semáforo pasa a modo fijo.`, 'Cambiar', () =>
      ejecutar(() => forzarFase(fase), 'No se pudo cambiar el semáforo')
    );
  }

  function darPasoEmergencia(fase) {
    confirmar(`¿Paso de emergencia en ${nombreFase(fase)}? Las demás direcciones quedan en rojo.`, 'Confirmar', () =>
      ejecutar(() => emergencia(true, fase), 'No se pudo activar la emergencia')
    );
  }

  if (!cruce) {
    return (
      <Pantalla error={error} onRefrescar={cargar}>
        <Encabezado titulo="Cruce" />
        {!error && <Vacio cargando />}
      </Pantalla>
    );
  }

  const estado = [
    cruce.adaptativo ? 'Modo adaptativo' : 'Modo fijo',
    cruce.dispositivoEnLinea ? `Raspberry en línea (${haceTiempo(cruce.ultimaTelemetriaHaceSegundos)})` : 'Raspberry sin conexión',
  ].join(' · ');

  return (
    <Pantalla error={error} onRefrescar={cargar}>
      <Encabezado titulo="Cruce" subtitulo={estado} />

      {cruce.emergencia && <Text style={styles.aviso}>Paso de emergencia activo en {nombreFase(cruce.fase)}</Text>}
      {cruce.peatonalSolicitado && <Text style={styles.aviso}>Cruce peatonal solicitado</Text>}

      <Tarjeta style={{ padding: 8 }}>
        <Crucero carriles={soloMaqueta(cruce.carriles)} emergencia={cruce.emergencia} peatonal={cruce.peatonalSolicitado} />
      </Tarjeta>

      {/* Fase y vehículos por carril */}
      <Tarjeta style={{ paddingVertical: 6 }}>
        {soloMaqueta(cruce.carriles).map((c, i) => (
          <View key={c.nombre} style={[styles.carril, i > 0 && styles.separador]}>
            <View style={[styles.luz, { backgroundColor: colorSemaforo[c.semaforo] }]} />
            <Text style={styles.nombre}>{nombreCalle(c.nombre)} · {CALLES[c.nombre]?.semaforo}</Text>
            <Text style={styles.dato}>{c.vehiculos} veh.</Text>
            <Text style={styles.dato}>{c.espera}</Text>
            <Text style={styles.datoFuerte}>{c.indiceCongestion}%</Text>
          </View>
        ))}
        <Text style={styles.nota}>Vehículos en fila · espera en rojo · índice de congestión</Text>
      </Tarjeta>

      {/* Control */}
      <Tarjeta>
        <View style={styles.modo}>
          <View style={{ flex: 1 }}>
            <Text style={styles.titulo}>Modo adaptativo</Text>
            <Text style={styles.nota}>
              Verde calle 1: {cruce.tiempoVerdeNorteSur} s · calle 2: {cruce.tiempoVerdeEsteOeste} s
            </Text>
          </View>
          <Switch
            value={cruce.adaptativo}
            onValueChange={(v) => ejecutar(() => cambiarModo(v), 'No se pudo cambiar el modo')}
            disabled={enviando}
            trackColor={{ false: colores.linea, true: colores.claro }}
            thumbColor={colores.texto}
          />
        </View>

        <Text style={styles.seccion}>Control manual</Text>
        <View style={styles.fila}>
          {FASES.map((f) => (
            <Boton
              key={f.valor}
              titulo={f.texto}
              variante={cruce.fase === f.valor ? 'primario' : 'secundario'}
              style={{ flex: 1 }}
              deshabilitado={enviando || cruce.emergencia}
              onPress={() => darVerde(f.valor)}
            />
          ))}
        </View>

        <Text style={styles.seccion}>Vehículo de emergencia</Text>
        {cruce.emergencia ? (
          <Boton
            titulo="Terminar emergencia"
            variante="secundario"
            cargando={enviando}
            onPress={() => ejecutar(() => emergencia(false, cruce.fase), 'No se pudo terminar la emergencia')}
          />
        ) : (
          <View style={styles.fila}>
            {FASES.map((f) => (
              <Boton
                key={f.valor}
                titulo={f.texto}
                icono="warning-outline"
                variante="peligro"
                style={{ flex: 1 }}
                deshabilitado={enviando}
                onPress={() => darPasoEmergencia(f.valor)}
              />
            ))}
          </View>
        )}
      </Tarjeta>
    </Pantalla>
  );
}

const styles = StyleSheet.create({
  aviso: {
    color: colores.texto,
    backgroundColor: colores.tarjeta2,
    borderLeftWidth: 3,
    borderLeftColor: colores.amarillo,
    borderRadius: 8,
    padding: 10,
    marginBottom: 10,
    fontWeight: '600',
  },
  carril: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 10 },
  separador: { borderTopWidth: 1, borderTopColor: colores.linea },
  luz: { width: 12, height: 12, borderRadius: 6 },
  nombre: { flex: 1, color: colores.texto, fontWeight: '700', fontSize: 15 },
  dato: { color: colores.gris, fontSize: 13, minWidth: 52, textAlign: 'right' },
  datoFuerte: { color: colores.texto, fontSize: 14, fontWeight: '700', minWidth: 44, textAlign: 'right' },
  nota: { color: colores.gris, fontSize: 12, marginTop: 4, marginBottom: 4 },
  modo: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  titulo: { color: colores.texto, fontWeight: '700', fontSize: 15 },
  seccion: { color: colores.gris, fontSize: 13, marginTop: 16, marginBottom: 8 },
  fila: { flexDirection: 'row', gap: 10 },
});
