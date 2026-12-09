import { useState, useCallback } from 'react';
import { View, Text, StyleSheet } from 'react-native';
import { useFocusEffect } from '@react-navigation/native';
import Pantalla from '../components/Pantalla';
import Encabezado from '../components/Encabezado';
import Tarjeta from '../components/Tarjeta';
import BarrasGrafica from '../components/BarrasGrafica';
import Segmentado from '../components/Segmentado';
import Vacio from '../components/Vacio';
import { getFlujo, getPrediccion, getComparativo, getRelacion } from '../services/estadisticasService';
import { mensajeError } from '../api/client';
import { colores } from '../constants/theme';
import { CALLES, nombreCalle, filtrarSeriesPorCalle } from '../constants/maqueta';

const OPCIONES = [
  { valor: 'flujo', texto: 'Flujo' },
  { valor: 'prediccion', texto: 'Predicción' },
  { valor: 'comparativo', texto: 'Comparativo' },
  { valor: 'relacion', texto: 'Relación' },
];

const GRIS_FIJO = '#6b6b6b';

function Cifra({ titulo, valor, detalle }) {
  return (
    <>
      <Text style={styles.titulo}>{titulo}</Text>
      <Text style={styles.cifra}>{valor}</Text>
      {!!detalle && <Text style={styles.nota}>{detalle}</Text>}
    </>
  );
}

function Leyenda({ items }) {
  return (
    <View style={styles.leyenda}>
      {items.map(([color, texto]) => (
        <View key={texto} style={styles.leyendaItem}>
          <View style={[styles.cuadro, { backgroundColor: color }]} />
          <Text style={styles.nota}>{texto}</Text>
        </View>
      ))}
    </View>
  );
}

// Administrador: flujo por hora, predicción, comparativo fijo vs adaptativo y relación entre calles
export default function EstadisticasScreen() {
  const [vista, setVista] = useState('flujo');
  const [datos, setDatos] = useState(null);
  const [error, setError] = useState('');

  async function cargar() {
    try {
      const [flujo, prediccion, comparativo, relacion] = await Promise.all([getFlujo(), getPrediccion(), getComparativo(), getRelacion()]);
      setDatos({ flujo, prediccion, comparativo, relacion });
      setError('');
    } catch (err) {
      setError(mensajeError(err, 'No se pudieron cargar las estadísticas'));
    }
  }

  useFocusEffect(
    useCallback(() => {
      cargar();
      const id = setInterval(cargar, 30000);
      return () => clearInterval(id);
    }, [])
  );

  const { flujo, prediccion, comparativo, relacion } = datos || {};

  return (
    <Pantalla error={error} onRefrescar={cargar}>
      <Encabezado titulo="Estadísticas" />
      <Segmentado opciones={OPCIONES} valor={vista} onCambiar={setVista} />

      {!datos && !error && <Vacio cargando />}

      {vista === 'flujo' && flujo && (
        <Tarjeta>
          <Cifra
            titulo="Flujo vehicular por hora (24 h)"
            valor={flujo.total.toLocaleString('es-MX')}
            detalle={`vehículos · ${flujo.promedioPorHora}/h en promedio · ${flujo.variacion >= 0 ? '+' : ''}${flujo.variacion}% vs. las 24 h anteriores`}
          />
          <BarrasGrafica etiquetas={flujo.etiquetas} valores={flujo.valores} />
          <Text style={styles.dato}>Hora pico: {flujo.horaPico}</Text>
          <Text style={styles.dato}>Por calle: {flujo.porCarril.filter((c) => CALLES[c.nombre]).map((c) => `${nombreCalle(c.nombre)} ${c.vehiculos}`).join(' · ')}</Text>
        </Tarjeta>
      )}

      {vista === 'prediccion' && prediccion && (
        <Tarjeta>
          <Cifra titulo="Congestión en la próxima hora" valor={`${prediccion.nivel} · ${prediccion.porcentaje}%`} detalle={prediccion.metodo} />
          <BarrasGrafica etiquetas={prediccion.horas.map((h) => h.hora)} valores={prediccion.horas.map((h) => h.porcentaje)} />
          <Text style={styles.dato}>Mejor momento para transitar: {prediccion.mejorMomento}</Text>
          <Text style={styles.nota}>{prediccion.ahorro}</Text>
        </Tarjeta>
      )}

      {vista === 'comparativo' && comparativo && (
        <Tarjeta>
          <Cifra
            titulo="Tiempo de espera con modo adaptativo (7 días)"
            valor={`${comparativo.mejoraPorcentaje > 0 ? '−' : ''}${Math.abs(comparativo.mejoraPorcentaje)}%`}
            detalle={`Fijo ${comparativo.esperaPromedioFijo} s · Adaptativo ${comparativo.esperaPromedioAdaptativo} s en promedio`}
          />
          {(() => {
            const [etq, adap, fijo] = filtrarSeriesPorCalle(comparativo.etiquetas, comparativo.esperaAdaptativo, comparativo.esperaFijo);
            return <BarrasGrafica etiquetas={etq} valores={adap} valores2={fijo} color2={GRIS_FIJO} />;
          })()}
          <Leyenda items={[[GRIS_FIJO, 'Modo fijo'], [colores.claro, 'Adaptativo']]} />
          <Text style={styles.nota}>Espera promedio por calle, en segundos.</Text>
        </Tarjeta>
      )}

      {vista === 'relacion' && relacion && (
        <Tarjeta>
          <Cifra titulo="Relación volumen – tiempo de espera" valor={`r = ${relacion.correlacion.toFixed(2)}`} detalle={relacion.interpretacion} />
          <BarrasGrafica etiquetas={relacion.etiquetas} valores={relacion.norteSur} valores2={relacion.esteOeste} color2={GRIS_FIJO} />
          <Leyenda items={[[colores.claro, 'Calle 1'], [GRIS_FIJO, 'Calle 2']]} />
          <Text style={styles.dato}>{relacion.calleDominante}</Text>
          <Text style={styles.nota}>Cada 10 vehículos más por hora suman ~{relacion.segundosExtraPor10Vehiculos} s de espera.</Text>
        </Tarjeta>
      )}
    </Pantalla>
  );
}

const styles = StyleSheet.create({
  titulo: { color: colores.gris, fontSize: 13 },
  cifra: { color: colores.texto, fontSize: 30, fontWeight: '700', marginVertical: 2 },
  nota: { color: colores.gris, fontSize: 12, marginTop: 4 },
  dato: { color: colores.texto, fontSize: 13, marginTop: 12 },
  leyenda: { flexDirection: 'row', gap: 16, marginTop: 10 },
  leyendaItem: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  cuadro: { width: 10, height: 10, borderRadius: 2, marginTop: 4 },
});
