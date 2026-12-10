import { MaterialCommunityIcons } from '@expo/vector-icons';
import { Image } from 'expo-image';
import { router, useLocalSearchParams } from 'expo-router';
import { useCallback, useEffect, useState } from 'react';
import { Pressable, StyleSheet, Text, View } from 'react-native';

import { ApiError } from '@/api/client';
import { identificacionesApi, mascotasApi } from '@/api/endpoints';
import type { IdentificacionDto, VisitaDto } from '@/api/types';
import { CabeceraTitulo } from '@/components/Headers';
import { Screen } from '@/components/Screen';
import { Barra, Cargador, TextoError } from '@/components/Ui';
import { useAlimentador } from '@/context/AlimentadorContext';
import { fichaDeRaza } from '@/data/razas';
import { colors, fonts } from '@/theme';
import { fechaCorta, horaDeFecha } from '@/utils/format';

function Dato({ titulo, valor }: { titulo: string; valor: string }) {
  return (
    <View style={styles.dato}>
      <Text style={styles.datoTitulo}>{titulo}</Text>
      <Text style={styles.datoValor}>{valor}</Text>
    </View>
  );
}

/** Botón dentro de una tarjeta de estado (44 px de alto como mínimo). */
function BotonTarjeta({ texto, onPress, deshabilitado }: { texto: string; onPress: () => void; deshabilitado?: boolean }) {
  return (
    <Pressable
      onPress={onPress}
      disabled={deshabilitado}
      accessibilityRole="button"
      accessibilityLabel={texto}
      accessibilityState={{ disabled: deshabilitado }}
      style={[styles.botonTarjeta, deshabilitado && { opacity: 0.5 }]}>
      <Text style={styles.botonTarjetaTexto}>{texto}</Text>
    </Pressable>
  );
}

/** El backend solo da detalles propios cuando el fallo no es de red ni del servicio de IA. */
function mensajeAnalisis(e: unknown): string {
  if (e instanceof ApiError && e.status !== 0 && e.status !== 503) return e.message;
  return 'No se pudo analizar la foto';
}

/**
 * Mockup "ScanResults". Dos modos:
 * - Con `visitaId` y `mascotaId`: identificación que hizo el alimentador
 *   (GET /api/mascotas/{id}/visitas: clase detectada y confianza).
 * - Con `foto`: la identificación la hace Azure AI (POST /api/identificaciones). Al abrir se
 *   analiza sola y se muestra especie, raza, confianza, tamaño, alimentación, hábitat,
 *   temperamento y cuidados. El usuario elige a qué mascota pertenece la foto, puede guardar la
 *   foto como perfil y la raza detectada en sus datos. Si la foto no trae perro ni gato, o el
 *   servicio falla, se avisa y la ficha local de la raza queda como respaldo.
 */
