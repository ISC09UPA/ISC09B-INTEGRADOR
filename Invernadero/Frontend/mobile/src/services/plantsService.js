/**
 * Servicio de plantas: listado, creación y selección de la planta activa.
 */
import { api } from './api';

/** Lista las plantas registradas y la planta activa actual. */
export function listarPlantas() {
  return api.get('/api/plants');
}

/** Define la planta activa (la que se muestra en la pestaña Planta). */
export function activarPlanta(id) {
  return api.patch('/api/plants/active', { id });
}

/** Obtiene el dispositivo Raspberry Pi vinculado. */
export function obtenerDispositivo() {
  return api.get('/api/plants/device');
}
