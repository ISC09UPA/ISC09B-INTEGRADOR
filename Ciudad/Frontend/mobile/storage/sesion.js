import { Platform } from 'react-native';
import * as SecureStore from 'expo-secure-store';

// La sesión (token JWT) se guarda cifrada en el teléfono (Keychain / Keystore).
// En la versión web se usa localStorage.
const CLAVE = 'crucesmart.sesion';

export async function guardarSesion(sesion) {
  const texto = JSON.stringify(sesion);
  if (Platform.OS === 'web') {
    window.localStorage.setItem(CLAVE, texto);
  } else {
    await SecureStore.setItemAsync(CLAVE, texto);
  }
}

export async function leerSesion() {
  try {
    const texto = Platform.OS === 'web' ? window.localStorage.getItem(CLAVE) : await SecureStore.getItemAsync(CLAVE);
    return texto ? JSON.parse(texto) : null;
  } catch {
    return null;
  }
}

export async function borrarSesion() {
  try {
    if (Platform.OS === 'web') window.localStorage.removeItem(CLAVE);
    else await SecureStore.deleteItemAsync(CLAVE);
  } catch {
    // nada que borrar
  }
}