export default function ScanResults() {
  const params = useLocalSearchParams<{ foto?: string; visitaId?: string; mascotaId?: string }>();
  const { mascotas, mascota: seleccionada, extras, guardarExtrasMascota } = useAlimentador();

  const [visita, setVisita] = useState<VisitaDto | null>(null);
  const [cargando, setCargando] = useState(!!params.visitaId);
  const [error, setError] = useState<string | null>(null);
  const [elegidaId, setElegidaId] = useState<number | null>(params.mascotaId ? Number(params.mascotaId) : (seleccionada?.id ?? null));
  const [guardando, setGuardando] = useState(false);

  const [identificacion, setIdentificacion] = useState<IdentificacionDto | null>(null);
  const [analizando, setAnalizando] = useState(!!params.foto);
  const [errorAnalisis, setErrorAnalisis] = useState<string | null>(null);
  const [guardandoRaza, setGuardandoRaza] = useState(false);
  const [razaGuardada, setRazaGuardada] = useState(false);

  useEffect(() => {
    if (!params.visitaId || !params.mascotaId) return;
    let vivo = true;
    const desde = new Date(Date.now() - 30 * 86_400_000).toISOString();
    mascotasApi
      .visitas(Number(params.mascotaId), desde)
      .then((lista) => {
        if (!vivo) return;
        const v = lista.find((x) => x.id === Number(params.visitaId)) ?? null;
        setVisita(v);
        if (!v) setError('No se encontró la identificación.');
      })
      .catch((e) => vivo && setError((e as Error).message))
      .finally(() => vivo && setCargando(false));
    return () => {
      vivo = false;
    };
  }, [params.visitaId, params.mascotaId]);

  const foto = params.foto;

  // El estado se actualiza en los callbacks de la promesa, nunca en el cuerpo del efecto.
  const analizarFoto = useCallback(
    (uri: string) =>
      identificacionesApi
        .identificar(uri)
        .then((datos) => {
          setErrorAnalisis(null);
          setIdentificacion(datos);
        })
        .catch((e) => setErrorAnalisis(mensajeAnalisis(e))),
    [],
  );

  // La foto recién tomada se analiza al abrir la pantalla.
  useEffect(() => {
    if (!foto) return;
    let vivo = true;
    analizarFoto(foto).finally(() => vivo && setAnalizando(false));
    return () => {
      vivo = false;
    };
  }, [foto, analizarFoto]);

  const reintentar = () => {
    if (!foto) return;
    setAnalizando(true);
    setErrorAnalisis(null);
    setIdentificacion(null);
    setRazaGuardada(false);
    void analizarFoto(foto).finally(() => setAnalizando(false));
  };

  const mascota = mascotas.find((m) => m.id === elegidaId) ?? null;
  const raza = mascota ? extras[mascota.id]?.raza : undefined;
  const especie = visita?.clase === 'Gato' ? 'Gato' : visita?.clase === 'Perro' ? 'Perro' : (mascota?.especie ?? 'Perro');
  const ficha = fichaDeRaza(especie, raza);
  const mostrada = foto ?? (mascota ? extras[mascota.id]?.fotoUri : undefined);
  const confianzaVisita = visita ? Math.round(visita.confianza * (visita.confianza <= 1 ? 100 : 1)) : null;

  const analizada = identificacion?.esMascota ? identificacion : null;
  const confianzaIa = identificacion
    ? Math.round(identificacion.confianza * (identificacion.confianza <= 1 ? 100 : 1))
    : 0;
  const cuidados = analizada?.cuidados?.length ? analizada.cuidados : [ficha.cuidados];
  // Sin resultado de la IA (analizando, error o foto sin mascota) la ficha local sirve de respaldo.
  const mostrarFichaLocal = !identificacion?.esMascota;

  const etiqueta = visita
    ? visita.clase === 'Nada'
      ? 'Sin animal'
      : `${visita.clase} detectado`
    : analizada
      ? analizada.especie
      : 'Foto capturada';

  const guardar = async () => {
    if (!mascota || !foto) return;
    setGuardando(true);
    try {
      await guardarExtrasMascota(mascota.id, { fotoUri: foto });
      router.replace(`/mascota/${mascota.id}`);
    } finally {
      setGuardando(false);
    }
  };

  const guardarRaza = async () => {
    if (!mascota || !analizada?.raza) return;
    setGuardandoRaza(true);
    try {
      await guardarExtrasMascota(mascota.id, { raza: analizada.raza });
      setRazaGuardada(true);
    } finally {
      setGuardandoRaza(false);
    }
  };

  const irACamara = () => router.navigate('/camara');

  return (
    <Screen fondo={colors.bg} contenido={styles.contenido}>
      <CabeceraTitulo titulo="Resultado" />

      <View style={styles.imagen}>
        {mostrada ? (
          <Image source={{ uri: mostrada }} style={StyleSheet.absoluteFill} contentFit="cover" />
        ) : (
          <MaterialCommunityIcons name="paw-outline" size={56} color={colors.subtle} />
        )}
        <View style={styles.etiqueta}>
          <Text style={styles.etiquetaTexto}>{etiqueta}</Text>
        </View>
      </View>

      {cargando ? <Cargador /> : null}
      <TextoError mensaje={error} />

      {foto && analizando ? (
        <View style={styles.tarjeta} accessibilityRole="progressbar" accessibilityLabel="Analizando la foto con Azure AI">
          <Cargador />
          <Text style={styles.analizando}>Analizando con IA…</Text>
        </View>
      ) : null}

      {foto && !analizando && errorAnalisis ? (
        <View style={styles.tarjeta} accessibilityRole="alert">
          <View style={styles.estadoFila}>
            <MaterialCommunityIcons name="cloud-off-outline" size={26} color={colors.muted} />
            <Text style={styles.estadoTitulo}>{errorAnalisis}</Text>
          </View>
          <Text style={styles.nota}>Puedes reintentar el análisis o revisar la ficha de abajo.</Text>
          <BotonTarjeta texto="Reintentar" onPress={reintentar} />
        </View>
      ) : null}

      {foto && !analizando && identificacion && !identificacion.esMascota ? (
        <View style={styles.tarjeta} accessibilityRole="alert">
          <View style={styles.estadoFila}>
            <MaterialCommunityIcons name="paw-off-outline" size={26} color={colors.muted} />
            <Text style={styles.estadoTitulo}>No encontramos un perro o gato en la foto</Text>
          </View>
          <Text style={styles.nota}>Intenta con una foto donde se vea bien la cara del animal.</Text>
          <BotonTarjeta texto="Tomar otra" onPress={irACamara} />
        </View>
      ) : null}

      {analizada ? (
        <>
          <View style={styles.tarjeta}>
            <View style={styles.filaTitulo}>
              <Text style={styles.titulo} numberOfLines={2}>
                {analizada.raza ?? 'Mestizo'}
              </Text>
              <Text style={styles.porcentaje}>{confianzaIa} %</Text>
            </View>
            <Text style={styles.nota}>
              {analizada.especie}
              {analizada.tamano ? ` · ${analizada.tamano}` : ''}
            </Text>
            <View accessible accessibilityLabel={`Confianza del análisis: ${confianzaIa} por ciento`}>
              <Barra valor={confianzaIa} color={colors.text} alto={9} style={{ marginTop: 14 }} />
            </View>
            <Text style={styles.iaEtiqueta}>Identificado con Azure AI</Text>
            {mascota && analizada.raza ? (
              <BotonTarjeta
                texto={razaGuardada ? 'Raza guardada en el perfil' : 'Guardar raza en el perfil'}
                onPress={guardarRaza}
                deshabilitado={razaGuardada || guardandoRaza}
              />
            ) : null}
          </View>

          <Text style={styles.seccion}>Sobre la raza</Text>
          <View style={styles.rejilla}>
            <Dato titulo="Alimentación" valor={analizada.alimentacion || ficha.alimentacion} />
            <Dato titulo="Hábitat" valor={analizada.habitat || ficha.habitat} />
            <Dato titulo="Tamaño" valor={analizada.tamano ?? ficha.tamano} />
            <Dato titulo="Temperamento" valor={analizada.temperamento || ficha.temperamento} />
          </View>

          <Text style={styles.seccion}>Cuidados</Text>
          <View style={styles.tarjeta}>
            {cuidados.map((c, i) => (
              <View key={`${i}-${c}`} style={styles.cuidado}>
                <MaterialCommunityIcons name="paw" size={14} color={colors.muted} />
                <Text style={styles.cuidadoTexto}>{c}</Text>
              </View>
            ))}
          </View>
        </>
      ) : null}

      {/* Modo alimentador: la visita que identificó el alimentador (sin Azure AI). */}
      {visita ? (
        <View style={styles.tarjeta}>
          <View style={styles.filaTitulo}>
            <Text style={styles.titulo} numberOfLines={2}>
              {mascota ? (raza ? `${mascota.nombre} · ${raza}` : mascota.nombre) : visita.clase}
            </Text>
            <Text style={styles.porcentaje}>{confianzaVisita} %</Text>
          </View>
          <Barra valor={confianzaVisita} color={colors.text} alto={9} style={{ marginTop: 14 }} />
          <Text style={styles.nota}>
            Confianza del resultado · {fechaCorta(visita.iniciadaEn)}, {horaDeFecha(visita.iniciadaEn)} · comió{' '}
            {Math.round(visita.consumidoG)} g de {Math.round(visita.dispensadoG)} g
          </Text>
        </View>
      ) : null}

      {foto && !visita ? (
        <View style={styles.tarjeta}>
          <Text style={styles.titulo}>{mascota ? mascota.nombre : '¿Quién es?'}</Text>
          <Text style={styles.nota}>
            Elige a qué mascota pertenece la foto. El alimentador la identifica por su cuenta en cada visita.
          </Text>
          <View style={styles.chips}>
            {mascotas.map((m) => (
              <Pressable
                key={m.id}
                onPress={() => setElegidaId(m.id)}
                style={[styles.chip, m.id === elegidaId && styles.chipActivo]}
                accessibilityRole="button"
                accessibilityLabel={`Elegir a ${m.nombre}`}
                accessibilityState={{ selected: m.id === elegidaId }}>
                <Text style={[styles.chipTexto, m.id === elegidaId && { color: colors.white }]}>{m.nombre}</Text>
              </Pressable>
            ))}
          </View>
        </View>
      ) : null}

      {mostrarFichaLocal ? (
        <>
          <Text style={styles.seccion}>Ficha de la raza</Text>
          <View style={styles.rejilla}>
            <Dato
              titulo="Alimentación"
              valor={mascota && !visita ? `${Math.round(mascota.gramosPorDiaRecomendados)} g al día en ${mascota.comidasPorDia} comidas` : ficha.alimentacion}
            />
            <Dato titulo="Hábitat" valor={ficha.habitat} />
            <Dato titulo="Tamaño" valor={ficha.tamano} />
            <Dato titulo="Esperanza de vida" valor={ficha.esperanzaVida} />
            <Dato titulo="Temperamento" valor={ficha.temperamento} />
            <Dato titulo="Cuidados básicos" valor={ficha.cuidados} />
          </View>
        </>
      ) : null}

      <View style={styles.botones}>
        {foto ? (
          <Pressable
            onPress={guardar}
            disabled={!mascota || guardando}
            style={[styles.principal, (!mascota || guardando) && { opacity: 0.5 }]}
            accessibilityRole="button"
            accessibilityLabel="Guardar la foto en mi mascota"
            accessibilityState={{ disabled: !mascota || guardando }}>
            <Text style={styles.principalTexto}>{guardando ? 'Guardando…' : 'Guardar en mi mascota'}</Text>
          </Pressable>
        ) : (
          <Pressable onPress={() => router.navigate('/historial')} style={styles.principal} accessibilityRole="button">
            <Text style={styles.principalTexto}>Ver historial</Text>
          </Pressable>
        )}
        <Pressable onPress={irACamara} style={styles.secundario} accessibilityRole="button">
          <Text style={styles.secundarioTexto}>Tomar otra foto</Text>
        </Pressable>
      </View>
    </Screen>
  );
}

