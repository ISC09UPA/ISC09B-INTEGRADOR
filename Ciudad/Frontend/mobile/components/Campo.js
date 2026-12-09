import { useState } from 'react';
import { View, Text, TextInput, TouchableOpacity, StyleSheet } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { colores } from '../constants/theme';

// Campo de formulario con etiqueta, error y opción de mostrar la contraseña
export default function Campo({ etiqueta, error, secreto = false, style, ...props }) {
  const [oculto, setOculto] = useState(secreto);

  return (
    <View style={style}>
      {!!etiqueta && <Text style={styles.label}>{etiqueta}</Text>}
      <View style={[styles.caja, !!error && styles.cajaError]}>
        <TextInput style={styles.input} placeholderTextColor={colores.gris} secureTextEntry={oculto} autoCorrect={false} {...props} />
        {secreto && (
          <TouchableOpacity onPress={() => setOculto(!oculto)} accessibilityLabel="Mostrar contraseña">
            <Ionicons name={oculto ? 'eye-outline' : 'eye-off-outline'} size={20} color={colores.gris} />
          </TouchableOpacity>
        )}
      </View>
      {!!error && <Text style={styles.error}>{error}</Text>}
    </View>
  );
}

const styles = StyleSheet.create({
  label: { fontSize: 13, color: colores.gris, marginTop: 14, marginBottom: 6 },
  caja: {
    flexDirection: 'row',
    alignItems: 'center',
    borderRadius: 12,
    paddingHorizontal: 14,
    backgroundColor: colores.tarjeta,
    borderWidth: 1,
    borderColor: colores.tarjeta,
  },
  cajaError: { borderColor: colores.rojo },
  input: { flex: 1, paddingVertical: 12, fontSize: 15, color: colores.texto },
  error: { color: colores.rojo, fontSize: 12, marginTop: 4 },
});
