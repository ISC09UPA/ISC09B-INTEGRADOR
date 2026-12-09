import { useState, useCallback } from 'react';
import { View, Text, Image, Modal, ScrollView, TouchableOpacity, StyleSheet } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { useFocusEffect } from '@react-navigation/native';
import { SafeAreaView } from 'react-native-safe-area-context';
import Pantalla from '../components/Pantalla';
import Encabezado from '../components/Encabezado';
import Tarjeta from '../components/Tarjeta';
import Boton from '../components/Boton';
import Segmentado from '../components/Segmentado';
import Vacio from '../components/Vacio';
import TarjetaReporte from '../components/TarjetaReporte';
import { getAlertas, atenderAlerta, atenderTodas } from '../services/alertasService';
import { getReportes, cambiarEstadoReporte } from '../services/reportesService';
import { useAlertas } from '../context/AlertasContext';
import { mensajeError, urlImagen } from '../api/client';
import { confirmar } from '../utils/confirmar';
import { colores, colorSemaforo } from '../constants/theme';

const pendiente = (r) => r.estado === 'Abierto' || r.estado === 'EnRevision';
const cuenta = (n, palabra) => `${n} ${palabra}${n === 1 ? '' : 's'}`;

// Administrador: alertas (congestión, emergencia, Raspberry) y reportes de los ciudadanos
export default function AlertasScreen() {
  const [vista, setVista] = useState('alertas');
  const [alertas, setAlertas] = useState(null);
  const [reportes, setReportes] = useState(null);
  const [abierto, setAbierto] = useState(null);     // reporte que se está viendo
  const [guardando, setGuardando] = useState(false);
  const [error, setError] = useState('');
  const { pendientes, refrescar } = useAlertas();

  async function cargar() {
    try {
      const [a, r] = await Promise.all([getAlertas(true, 50), getReportes()]);
      setAlertas(a);
      setReportes(r);
      setError('');
    } catch (err) {
      setError(mensajeError(err, 'No se pudieron cargar las alertas'));
    }
  }

  useFocusEffect(
    useCallback(() => {
      cargar();
      const id = setInterval(cargar, 8000);
      return () => clearInterval(id);
    }, [])
  );

  async function atender(id) {
    try {
      await atenderAlerta(id);
      await Promise.all([cargar(), refrescar()]);
    } catch (err) {
      setError(mensajeError(err, 'No se pudo atender la alerta'));
    }
  }

  function atenderTodo() {
    confirmar('¿Marcar todas las alertas como atendidas?', 'Atender', async () => {
      try {
        await atenderTodas();
        await Promise.all([cargar(), refrescar()]);
      } catch (err) {
        setError(mensajeError(err, 'No se pudieron atender las alertas'));
      }
    });
  }

  async function cerrarReporte(estado) {
    try {
      setGuardando(true);
      await cambiarEstadoReporte(abierto.id, estado);
      setAbierto(null);
      await cargar();
    } catch (err) {
      setError(mensajeError(err, 'No se pudo actualizar el reporte'));
    } finally {
      setGuardando(false);
    }
  }

  const porAtender = (reportes || []).filter(pendiente);

  return (
    <Pantalla error={error} onRefrescar={cargar}>
      <Encabezado titulo="Alertas" subtitulo={`${cuenta(pendientes, 'alerta')} · ${cuenta(porAtender.length, 'reporte')} por atender`} />
      <Segmentado
        opciones={[
          { valor: 'alertas', texto: `Alertas (${pendientes})` },
          { valor: 'reportes', texto: `Reportes (${porAtender.length})` },
        ]}
        valor={vista}
        onCambiar={setVista}
      />

      {/* ---------- Alertas pendientes ---------- */}
      {vista === 'alertas' && (
        <>
          {alertas === null && !error && <Vacio cargando />}
          {alertas?.length === 0 && <Vacio texto="Sin alertas pendientes. Aquí aparecen la congestión, las emergencias y si la Raspberry se desconecta." />}
          {alertas?.length > 1 && (
            <TouchableOpacity onPress={atenderTodo} style={styles.todas}>
              <Text style={styles.link}>Atender todas</Text>
            </TouchableOpacity>
          )}
          {(alertas || []).map((a) => (
            <Tarjeta key={a.id} style={styles.alerta}>
              <View style={[styles.punto, { backgroundColor: colorSemaforo[a.severidad] || colores.gris }]} />
              <View style={{ flex: 1 }}>
                <Text style={styles.titulo}>{a.titulo}</Text>
                <Text style={styles.nota}>{a.detalle}</Text>
                <Text style={styles.nota}>{a.hora}</Text>
              </View>
              <TouchableOpacity style={styles.check} onPress={() => atender(a.id)} accessibilityLabel="Atender alerta">
                <Ionicons name="checkmark" size={20} color={colores.texto} />
              </TouchableOpacity>
            </Tarjeta>
          ))}
        </>
      )}

      {/* ---------- Reportes ciudadanos ---------- */}
      {vista === 'reportes' && (
        <>
          {reportes === null && !error && <Vacio cargando />}
          {reportes?.length === 0 && <Vacio texto="Aún no hay reportes de ciudadanos." />}
          {/* primero los que faltan por atender */}
          {[...porAtender, ...(reportes || []).filter((r) => !pendiente(r))].map((r) => (
            <TarjetaReporte key={r.id} reporte={r} mostrarUsuario onPress={() => setAbierto(r)} />
          ))}
        </>
      )}

      <Modal visible={!!abierto} animationType="slide" onRequestClose={() => setAbierto(null)}>
        {abierto && (
          <SafeAreaView style={styles.modal}>
            <ScrollView contentContainerStyle={{ padding: 18 }}>
              <View style={styles.modalCabecera}>
                <Text style={styles.modalTitulo}>{abierto.tipoIncidente}</Text>
                <TouchableOpacity onPress={() => setAbierto(null)} accessibilityLabel="Cerrar">
                  <Ionicons name="close" size={26} color={colores.texto} />
                </TouchableOpacity>
              </View>

              {!!abierto.fotoUrl && <Image source={{ uri: urlImagen(abierto.fotoUrl) }} style={styles.foto} resizeMode="cover" />}

              <Tarjeta>
                {[
                  ['Folio', abierto.folio],
                  ['Estado', abierto.estadoTexto],
                  ['Vehículo (IA)', `${abierto.clasificacion} · ${abierto.confianza}%`],
                  ['Reportó', abierto.usuario || '—'],
                  ['Fecha', abierto.fechaTexto],
                  ['Comentario', abierto.comentario || '—'],
                ].map(([etiqueta, valor]) => (
                  <View key={etiqueta} style={styles.dato}>
                    <Text style={styles.nota}>{etiqueta}</Text>
                    <Text style={styles.valor}>{valor}</Text>
                  </View>
                ))}
              </Tarjeta>

              {pendiente(abierto) ? (
                <View style={{ gap: 10 }}>
                  <Boton titulo="Marcar como atendido" icono="checkmark" cargando={guardando} onPress={() => cerrarReporte('Atendido')} />
                  <Boton titulo="Descartar" variante="secundario" deshabilitado={guardando} onPress={() => cerrarReporte('Descartado')} />
                </View>
              ) : (
                <Boton titulo="Reabrir" variante="secundario" cargando={guardando} onPress={() => cerrarReporte('Abierto')} />
              )}
            </ScrollView>
          </SafeAreaView>
        )}
      </Modal>
    </Pantalla>
  );
}

const styles = StyleSheet.create({
  todas: { alignSelf: 'flex-end', marginBottom: 10 },
  link: { color: colores.claro, fontWeight: '700', fontSize: 13, textDecorationLine: 'underline' },
  alerta: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  punto: { width: 10, height: 10, borderRadius: 5 },
  titulo: { color: colores.texto, fontWeight: '700', fontSize: 14 },
  nota: { color: colores.gris, fontSize: 12, marginTop: 2 },
  check: { padding: 8, borderRadius: 10, backgroundColor: colores.tarjeta2 },
  modal: { flex: 1, backgroundColor: colores.fondo },
  modalCabecera: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', marginBottom: 14 },
  modalTitulo: { color: colores.texto, fontSize: 22, fontWeight: '700', flex: 1 },
  foto: { width: '100%', height: 240, borderRadius: 14, marginBottom: 12, backgroundColor: colores.tarjeta },
  dato: { paddingVertical: 6 },
  valor: { color: colores.texto, fontSize: 14, fontWeight: '600', marginTop: 2 },
});