const styles = StyleSheet.create({
  contenido: { paddingBottom: 24 },
  imagen: {
    height: 200,
    marginHorizontal: 20,
    borderRadius: 32,
    backgroundColor: colors.chip,
    alignItems: 'center',
    justifyContent: 'center',
    overflow: 'hidden',
  },
  etiqueta: {
    position: 'absolute',
    top: 14,
    left: 14,
    backgroundColor: colors.card,
    borderRadius: 14,
    paddingHorizontal: 12,
    paddingVertical: 5,
  },
  etiquetaTexto: { fontFamily: fonts.jakartaSemibold, fontSize: 13, color: colors.white },
  tarjeta: {
    backgroundColor: colors.white,
    borderRadius: 24,
    borderWidth: 1,
    borderColor: colors.borderSoft,
    marginHorizontal: 20,
    marginTop: 18,
    padding: 20,
  },
  filaTitulo: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 10 },
  titulo: { flex: 1, fontFamily: fonts.jakartaBold, fontSize: 24, color: colors.text, letterSpacing: -0.5 },
  porcentaje: { fontFamily: fonts.jakartaBold, fontSize: 20, color: colors.text },
  nota: { fontFamily: fonts.jakarta, fontSize: 13, lineHeight: 17, color: colors.muted, marginTop: 10 },
  analizando: { fontFamily: fonts.jakartaSemibold, fontSize: 15, color: colors.text, textAlign: 'center' },
  estadoFila: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  estadoTitulo: { flex: 1, fontFamily: fonts.jakartaBold, fontSize: 16, lineHeight: 21, color: colors.text },
  iaEtiqueta: { fontFamily: fonts.jakarta, fontSize: 12, color: colors.subtle, marginTop: 12 },
  botonTarjeta: {
    marginTop: 14,
    minHeight: 44,
    borderRadius: 14,
    borderWidth: 1,
    borderColor: colors.border,
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: 16,
    paddingVertical: 10,
  },
  botonTarjetaTexto: { fontFamily: fonts.jakartaSemibold, fontSize: 14, color: colors.text },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8, marginTop: 12 },
  chip: {
    borderWidth: 1,
    borderColor: colors.border,
    borderRadius: 14,
    paddingHorizontal: 14,
    paddingVertical: 10,
    minHeight: 44,
    justifyContent: 'center',
  },
  chipActivo: { backgroundColor: colors.camButton, borderColor: colors.camButton },
  chipTexto: { fontFamily: fonts.jakartaSemibold, fontSize: 14, color: colors.text },
  seccion: { fontFamily: fonts.jakartaBold, fontSize: 17, color: colors.text, marginHorizontal: 20, marginTop: 24, marginBottom: 12 },
  rejilla: { flexDirection: 'row', flexWrap: 'wrap', gap: 10, paddingHorizontal: 20 },
  dato: {
    flexGrow: 1,
    flexBasis: '45%',
    backgroundColor: colors.white,
    borderRadius: 16,
    borderWidth: 1,
    borderColor: colors.borderSoft,
    padding: 14,
    gap: 4,
  },
  datoTitulo: { fontFamily: fonts.jakarta, fontSize: 12, color: colors.muted },
  datoValor: { fontFamily: fonts.jakartaBold, fontSize: 14, lineHeight: 18, color: colors.text },
  cuidado: { flexDirection: 'row', alignItems: 'flex-start', gap: 8, marginTop: 6 },
  cuidadoTexto: { flex: 1, fontFamily: fonts.jakarta, fontSize: 13, lineHeight: 18, color: colors.text },
  botones: { paddingHorizontal: 20, marginTop: 28, gap: 10 },
  principal: { backgroundColor: colors.primary, borderRadius: 20, height: 54, alignItems: 'center', justifyContent: 'center' },
  principalTexto: { fontFamily: fonts.jakartaBold, fontSize: 16, color: colors.white },
  secundario: {
    backgroundColor: colors.white,
    borderRadius: 20,
    height: 50,
    borderWidth: 1,
    borderColor: colors.borderSoft,
    alignItems: 'center',
    justifyContent: 'center',
  },
  secundarioTexto: { fontFamily: fonts.jakartaSemibold, fontSize: 15, color: colors.text },
});
