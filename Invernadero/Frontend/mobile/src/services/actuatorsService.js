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

/** Enciende o apaga la bomba de riego (modo manual). */
export function alternarBomba(encendida) {
  return api.post('/api/actuators/pump', { valor: encendida });
}
