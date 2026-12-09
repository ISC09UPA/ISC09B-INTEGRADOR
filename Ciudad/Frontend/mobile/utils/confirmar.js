import { Alert, Platform } from 'react-native';

// Confirmación que funciona en web y en celular
export function confirmar(mensaje, textoAceptar, onAceptar, titulo = 'Confirmar') {
  if (Platform.OS === 'web') {
    if (window.confirm(mensaje)) onAceptar();
  } else {
    Alert.alert(titulo, mensaje, [
      { text: 'Cancelar', style: 'cancel' },
      { text: textoAceptar, style: 'destructive', onPress: onAceptar },
    ]);
  }
}

// Tiempo relativo legible: "hace 12 s", "hace 3 min"
export function haceTiempo(segundos) {
  if (segundos == null) return 'sin datos';
  if (segundos < 60) return `hace ${segundos} s`;
  if (segundos < 3600) return `hace ${Math.floor(segundos / 60)} min`;
  return `hace ${Math.floor(segundos / 3600)} h`;
}
