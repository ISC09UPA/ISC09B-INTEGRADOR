/**
 * Tarjeta «Análisis visual (IA)»: muestra los resultados de Custom Vision
 * guardados en la tabla Clasificaciones (topTag / topProbability).
 *
 * Rota automáticamente entre registros: cada 30 minutos se muestra el
 * siguiente registro de la lista, de forma consecutiva y cíclica. La ventana
 * se calcula con la hora del reloj (floor(now / 30 min) % total), por lo que
 * la rotación es estable aunque la app se cierre y vuelva a abrir.
 */
import React, { useEffect, useMemo, useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { colors, spacing, typography } from '../../theme';
import Card from './Card';
import IconBox from './IconBox';

/** Duración de cada ventana de rotación: 30 minutos. */
const VENTANA_MS = 30 * 60 * 1000;

/** Convierte un tag de Custom Vision en texto legible (ej. "planta_sana" -> "Planta sana"). */
function textoTag(tag) {
  if (!tag) return null;
  return tag
    .replace(/[_-]+/g, ' ')
    .trim()
    .replace(/\b\w/g, (c) => c.toUpperCase());
}

/** Formatea la fecha de la clasificación para mostrarla en la tarjeta. */
function formatearFecha(fecha) {
  if (!fecha) return '';
  const d = new Date(fecha);
  if (Number.isNaN(d.getTime())) return '';
  const opciones = { day: 'numeric', month: 'short' };
  const hoy = new Date();
  const mismoDia = d.toDateString() === hoy.toDateString();
  const fechaTexto = d.toLocaleDateString('es-MX', opciones);
  const horaTexto = d.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit' });
  return mismoDia ? `Hoy, ${horaTexto}` : `${fechaTexto}, ${horaTexto}`;
}

export default function ClassificationCard({ clasificaciones, style }) {
  // Ventana actual según el reloj; cambia cada 30 minutos.
  const [ventana, setVentana] = useState(() => Math.floor(Date.now() / VENTANA_MS));

  // Reprograma el cambio justo al terminar la ventana actual.
  useEffect(() => {
    const restante = VENTANA_MS - (Date.now() % VENTANA_MS);
    const timer = setTimeout(() => {
      setVentana(Math.floor(Date.now() / VENTANA_MS));
    }, restante + 250);
    return () => clearTimeout(timer);
  }, [ventana]);

  const total = clasificaciones?.length ?? 0;
  const actual = useMemo(() => {
    if (total === 0) return null;
    return clasificaciones[ventana % total];
  }, [clasificaciones, ventana, total]);

  if (total === 0) return null;

  const tag = textoTag(actual?.topTag);
  const porcentaje = typeof actual?.topProbability === 'number' ? actual.topProbability * 100 : null;
  const numeroRegistro = (ventana % total) + 1;

  return (
    <Card style={[styles.tarjeta, style]}>
      <View style={styles.encabezado}>
        <IconBox icon="camera" size={38} iconSize={18} bg={colors.primaryLight} color={colors.primaryDark} />
        <View style={styles.encabezadoTextos}>
          <Text style={styles.titulo}>Análisis visual (IA)</Text>
          <Text style={styles.subtitulo}>Clasificación Custom Vision · rota cada 30 min</Text>
        </View>
      </View>

      {tag ? (
        <View style={styles.cuerpo}>
          <Text style={styles.tag}>{tag}</Text>
          {porcentaje !== null ? (
            <Text style={styles.probabilidad}>Confianza: {porcentaje.toFixed(1)}%</Text>
          ) : null}
          <Text style={styles.meta}>
            Registro {numeroRegistro} de {total}
            {actual?.fecha ? ` · ${formatearFecha(actual.fecha)}` : ''}
          </Text>
        </View>
      ) : (
        <Text style={styles.sinDatos}>Sin análisis disponible para este registro.</Text>
      )}
    </Card>
  );
}

const styles = StyleSheet.create({
  tarjeta: {
    gap: spacing.md,
  },
  encabezado: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  encabezadoTextos: {
    flex: 1,
    gap: 2,
  },
  titulo: {
    ...typography.bodyBold,
    color: colors.textPrimary,
  },
  subtitulo: {
    ...typography.caption,
    color: colors.textSecondary,
  },
  cuerpo: {
    gap: spacing.xs,
  },
  tag: {
    ...typography.value,
    color: colors.primaryDark,
  },
  probabilidad: {
    ...typography.body,
    color: colors.textPrimary,
  },
  meta: {
    ...typography.micro,
    color: colors.textTertiary,
  },
  sinDatos: {
    ...typography.caption,
    color: colors.textSecondary,
  },
});
