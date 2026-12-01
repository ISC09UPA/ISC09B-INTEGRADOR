/**
 * Servicio de alertas: listado y marcado como leídas.
 * Las alertas se derivan de las predicciones de riego (Azure ML) del backend.
 */
import { api } from './api';

/** Obtiene todas las alertas (leídas y sin leer). */
export function listarAlertas() {
  return api.get('/api/alerts');
}

/** Marca todas las alertas como leídas. */
export function marcarTodasLeidas() {
  return api.post('/api/alerts/read-all');
}
