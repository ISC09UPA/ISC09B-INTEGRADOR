import { Feather } from '@expo/vector-icons';
import { Accuracy, getCurrentPositionAsync, requestForegroundPermissionsAsync } from 'expo-location';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { FlatList, Linking, Platform, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';

import { ApiError } from '@/api/client';
import { tiendasApi } from '@/api/endpoints';
import type { CategoriaTienda, CredencialMapaDto, TiendaDto } from '@/api/types';
import { Boton } from '@/components/Buttons';
import { CabeceraTitulo } from '@/components/Headers';
import { MapaTiendas } from '@/components/MapaTiendas';
import { Screen } from '@/components/Screen';
import { Aviso, Cargador, Tarjeta, TextoError } from '@/components/Ui';
import { colors, fonts } from '@/theme';

type Permiso = 'cargando' | 'concedido' | 'denegado';
type FiltroCategoria = 'Todas' | CategoriaTienda;

const FILTROS: { valor: FiltroCategoria; etiqueta: string }[] = [
  { valor: 'Todas', etiqueta: 'Todas' },
  { valor: 'Super', etiqueta: 'Supers' },
  { valor: 'Mini', etiqueta: 'Minis' },
  { valor: 'Abarrotes', etiqueta: 'Abarrotes' },
];

/** Radios en metros: los que acepta GET /api/tiendas/cercanas (500..10000). */
const RADIOS = [1000, 3000, 5000];

const SIN_SERVICIO = 'El servicio de mapas no está disponible por ahora';

function distanciaTexto(metros: number): string {
  if (!Number.isFinite(metros)) return '';
  return metros < 1000 ? `${Math.round(metros)} m` : `${(metros / 1000).toFixed(1)} km`;
}

/**
 * Tiendas cercanas (Azure Maps): permiso de ubicación, mapa y lista de tiendas con cómo llegar y llamar.
 * GET /api/tiendas/cercanas y GET /api/tiendas/credencial-mapa.
 */
export default function StoresScreen() {
  const [permiso, setPermiso] = useState<Permiso>('cargando');
  const [ubicacion, setUbicacion] = useState<{ lat: number; lon: number } | null>(null);
  const [errorUbicacion, setErrorUbicacion] = useState<string | null>(null);

  const [credencial, setCredencial] = useState<CredencialMapaDto | null>(null);
  const [mapaFallo, setMapaFallo] = useState(false);

  const [filtro, setFiltro] = useState<FiltroCategoria>('Todas');
  const [radio, setRadio] = useState(3000);
  const [seleccionada, setSeleccionada] = useState<string | null>(null);

  // Cada búsqueda se identifica con su radio y su intento; así "cargando" y el error se derivan del estado.
  const [resultado, setResultado] = useState<{ radio: number; intento: number; tiendas: TiendaDto[] } | null>(null);
  const [falla, setFalla] = useState<{ radio: number; intento: number; mensaje: string } | null>(null);
  const [intento, setIntento] = useState(0);
  const [errorAccion, setErrorAccion] = useState<string | null>(null);

  /** Pide el permiso de primer plano y la posición; sin permiso se ofrece abrir los ajustes. */
  const ubicar = useCallback(() => {
    requestForegroundPermissionsAsync()
      .then(({ status }) => {
        if (status !== 'granted') {
          setPermiso('denegado');
          return null;
        }
        setPermiso('concedido');
        return getCurrentPositionAsync({ accuracy: Accuracy.Balanced });
      })
      .then((posicion) => {
        if (!posicion) return;
        setUbicacion({ lat: posicion.coords.latitude, lon: posicion.coords.longitude });
        setErrorUbicacion(null);
      })
      .catch(() => {
        setPermiso('concedido');
        setErrorUbicacion('No pudimos obtener tu ubicación. Revisa que el GPS esté activo e inténtalo de nuevo.');
      });
  }, []);

  useEffect(() => {
    ubicar();
  }, [ubicar]);

  /** Tiendas y credencial del mapa en paralelo; la lista funciona aunque el mapa falle. */
  useEffect(() => {
    if (!ubicacion) return;
    let vigente = true;

    tiendasApi
      .cercanas(ubicacion.lat, ubicacion.lon, radio)
      .then((lista) => {
        if (vigente) setResultado({ radio, intento, tiendas: lista });
      })
      .catch((e) => {
        if (!vigente) return;
        setResultado({ radio, intento, tiendas: [] });
        setFalla({
          radio,
          intento,
          mensaje: e instanceof ApiError && e.status === 503 ? SIN_SERVICIO : (e as Error).message,
        });
      });

    tiendasApi
      .credencialMapa()
      .then((mapa) => {
        if (vigente) setCredencial(mapa);
      })
      .catch(() => {
        if (vigente) setCredencial(null);
      });

    return () => {
      vigente = false;
    };
  }, [ubicacion, radio, intento]);

  const listo = resultado?.radio === radio && resultado?.intento === intento;
  const esFallaActual = falla?.radio === radio && falla?.intento === intento;
  const error = esFallaActual && falla ? falla.mensaje : null;
  const cargando = !!ubicacion && !listo && !error;

  const filtradas = useMemo(() => {
    const lista = listo && resultado ? resultado.tiendas : [];
    return filtro === 'Todas' ? lista : lista.filter((t) => t.categoria === filtro);
  }, [listo, resultado, filtro]);

  const elegida = filtradas.find((t) => t.id === seleccionada) ?? null;
  const telefonoElegido = elegida?.telefono ?? null;

  const comoLlegar = async (tienda: TiendaDto) => {
    setErrorAccion(null);
    const destino = `${tienda.lat},${tienda.lon}`;
    const nombre = encodeURIComponent(tienda.nombre);
    const universal = `https://www.google.com/maps/dir/?api=1&destination=${destino}`;
    const intentos: string[] = [];
    if (Platform.OS === 'android') {
      const navegacion = `google.navigation:q=${destino}`;
      const disponible = await Linking.canOpenURL(navegacion).catch(() => false);
      intentos.push(disponible ? navegacion : `geo:${destino}?q=${destino}(${nombre})`);
    } else {
      intentos.push(`maps://?daddr=${destino}&q=${nombre}`);
    }
    intentos.push(universal);

    for (const url of intentos) {
      try {
        await Linking.openURL(url);
        return;
      } catch {
        // Se prueba el siguiente esquema.
      }
    }
    setErrorAccion('No pudimos abrir la app de mapas.');
  };

  const llamar = async (telefono: string) => {
    setErrorAccion(null);
    try {
      await Linking.openURL(`tel:${telefono.replace(/[^\d+]/g, '')}`);
    } catch {
      setErrorAccion('No pudimos abrir el marcador.');
    }
  };

  if (permiso === 'denegado') {
    return (
      <Screen fondo={colors.bg} edges={['top']} contenido={styles.contenido}>
        <CabeceraTitulo titulo="Tiendas cercanas" />
        <Aviso
          icono="map-pin"
          titulo="Necesitamos tu ubicación"
          texto="Spencer usa tu ubicación solo para mostrarte tiendas de alimento cercanas. Puedes habilitarla en los ajustes del sistema."
          accion="Abrir ajustes"
          onAccion={() => Linking.openSettings()}
        />
      </Screen>
    );
  }

  const cargandoTodo = permiso === 'cargando' || cargando || (!ubicacion && !errorUbicacion);

  const reintentarUbicacion = () => {
    setErrorUbicacion(null);
    setPermiso('cargando');
    ubicar();
  };

  const reintentar = () => {
    setFalla(null);
    setIntento((n) => n + 1);
  };

  const vacio = () => {
    if (errorUbicacion) {
      return (
        <Aviso icono="map-pin" titulo="Sin ubicación" texto={errorUbicacion} accion="Reintentar" onAccion={reintentarUbicacion} />
      );
    }
    if (error) {
      return <Aviso icono="cloud-off" titulo={error} texto="Inténtalo de nuevo en un momento." accion="Reintentar" onAccion={reintentar} />;
    }
    if (cargandoTodo) return <Cargador />;
    return (
      <Aviso
        icono="map-pin"
        titulo="Sin resultados"
        texto="No encontramos tiendas en este radio, prueba con uno más grande."
      />
    );
  };

  const cabecera = (
    <View style={styles.cabecera}>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.chips}>
        {FILTROS.map((f) => {
          const activo = f.valor === filtro;
          return (
            <Pressable
              key={f.valor}
              onPress={() => setFiltro(f.valor)}
              accessibilityRole="button"
              accessibilityLabel={`Filtrar por ${f.etiqueta}`}
              accessibilityState={{ selected: activo }}
              style={[styles.chip, activo && styles.chipActivo]}>
              <Text style={[styles.chipTexto, activo && styles.chipTextoActivo]}>{f.etiqueta}</Text>
            </Pressable>
          );
        })}
      </ScrollView>

      <View style={styles.radios} accessibilityRole="radiogroup">
        {RADIOS.map((r) => {
          const activo = r === radio;
          return (
            <Pressable
              key={r}
              onPress={() => setRadio(r)}
              accessibilityRole="radio"
              accessibilityLabel={`Radio de ${r / 1000} kilómetros`}
              accessibilityState={{ selected: activo }}
              style={[styles.radio, activo && styles.radioActivo]}>
              <Text style={[styles.radioTexto, activo && styles.radioTextoActivo]}>{r / 1000} km</Text>
            </Pressable>
          );
        })}
      </View>

      <View style={styles.marcoMapa}>
        {credencial && ubicacion && !mapaFallo ? (
          <MapaTiendas
            usuario={ubicacion}
            tiendas={filtradas}
            credencial={credencial}
            seleccionada={seleccionada}
            onSeleccionar={setSeleccionada}
            onFallo={() => setMapaFallo(true)}
          />
        ) : (
          <View style={styles.sinMapa}>
            <Feather name="map" size={22} color={colors.muted} />
            <Text style={styles.sinMapaTexto}>
              {cargandoTodo ? 'Cargando el mapa…' : 'No pudimos cargar el mapa. La lista de tiendas sigue disponible.'}
            </Text>
          </View>
        )}
      </View>

      <TextoError mensaje={errorAccion} />

      {elegida ? (
        <Tarjeta style={styles.detalle}>
          <View style={styles.filaEntre}>
            <Text style={styles.detalleNombre} numberOfLines={2}>
              {elegida.nombre}
            </Text>
            <Pressable
              onPress={() => setSeleccionada(null)}
              hitSlop={10}
              accessibilityRole="button"
              accessibilityLabel="Cerrar la tienda seleccionada"
              style={styles.cerrar}>
              <Feather name="x" size={18} color={colors.muted} />
            </Pressable>
          </View>
          <Text style={styles.detalleSub}>
            {elegida.categoria} · {distanciaTexto(elegida.distanciaMetros)}
          </Text>
          {elegida.direccion ? <Text style={styles.detalleDireccion}>{elegida.direccion}</Text> : null}
          <View style={styles.acciones}>
            <Boton
              titulo="Cómo llegar"
              onPress={() => comoLlegar(elegida)}
              icono={<Feather name="navigation" size={16} color={colors.white} />}
              style={styles.accion}
            />
            {telefonoElegido ? (
              <Boton
                titulo="Llamar"
                variante="gris"
                onPress={() => llamar(telefonoElegido)}
                icono={<Feather name="phone" size={16} color={colors.black} />}
                style={styles.accion}
              />
            ) : null}
          </View>
        </Tarjeta>
      ) : null}

      {filtradas.length ? <Text style={styles.tituloLista}>Cerca de ti</Text> : null}
    </View>
  );

  return (
    <Screen fondo={colors.bg} scroll={false} edges={['top']}>
      <CabeceraTitulo titulo="Tiendas cercanas" />
      <FlatList
        data={filtradas}
        keyExtractor={(t) => t.id}
        style={styles.listado}
        contentContainerStyle={styles.lista}
        ListHeaderComponent={cabecera}
        ListEmptyComponent={vacio()}
        ItemSeparatorComponent={() => <View style={styles.separador} />}
        showsVerticalScrollIndicator={false}
        renderItem={({ item }) => {
          const activa = item.id === seleccionada;
          return (
            <Pressable
              onPress={() => setSeleccionada(item.id)}
              accessibilityRole="button"
              accessibilityLabel={`${item.nombre}, ${item.categoria}, a ${distanciaTexto(item.distanciaMetros)}${
                item.direccion ? `, ${item.direccion}` : ''
              }`}
              accessibilityState={{ selected: activa }}
              style={[styles.fila, activa && styles.filaActiva]}>
              <View style={[styles.marca, { backgroundColor: COLORES_PUNTO[item.categoria] ?? colors.text }]} />
              <View style={{ flex: 1 }}>
                <Text style={styles.filaNombre} numberOfLines={1}>
                  {item.nombre}
                </Text>
                <Text style={styles.filaSub} numberOfLines={1}>
                  {item.categoria} · {distanciaTexto(item.distanciaMetros)}
                </Text>
                {item.direccion ? (
                  <Text style={styles.filaDireccion} numberOfLines={2}>
                    {item.direccion}
                  </Text>
                ) : null}
              </View>
              <Feather name={activa ? 'check-circle' : 'chevron-right'} size={20} color={activa ? colors.text : colors.subtle} />
            </Pressable>
          );
        }}
      />
    </Screen>
  );
}

