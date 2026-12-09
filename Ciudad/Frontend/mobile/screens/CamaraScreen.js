import { useState, useCallback, useRef } from 'react';
import { View, Text, Image, StyleSheet } from 'react-native';
import { useFocusEffect } from '@react-navigation/native';
import Pantalla from '../components/Pantalla';
import Encabezado from '../components/Encabezado';
import Tarjeta from '../components/Tarjeta';
import Vacio from '../components/Vacio';
import { getCamara } from '../services/cruceService';
import { mensajeError, urlImagen, URL_USUARIOS } from '../api/client';
import { haceTiempo } from '../utils/confirmar';
import { colores } from '../constants/theme';
import { soloMaqueta, nombreCalle } from '../constants/maqueta';

// Administrador: última foto de la cámara del cruce (la Raspberry la sube cada 1 s; no es video:
// para apuntar la cámara con video fluido está 8_VER_CAMARA_EN_VIVO.bat en la laptop),
// los autos que cuenta la cámara en cada calle y la ocupación (%) que estima.
export default function CamaraScreen() {
  const [camara, setCamara] = useState(null);
  const [imagen, setImagen] = useState(null);   // se conserva la anterior para que no parpadee
  const [aspecto, setAspecto] = useState(16 / 9); // forma real de la foto (16:9 o 4:3), sin recortarla
  const [error, setError] = useState('');
  const ultimaUrl = useRef(null);

  async function cargar() {
    try {
      const datos = await getCamara();
      setCamara(datos);
      if (datos.url) {
        const url = urlImagen(datos.url, URL_USUARIOS);
        if (url !== ultimaUrl.current) {
          ultimaUrl.current = url;
          // se descarga antes de mostrarla: la foto anterior se queda hasta que la nueva está lista
          Image.prefetch(url).then(() => setImagen(url)).catch(() => setImagen(url));
        }
      }
      setError('');
    } catch (err) {
      setError(mensajeError(err, 'No se pudo cargar la cámara'));
    }
  }

  useFocusEffect(
    useCallback(() => {
      cargar();
      const id = setInterval(cargar, 1000);
      return () => clearInterval(id);
    }, [])
  );

  return (
    <Pantalla error={error} onRefrescar={cargar}>
      <Encabezado
        titulo="Cámara"
        subtitulo={camara?.hora ? `Captura de las ${camara.hora} (${haceTiempo(camara.haceSegundos)})` : 'Esperando captura'}
      />

      {!camara && !error && <Vacio cargando />}

      {camara && (
        <>
          <View style={[styles.video, { aspectRatio: aspecto }]}>
            {imagen ? (
              <Image
                source={{ uri: imagen }}
                style={styles.imagen}
                resizeMode="contain"
                onLoad={(e) => {
                  const { width, height } = e?.nativeEvent?.source || {};
                  if (width && height) setAspecto(width / height);
                }}
              />
            ) : (
              <Text style={styles.sinSenal}>Sin señal. Enciende la maqueta o el simulador.</Text>
            )}
          </View>

          <Tarjeta>
            <Text style={styles.titulo}>Densidad por calle</Text>
            {soloMaqueta(camara.carriles).map((c) => (
              <View key={c.nombre} style={styles.carril}>
                <View style={styles.filaTop}>
                  <Text style={styles.nombre}>{nombreCalle(c.nombre)}</Text>
                  <Text style={styles.indice}>{c.indiceCongestion}% · {c.nivelDensidad}</Text>
                </View>
                <View style={styles.barra}>
                  <View style={[styles.relleno, { width: `${c.indiceCongestion}%` }]} />
                </View>
                <Text style={styles.nota}>
                  {c.vehiculos} {c.vehiculos === 1 ? 'auto' : 'autos'} · ocupación {c.densidad}%{c.sensoresEnDesacuerdo ? ' · Revisar cámara' : ''}
                </Text>
              </View>
            ))}
            <Text style={styles.nota}>Los autos los cuenta la cámara (los sensores IR son el respaldo). Índice = 60 % autos en fila + 40 % ocupación.</Text>
          </Tarjeta>
        </>
      )}
    </Pantalla>
  );
}

const styles = StyleSheet.create({
  video: {
    width: '100%',
    maxWidth: 900,
    alignSelf: 'center',
    borderRadius: 14,
    overflow: 'hidden',
    backgroundColor: colores.tarjeta,
    marginBottom: 12,
    alignItems: 'center',
    justifyContent: 'center',
  },
  imagen: { width: '100%', height: '100%' },
  sinSenal: { color: colores.gris, fontSize: 13, padding: 24, textAlign: 'center' },
  titulo: { color: colores.texto, fontWeight: '700', fontSize: 15, marginBottom: 4 },
  carril: { marginTop: 12 },
  filaTop: { flexDirection: 'row', justifyContent: 'space-between', marginBottom: 6 },
  nombre: { color: colores.texto, fontWeight: '700', fontSize: 14 },
  indice: { color: colores.texto, fontSize: 13 },
  barra: { height: 8, borderRadius: 4, backgroundColor: colores.tarjeta2, overflow: 'hidden' },
  relleno: { height: '100%', backgroundColor: colores.claro },
  nota: { color: colores.gris, fontSize: 12, marginTop: 6 },
});
