/**
 * Servicio de galería: fotos de seguimiento del cultivo.
 * Lista las fotos del Blob Storage (con URL real), toma una nueva foto
 * (cámara del teléfono) y la sube al backend, y elimina fotos.
 */
import * as ImagePicker from 'expo-image-picker';
import { API_BASE_URL } from '../config';
import { api, ApiError } from './api';

/** Convierte una URL relativa del backend en absoluta. */
function conUrlAbsoluta(url) {
  if (!url) return url;
  return url.startsWith('http') ? url : `${API_BASE_URL}${url}`;
}

/** Añade la URL absoluta a una foto (o fotoPlanta). */
function normalizarFoto(foto) {
  if (!foto) return foto;
  return { ...foto, url: conUrlAbsoluta(foto.url) };
}

/** Obtiene las fotos de la galería y la foto más reciente de la planta. */
export async function listarFotos() {
  const datos = await api.get('/api/images');
  return {
    fotos: (datos.fotos || []).map(normalizarFoto),
    fotoPlanta: normalizarFoto(datos.fotoPlanta),
  };
}

/**
 * Toma una nueva foto con la cámara del teléfono y la sube al backend.
 * Devuelve `{ foto, fotoPlanta }` con la URL real del blob.
 */
export async function agregarFoto() {
  const permiso = await ImagePicker.requestCameraPermissionsAsync();
  if (!permiso.granted) {
    throw new ApiError('Permiso de cámara denegado.', 'PERMISO_CAMARA');
  }

  const resultado = await ImagePicker.launchCameraAsync({ quality: 0.8 });
  if (resultado.canceled) {
    throw new ApiError('Captura cancelada.', 'CAPTURA_CANCELADA');
  }

  const asset = resultado.assets[0];
  const nombre = asset.fileName || `foto_${Date.now()}.jpg`;
  const tipo = asset.mimeType || 'image/jpeg';

  const formData = new FormData();
  formData.append('file', { uri: asset.uri, name: nombre, type: tipo });

  const respuesta = await api.upload('/api/images/upload', formData);

  const url = conUrlAbsoluta(respuesta.url);
  const hora = new Date().toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit' });
  const foto = { id: respuesta.blobName, etiqueta: 'Hoy', url, color: '#5E9B47' };
  const fotoPlanta = { etiqueta: `Hoy, ${hora}`, url, color: foto.color };

  return { foto, fotoPlanta };
}

/** Elimina una foto de la galería (por blobName). */
export function eliminarFoto(id) {
  return api.delete(`/api/images/${id}`);
}
