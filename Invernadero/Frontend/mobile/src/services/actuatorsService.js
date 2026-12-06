/**
 * Servicio de actuadores: luz (lámpara).
 */
import { api } from './api';

/** Obtiene el estado actual de los actuadores. */
export function obtenerActuadores() {
  return api.get('/api/actuators/state');
}

/** Enciende o apaga la luz. */
export function alternarLuz(encendido) {
  return api.post('/api/actuators/light', { valor: encendido });
}
