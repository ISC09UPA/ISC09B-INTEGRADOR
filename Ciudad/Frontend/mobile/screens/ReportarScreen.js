import { useState, useCallback } from 'react';
import { View, Text, Image, TextInput, TouchableOpacity, StyleSheet } from 'react-native';
import { useFocusEffect } from '@react-navigation/native';
import * as ImagePicker from 'expo-image-picker';
import Pantalla from '../components/Pantalla';
import Encabezado from '../components/Encabezado';
import Tarjeta from '../components/Tarjeta';
import Boton from '../components/Boton';
import TarjetaReporte from '../components/TarjetaReporte';
import { clasificarFoto, createReporte, getMisReportes } from '../services/reportesService';
import { mensajeError } from '../api/client';
import { colores } from '../constants/theme';

// valor = lo que entiende la API (enum TipoIncidente)
const TIPOS = [
  { valor: 'VehiculoMalEstacionado', texto: 'Mal estacionado' },
  { valor: 'Accidente', texto: 'Accidente' },
  { valor: 'Obstruccion', texto: 'Obstrucción' },
];

// Ciudadano: foto del vehículo -> Azure la guarda y la clasifica -> se envía el reporte.
// Abajo se ve el historial de sus reportes con su estado.
export default function ReportarScreen() {
  const [foto, setFoto] = useState(null);       // uri local para la vista previa
  const [clasif, setClasif] = useState(null);   // { tipo, confianza, esVehiculo, fotoUrl } de la API
  const [tipo, setTipo] = useState('VehiculoMalEstacionado');
  const [comentario, setComentario] = useState('');
  const [clasificando, setClasificando] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const [mensaje, setMensaje] = useState('');
  const [error, setError] = useState('');
  const [misReportes, setMisReportes] = useState([]);

  async function cargarMisReportes() {
    try {
      setMisReportes(await getMisReportes());
    } catch {
      // la lista es secundaria: si falla se queda la anterior
    }
  }

  useFocusEffect(
    useCallback(() => {
      cargarMisReportes();
    }, [])
  );

  // origen: 'camara' o 'galeria' (la galería sirve en la versión web y en el emulador)
  async function obtenerFoto(origen) {
    try {
      const permiso =
        origen === 'camara' ? await ImagePicker.requestCameraPermissionsAsync() : await ImagePicker.requestMediaLibraryPermissionsAsync();
      if (!permiso.granted) {
        setError('Necesitamos permiso para usar la cámara o tus fotos');
        return;
      }
      const opciones = { quality: 0.6, mediaTypes: ['images'] };
      const r = origen === 'camara' ? await ImagePicker.launchCameraAsync(opciones) : await ImagePicker.launchImageLibraryAsync(opciones);
      if (r.canceled) return;

      const asset = r.assets[0];
      setFoto(asset.uri);
      setClasif(null);
      setMensaje('');
      setError('');
      setClasificando(true);
      setClasif(await clasificarFoto(asset.uri, asset.mimeType || 'image/jpeg'));
    } catch (err) {
      setFoto(null);
      setError(mensajeError(err, 'No se pudo clasificar la foto'));
    } finally {
      setClasificando(false);
    }
  }

  async function enviar() {
    if (!clasif) {
      setError('Primero toma una foto');
      return;
    }
    try {
      setEnviando(true);
      const creado = await createReporte({
        tipoIncidente: tipo,
        clasificacion: clasif.esVehiculo ? clasif.tipo : null,
        confianza: clasif.confianza,
        comentario: comentario.trim(),
        fotoUrl: clasif.fotoUrl,
      });
      setMensaje(`Reporte ${creado.folio} enviado. Gracias por ayudar.`);
      setFoto(null);
      setClasif(null);
      setComentario('');
      setError('');
      cargarMisReportes();
    } catch (err) {
      setError(mensajeError(err, 'No se pudo enviar el reporte'));
    } finally {
      setEnviando(false);
    }
  }

  return (
    <Pantalla error={error} onRefrescar={cargarMisReportes}>
      <Encabezado titulo="Reportar" subtitulo="Vehículo mal estacionado, accidente u obstrucción" />

      {!!mensaje && <Text style={styles.exito}>{mensaje}</Text>}

      <Tarjeta>
        {foto ? (
          <Image source={{ uri: foto }} style={styles.foto} />
        ) : (
          <View style={[styles.foto, styles.sinFoto]}>
            <Text style={styles.nota}>Toma una foto del vehículo o del incidente</Text>
          </View>
        )}
        <View style={styles.fila}>
          <Boton titulo="Cámara" icono="camera-outline" style={{ flex: 1 }} onPress={() => obtenerFoto('camara')} deshabilitado={clasificando} />
          <Boton titulo="Galería" icono="image-outline" variante="secundario" style={{ flex: 1 }} onPress={() => obtenerFoto('galeria')} deshabilitado={clasificando} />
        </View>

        {clasificando && <Text style={styles.nota}>Clasificando con IA…</Text>}
        {clasif && (
          <Text style={styles.ia}>
            {clasif.esVehiculo ? `Vehículo detectado: ${clasif.tipo} (${clasif.confianza}%)` : 'No se reconoció un vehículo; puedes enviarlo de todos modos.'}
          </Text>
        )}
      </Tarjeta>

      <Text style={styles.label}>Tipo de incidente</Text>
      <View style={styles.fila}>
        {TIPOS.map((t) => (
          <TouchableOpacity key={t.valor} style={[styles.tipo, tipo === t.valor && styles.tipoActivo]} onPress={() => setTipo(t.valor)}>
            <Text style={[styles.tipoTexto, tipo === t.valor && { color: colores.oscuro }]}>{t.texto}</Text>
          </TouchableOpacity>
        ))}
      </View>

      <Text style={styles.label}>Comentario (opcional)</Text>
      <TextInput
        style={styles.input}
        placeholder="Detalles que ayuden a atenderlo"
        placeholderTextColor={colores.gris}
        value={comentario}
        onChangeText={setComentario}
        maxLength={500}
        multiline
      />

      <Boton titulo="Enviar reporte" icono="send-outline" style={{ marginTop: 14 }} onPress={enviar} cargando={enviando} deshabilitado={!clasif} />

      <Text style={[styles.label, { marginTop: 26 }]}>Mis reportes</Text>
      {misReportes.length === 0 && <Text style={styles.nota}>Todavía no has enviado reportes.</Text>}
      {misReportes.map((r) => (
        <TarjetaReporte key={r.id} reporte={r} />
      ))}
    </Pantalla>
  );
}

