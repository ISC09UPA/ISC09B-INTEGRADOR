import axios from 'axios';
import { Platform } from 'react-native';
import Constants from 'expo-constants';

// ============================================================================
// Direcciones de la API
// ----------------------------------------------------------------------------
// LOCAL (por defecto): la app usa la IP de la PC donde corre Expo (la misma que
// aparece en el código QR) y el backend "todo en uno" en el puerto 5116.
// Así funciona igual en web, emulador y celular físico sin cambiar código.
//
// AZURE: se configuran en el archivo .env (ver .env.example):
//   EXPO_PUBLIC_API_USUARIOS_URL=https://ciudad-inteligente-usuarios.azurewebsites.net
//   EXPO_PUBLIC_API_ALERTAS_URL=https://ciudad-inteligente-alertas.azurewebsites.net
//
// INTERRUPTOR en .env:  EXPO_PUBLIC_SERVIDOR=local  -> backend de Visual Studio en la PC
//                       EXPO_PUBLIC_SERVIDOR=azure  -> las URLs de Azure de arriba
// (después de cambiarlo: npx expo start -c)
// ============================================================================
function hostDesarrollo() {
  const hostUri = Constants.expoConfig?.hostUri;          // ej. "192.168.1.50:8081"
  if (hostUri && !hostUri.includes('exp.direct')) return hostUri.split(':')[0];
  if (Platform.OS === 'web' && typeof window !== 'undefined') return window.location.hostname || 'localhost';
  return Platform.OS === 'android' ? '10.0.2.2' : 'localhost';
}

const URL_LOCAL = `http://${hostDesarrollo()}:5116`;
const ES_LOCAL = (process.env.EXPO_PUBLIC_SERVIDOR || '').trim().toLowerCase() === 'local';
const URL_AZURE_USUARIOS = ES_LOCAL ? '' : process.env.EXPO_PUBLIC_API_USUARIOS_URL;
const URL_AZURE_ALERTAS = ES_LOCAL ? '' : process.env.EXPO_PUBLIC_API_ALERTAS_URL;

// Microservicio de usuarios y dispositivos: login, cruce, cámara, estadísticas
export const URL_USUARIOS = (URL_AZURE_USUARIOS || process.env.EXPO_PUBLIC_API_URL || URL_LOCAL).replace(/\/$/, '');
// Microservicio de alertas e incidentes: alertas, reportes con foto, notificaciones
export const URL_ALERTAS = (URL_AZURE_ALERTAS || process.env.EXPO_PUBLIC_API_URL || URL_LOCAL).replace(/\/$/, '');

// ---------------------------------------------------------------------------
// Token JWT: lo pone AuthContext al iniciar sesión y se manda en cada petición
// ---------------------------------------------------------------------------
let tokenActual = null;
let alExpirarSesion = null;

export function establecerToken(token) {
  tokenActual = token;
}

export function alSesionExpirada(callback) {
  alExpirarSesion = callback;
}

function crearCliente(baseURL, timeout = 15000) {
  const cliente = axios.create({
    baseURL,
    // Azure SQL serverless puede tardar en despertar: se da margen
    timeout,
    headers: { 'Content-Type': 'application/json' },
  });

  cliente.interceptors.request.use((config) => {
    if (tokenActual) config.headers.Authorization = `Bearer ${tokenActual}`;
    return config;
  });

  cliente.interceptors.response.use(
    (respuesta) => respuesta,
    (error) => {
      const url = error.config?.url || '';
      // token vencido o inválido -> regresar al login (excepto en el propio login)
      if (error.response?.status === 401 && tokenActual && !url.includes('/Auth/') && alExpirarSesion) {
        alExpirarSesion();
      }
      return Promise.reject(error);
    }
  );

  return cliente;
}

export const apiUsuarios = crearCliente(URL_USUARIOS);
export const apiAlertas = crearCliente(URL_ALERTAS, 30000);   // subir fotos tarda más

// Las fotos se guardan en el backend (o en Blob Storage con enlace SAS)
export function urlImagen(ruta, base = URL_ALERTAS) {
  if (!ruta) return null;
  return ruta.startsWith('http') ? ruta : `${base}${ruta}`;
}

// Mensaje claro para mostrar al usuario
export function mensajeError(error, porDefecto = 'Ocurrió un error') {
  if (error?.response?.data?.mensaje) return error.response.data.mensaje;
  if (error?.response?.status === 403) return 'No tienes permiso para esta acción';
  if (error?.response?.status === 429) return 'Demasiados intentos. Espera un minuto.';
  if (error?.code === 'ECONNABORTED') return 'El servidor tardó demasiado en responder. Intenta de nuevo.';
  if (!error?.response) return `No se pudo conectar con el servidor (${URL_USUARIOS})`;
  return porDefecto;
}

export default apiUsuarios;