const COLORES_PUNTO: Record<CategoriaTienda, string> = {
  Super: colors.green,
  Mini: colors.brand,
  Abarrotes: colors.warning,
};

const styles = StyleSheet.create({
  contenido: { paddingBottom: 24 },
  listado: { flex: 1 },
  lista: { paddingHorizontal: 20, paddingBottom: 28 },
  cabecera: { gap: 12, paddingBottom: 4 },
  chips: { gap: 8, paddingRight: 4 },
  chip: {
    minHeight: 44,
    paddingHorizontal: 18,
    borderRadius: 22,
    borderWidth: 1,
    borderColor: colors.borderSoft,
    backgroundColor: colors.white,
    alignItems: 'center',
    justifyContent: 'center',
  },
  chipActivo: { backgroundColor: colors.text, borderColor: colors.text },
  chipTexto: { fontFamily: fonts.jakartaMedium, fontSize: 14, color: colors.text },
  chipTextoActivo: { color: colors.white },
  radios: {
    flexDirection: 'row',
    gap: 6,
    backgroundColor: colors.surface,
    borderRadius: 14,
    padding: 4,
  },
  radio: { flex: 1, minHeight: 40, borderRadius: 11, alignItems: 'center', justifyContent: 'center' },
  radioActivo: { backgroundColor: colors.white, borderWidth: 1, borderColor: colors.borderSoft },
  radioTexto: { fontFamily: fonts.jakartaMedium, fontSize: 13, color: colors.muted },
  radioTextoActivo: { color: colors.text },
  marcoMapa: {
    height: 260,
    borderRadius: 20,
    borderWidth: 1,
    borderColor: colors.borderSoft,
    backgroundColor: colors.surface,
    overflow: 'hidden',
  },
  sinMapa: { flex: 1, alignItems: 'center', justifyContent: 'center', gap: 8, padding: 24 },
  sinMapaTexto: { fontFamily: fonts.jakarta, fontSize: 13, color: colors.muted, textAlign: 'center', lineHeight: 18 },
  detalle: { gap: 4 },
  filaEntre: { flexDirection: 'row', alignItems: 'flex-start', justifyContent: 'space-between', gap: 10 },
  detalleNombre: { flex: 1, fontFamily: fonts.jakartaBold, fontSize: 16, color: colors.text },
  detalleSub: { fontFamily: fonts.jakartaMedium, fontSize: 12, color: colors.muted },
  detalleDireccion: { fontFamily: fonts.jakarta, fontSize: 13, color: colors.text, marginTop: 2 },
  cerrar: { width: 32, height: 32, alignItems: 'center', justifyContent: 'center' },
  acciones: { flexDirection: 'row', gap: 10, marginTop: 12 },
  accion: { flex: 1, minHeight: 46 },
  tituloLista: { fontFamily: fonts.jakartaBold, fontSize: 15, color: colors.text, marginTop: 6 },
  separador: { height: 10 },
  fila: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 12,
    minHeight: 64,
    backgroundColor: colors.white,
    borderRadius: 18,
    borderWidth: 1,
    borderColor: colors.borderSoft,
    paddingHorizontal: 14,
    paddingVertical: 12,
  },
  filaActiva: { borderColor: colors.text },
  marca: { width: 10, height: 10, borderRadius: 5 },
  filaNombre: { fontFamily: fonts.jakartaSemibold, fontSize: 15, color: colors.text },
  filaSub: { fontFamily: fonts.jakarta, fontSize: 12, color: colors.muted, marginTop: 1 },
  filaDireccion: { fontFamily: fonts.jakarta, fontSize: 12, color: colors.subtle, marginTop: 2 },
});
