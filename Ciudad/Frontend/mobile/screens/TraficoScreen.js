import { useState, useCallback } from 'react';
import { View, Text, StyleSheet } from 'react-native';
import { useFocusEffect } from '@react-navigation/native';
import Pantalla from '../components/Pantalla';
import Encabezado from '../components/Encabezado';
import Tarjeta from '../components/Tarjeta';
import Crucero from '../components/Crucero';
import Vacio from '../components/Vacio';
import { useAuth } from '../context/AuthContext';
import { getTrafico } from '../services/cruceService';
import { getPrediccion } from '../services/estadisticasService';
import { mensajeError } from '../api/client';
import { colores, colorNivel, colorSemaforo } from '../constants/theme';
import { soloMaqueta, nombreCalle } from '../constants/maqueta';

// Ciudadano: tráfico del cruce en tiempo real y predicción de la próxima hora
export default function TraficoScreen() {
  const { usuario } = useAuth();
  const [trafico, setTrafico] = useState(null);
  const [prediccion, setPrediccion] = useState(null);
  const [error, setError] = useState('');

  async function cargar() {
    try {
      const [t, p] = await Promise.all([getTrafico(), getPrediccion()]);
      setTrafico(t);
      setPrediccion(p);
      setError('');
    } catch (err) {
      setError(mensajeError(err, 'No se pudo cargar el tráfico'));
    }
  }

  useFocusEffect(
    useCallback(() => {
      cargar();
      const id = setInterval(cargar, 5000);
      return () => clearInterval(id);
    }, [])
  );

  return (
    <Pantalla error={error} onRefrescar={cargar}>
      <Encabezado titulo="Tráfico" subtitulo={`Hola, ${usuario.nombre.split(' ')[0]}`} />

      {!trafico && !error && <Vacio cargando />}

      {trafico && (
        <>
          <Tarjeta style={styles.estado}>
            <View style={[styles.punto, { backgroundColor: colorSemaforo[trafico.color] || colores.gris }]} />
            <Text style={styles.estadoTexto}>{trafico.estado}</Text>
            <Text style={styles.nota}>{trafico.hora}</Text>
          </Tarjeta>

          {trafico.emergencia && <Text style={styles.aviso}>Vehículo de emergencia cruzando. Precaución.</Text>}

          <Tarjeta style={{ padding: 8 }}>
            <Crucero carriles={soloMaqueta(trafico.carriles)} modo="ciudadano" emergencia={trafico.emergencia} />
          </Tarjeta>

          <Tarjeta style={{ paddingVertical: 6 }}>
            {soloMaqueta(trafico.carriles).map((c, i) => (
              <View key={c.nombre} style={[styles.carril, i > 0 && styles.separador]}>
                <View style={[styles.punto, { backgroundColor: colorNivel[c.nivelDensidad] || colores.gris }]} />
                <Text style={styles.nombre}>{nombreCalle(c.nombre)}</Text>
                <Text style={styles.nota}>{c.nivelDensidad} · {c.vehiculos} veh.</Text>
                <Text style={styles.espera}>{c.espera}</Text>
              </View>
            ))}
          </Tarjeta>
        </>
      )}

      {prediccion && (
        <Tarjeta>
          <Text style={styles.nota}>Próxima hora</Text>
          <Text style={styles.prediccion}>Congestión {prediccion.nivel.toLowerCase()} · {prediccion.porcentaje}%</Text>
          <Text style={styles.mejor}>Mejor momento para pasar: {prediccion.mejorMomento}</Text>
          <Text style={styles.nota}>{prediccion.ahorro}</Text>
          <View style={styles.horas}>
            {prediccion.horas.map((h) => (
              <View key={h.hora} style={styles.hora}>
                <Text style={styles.nota}>{h.hora}</Text>
                <Text style={styles.horaValor}>{h.porcentaje}%</Text>
              </View>
            ))}
          </View>
        </Tarjeta>
      )}
    </Pantalla>
  );
}

const styles = StyleSheet.create({
  estado: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  estadoTexto: { flex: 1, color: colores.texto, fontSize: 18, fontWeight: '700' },
  punto: { width: 12, height: 12, borderRadius: 6 },
  aviso: {
    color: colores.texto,
    backgroundColor: colores.tarjeta2,
    borderLeftWidth: 3,
    borderLeftColor: colores.rojo,
    borderRadius: 8,
    padding: 10,
    marginBottom: 12,
    fontWeight: '600',
  },
  carril: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 10 },
  separador: { borderTopWidth: 1, borderTopColor: colores.linea },
  nombre: { flex: 1, color: colores.texto, fontWeight: '700', fontSize: 15 },
  espera: { color: colores.texto, fontWeight: '700', minWidth: 44, textAlign: 'right' },
  nota: { color: colores.gris, fontSize: 12, marginTop: 2 },
  prediccion: { color: colores.texto, fontSize: 20, fontWeight: '700', marginTop: 2 },
  mejor: { color: colores.texto, fontSize: 14, marginTop: 10 },
  horas: { flexDirection: 'row', gap: 8, marginTop: 12 },
  hora: { flex: 1, alignItems: 'center', backgroundColor: colores.tarjeta2, borderRadius: 10, paddingVertical: 10 },
  horaValor: { color: colores.texto, fontWeight: '700', fontSize: 15, marginTop: 2 },
});
