/**
 * Cliente de red real (fetch) hacia el backend .NET.
 *
 * Toda la app consume datos a través de `api.get/post/patch/delete/upload`.
 * Este archivo sustituyó al cliente mock en memoria; las pantallas y los
 * servicios siguen usando la misma firma.
 */
import { API_BASE_URL } from '../config';

/** Token JWT actual; se fija desde authService al iniciar/restaurar sesión. */
let authToken = null;

/** Establece (o limpia, con null) el token que se envía como Bearer. */
export function setToken(token) {
  authToken = token;
}

/** Error tipado de la API; conserva el mensaje para mostrarlo al usuario. */
export class ApiError extends Error {
  constructor(mensaje, codigo = 'API_ERROR') {
    super(mensaje);
    this.name = 'ApiError';
    this.codigo = codigo;
  }
}

/** Serializa los parámetros de query string (omite valores nulos/undefined). */
function construirQuery(params) {
  if (!params) return '';
  const partes = Object.entries(params)
    .filter(([, v]) => v !== undefined && v !== null)
    .map(([clave, valor]) => `${encodeURIComponent(clave)}=${encodeURIComponent(valor)}`);
  return partes.length ? `?${partes.join('&')}` : '';
}

/** Extrae el mensaje legible de una respuesta de error. */
function mensajeDeError(datos, status) {
  if (typeof datos === 'string' && datos) return datos;
  if (datos && typeof datos === 'object') {
    if (datos.mensaje) return datos.mensaje;
    if (datos.message) return datos.message;
    if (datos.title) return datos.title;
  }
  return `Error ${status}`;
}

/**
 * Núcleo del transporte: llama a `fetch` contra el backend.
 * `body` puede ser un objeto (se serializa a JSON) o un FormData (multipart).
 */
async function request(metodo, ruta, { body, params } = {}) {
  const url = `${API_BASE_URL}${ruta}${construirQuery(params)}`;
  const headers = { Accept: 'application/json' };

  let contenido;
  if (body instanceof FormData) {
    contenido = body; // fetch fija Content-Type con el boundary automáticamente
  } else if (body !== undefined && body !== null) {
    headers['Content-Type'] = 'application/json';
    contenido = JSON.stringify(body);
  }

  if (authToken) {
    headers.Authorization = `Bearer ${authToken}`;
  }

  let respuesta;
  try {
    respuesta = await fetch(url, { method: metodo, headers, body: contenido });
  } catch {
    throw new ApiError('No se pudo conectar con el servidor. Inténtalo de nuevo.', 'SIN_CONEXION');
  }

  const texto = await respuesta.text();
  let datos = null;
  if (texto) {
    try {
      datos = JSON.parse(texto);
    } catch {
      datos = texto;
    }
  }

  if (!respuesta.ok) {
    throw new ApiError(mensajeDeError(datos, respuesta.status), `HTTP_${respuesta.status}`);
  }

  return datos;
}

/** API pública usada por los servicios. */
export const api = {
  get: (ruta, params) => request('GET', ruta, { params }),
  post: (ruta, body) => request('POST', ruta, { body }),
  patch: (ruta, body) => request('PATCH', ruta, { body }),
  delete: (ruta, params) => request('DELETE', ruta, { params }),
  upload: (ruta, formData) => request('POST', ruta, { body: formData }),
};