const styles = StyleSheet.create({
  exito: {
    color: colores.texto,
    backgroundColor: colores.tarjeta2,
    borderLeftWidth: 3,
    borderLeftColor: colores.verde,
    borderRadius: 8,
    padding: 12,
    marginBottom: 12,
  },
  foto: { width: '100%', height: 180, borderRadius: 10, marginBottom: 12 },
  sinFoto: { backgroundColor: colores.tarjeta2, alignItems: 'center', justifyContent: 'center' },
  fila: { flexDirection: 'row', gap: 8 },
  nota: { color: colores.gris, fontSize: 13, marginTop: 8 },
  ia: { color: colores.texto, fontSize: 14, fontWeight: '600', marginTop: 10 },
  label: { color: colores.gris, fontSize: 13, marginTop: 6, marginBottom: 8 },
  tipo: { flex: 1, paddingVertical: 11, borderRadius: 10, backgroundColor: colores.tarjeta, alignItems: 'center' },
  tipoActivo: { backgroundColor: colores.claro },
  tipoTexto: { color: colores.texto, fontWeight: '600', fontSize: 12.5 },
  input: {
    minHeight: 80,
    textAlignVertical: 'top',
    borderRadius: 12,
    padding: 12,
    fontSize: 14,
    backgroundColor: colores.tarjeta,
    color: colores.texto,
  },
});
