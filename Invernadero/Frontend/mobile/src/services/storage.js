/**
 * Persistencia local de la app (AsyncStorage).
 *
 * Guarda una instantánea de los datos relevantes del invernadero para que la
 * app funcione sin conexión y sobreviva a un reinicio. La sesión (token) sigue
 * guardándose en SecureStore vía authService; aquí solo se guardan datos.
 */
import AsyncStorage from '@react-native-async-storage/async-storage';

const CLAVE_DATOS = 'invernadero.datos';

/** Guarda un objeto JSON de forma segura (no lanza si falla). */
export async function guardarDatos(datos) {
  try {
    await AsyncStorage.setItem(CLAVE_DATOS, JSON.stringify(datos));
  } catch {
    // La persistencia es best-effort; no debe romper la app.
  }
}

/** Lee la instantánea guardada (o null si no existe / no se puede leer). */
export async function leerDatos() {
  try {
    const valor = await AsyncStorage.getItem(CLAVE_DATOS);
    return valor ? JSON.parse(valor) : null;
  } catch {
    return null;
  }
}

/** Elimina la instantánea local (p. ej. al cerrar sesión). */
export async function limpiarDatos() {
  try {
    await AsyncStorage.removeItem(CLAVE_DATOS);
  } catch {
    // best-effort
  }
}
