/**
 * Configuración de la app.
 *
 * Base URL del backend (.NET 10). El valor se elige automáticamente:
 *  1. `API_BASE_URL_MANUAL` si la defines (ej. IP fija de tu PC en la LAN).
 *  2. La IP del host de Expo (Constants.expoConfig.hostUri): en un
 *     dispositivo físico con Expo Go es la IP de la laptop, que es
 *     exactamente donde corre el backend → http://<ip>:5010.
 *  3. Valores por plataforma: Android → 10.0.2.2 (emulador), web/iOS →
 *     localhost.
 *
 * El backend debe escuchar en todas las interfaces
 * (http://0.0.0.0:5010, ver Backend/.../Properties/launchSettings.json).
 */
import { Platform } from 'react-native';
import Constants from 'expo-constants';

/** Pon aquí una URL fija para forzarla (ej. la IP de tu PC en la LAN). */
export const API_BASE_URL_MANUAL = 'https://backinvernadero-hkerhne2f5d3habz.eastus-01.azurewebsites.net';

const PUERTO_API = 5010;

const URL_POR_PLATAFORMA = {
  android: 'http://10.0.2.2:5010', // emulador Android → localhost del PC
  ios: 'http://localhost:5010',
  web: 'http://localhost:5010',
};

/** IP del host de Metro/Expo (ej. "192.168.1.50:8081" → "192.168.1.50"). */
function hostDeExpo() {
  try {
    const hostUri = Constants.expoConfig?.hostUri;
    return typeof hostUri === 'string' && hostUri
      ? hostUri.split(':')[0]
      : null;
  } catch {
    return null;
  }
}

export const API_BASE_URL =
  API_BASE_URL_MANUAL ||
  (hostDeExpo() ? `http://${hostDeExpo()}:${PUERTO_API}` : null) ||
  URL_POR_PLATAFORMA[Platform.OS] ||
  `http://localhost:${PUERTO_API}`;
