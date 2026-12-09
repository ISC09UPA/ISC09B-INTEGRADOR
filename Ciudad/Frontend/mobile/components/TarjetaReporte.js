import { View, Text, Image, TouchableOpacity, StyleSheet } from 'react-native';
import Tarjeta from './Tarjeta';
import { urlImagen } from '../api/client';
import { colores } from '../constants/theme';

// Un reporte ciudadano en una lista (administrador y ciudadano)
export default function TarjetaReporte({ reporte: r, onPress, mostrarUsuario = false }) {
  return (
    <TouchableOpacity activeOpacity={0.8} onPress={onPress} disabled={!onPress}>
      <Tarjeta style={styles.fila}>
        {r.fotoUrl ? <Image source={{ uri: urlImagen(r.fotoUrl) }} style={styles.foto} /> : <View style={styles.foto} />}
        <View style={{ flex: 1 }}>
          <Text style={styles.titulo}>{r.tipoIncidente}</Text>
          <Text style={styles.sub}>
            {r.clasificacion} · {r.confianza}%{mostrarUsuario && r.usuario ? ` · ${r.usuario}` : ''}
          </Text>
          <Text style={styles.sub}>
            {r.folio} · {r.fechaTexto || r.hora} · <Text style={styles.estado}>{r.estadoTexto}</Text>
          </Text>
        </View>
      </Tarjeta>
    </TouchableOpacity>
  );
}

const styles = StyleSheet.create({
  fila: { flexDirection: 'row', gap: 12, alignItems: 'center' },
  foto: { width: 60, height: 60, borderRadius: 10, backgroundColor: colores.tarjeta2 },
  titulo: { color: colores.texto, fontWeight: '700', fontSize: 14 },
  sub: { color: colores.gris, fontSize: 12, marginTop: 2 },
  estado: { color: colores.texto, fontWeight: '600' },
});
