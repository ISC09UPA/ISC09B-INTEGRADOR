/**
 * Servicio de clasificación de imágenes (Custom Vision).
 * Los resultados se guardan en la tabla Clasificaciones del backend
 * (topTag / topProbability) y la app los rota cada 30 minutos.
 */
import { api } from './api';

/**
 * Obtiene las últimas clasificaciones de Custom Vision, más recientes primero.
 * @param {number} cantidad Número de registros a traer (default 24).
 */
export function obtenerClasificaciones(cantidad = 24) {
  return api.get('/api/images/classifications', { cantidad });
}
