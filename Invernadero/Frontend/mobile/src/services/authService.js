/**
 * Servicio de autenticación contra el backend real.
 * Maneja inicio de sesión, registro, restauración y cierre de sesión.
 * La sesión se persiste de forma segura (SecureStore; localStorage en web).
 */
import { Platform } from 'react-native';
import * as SecureStore from 'expo-secure-store';
import { api, setToken } from './api';

const CLAVE_SESION = 'invernadero.sesion';

/** Guarda la sesión en el almacén seguro del dispositivo. */
async function guardarSesion(sesion) {
  const valor = JSON.stringify(sesion);
  if (Platform.OS === 'web') {
    localStorage.setItem(CLAVE_SESION, valor);
    return;
  }
  await SecureStore.setItemAsync(CLAVE_SESION, valor);
}

/** Elimina la sesión guardada (cierre de sesión). */
async function eliminarSesion() {
  if (Platform.OS === 'web') {
    localStorage.removeItem(CLAVE_SESION);
    return;
  }
  await SecureStore.deleteItemAsync(CLAVE_SESION);
}

/** Deriva un nombre a partir de la parte local del correo. */
function derivarNombre(correo) {
  const nombre = (correo || '')
    .split('@')[0]
    .replace(/[._-]+/g, ' ')
    .trim()
    .split(' ')
    .map((parte) => parte.charAt(0).toUpperCase() + parte.slice(1))
    .join(' ');
  return nombre || 'Usuario';
}

/**
 * Convierte la respuesta del backend (`{ token, nombre, correo, expiracion }`)
 * a la forma que usa la app (`{ token, usuario: { ... } }`).
 */
function aSesion(respuesta) {
  const nombre = respuesta.nombre || derivarNombre(respuesta.correo);
  return {
    token: respuesta.token,
    usuario: {
      id: respuesta.id_Usuario ?? null,
      nombre,
      nombreCompleto: nombre,
      email: respuesta.correo,
      rol: respuesta.rol || 'Usuario',
    },
  };
}

/** Inicia sesión con correo y contraseña; persiste la sesión. */
export async function iniciarSesion(email, contrasena) {
  const respuesta = await api.post('/api/auth/login', { correo: email, contrasena });
  const sesion = aSesion(respuesta);
  setToken(sesion.token);
  await guardarSesion(sesion);
  return sesion;
}

/** Crea una cuenta nueva; responde con la sesión iniciada. */
export async function registrar({ email, contrasena }) {
  const respuesta = await api.post('/api/auth/registro', {
    correo: email,
    contrasena,
    nombre: derivarNombre(email),
  });
  const sesion = aSesion(respuesta);
  setToken(sesion.token);
  await guardarSesion(sesion);
  return sesion;
}

/** Restaura la sesión al abrir la app (o devuelve null si no existe). */
export async function restaurarSesion() {
  try {
    let valor = null;
    if (Platform.OS === 'web') {
      valor = localStorage.getItem(CLAVE_SESION);
    } else {
      valor = await SecureStore.getItemAsync(CLAVE_SESION);
    }
    const sesion = valor ? JSON.parse(valor) : null;
    if (sesion?.token) setToken(sesion.token);
    return sesion;
  } catch {
    return null;
  }
}

/** Cierra la sesión actual (borra el token y el almacén local). */
export async function cerrarSesion() {
  setToken(null);
  await eliminarSesion();
  return true;
}
