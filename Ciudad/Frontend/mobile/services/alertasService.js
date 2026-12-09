import { apiAlertas } from '../api/client';

// GET /Alertas?pendientes=true
export async function getAlertas(soloPendientes = false, limite = 30) {
  const res = await apiAlertas.get('/Alertas', { params: { pendientes: soloPendientes, limite } });
  return res.data;
}

// GET /Alertas/resumen  -> { pendientes, ultimaId, ultima }
export async function getResumenAlertas() {
  const res = await apiAlertas.get('/Alertas/resumen');
  return res.data;
}

// PUT /Alertas/{id}/atender
export async function atenderAlerta(id) {
  await apiAlertas.put(`/Alertas/${id}/atender`);
}

// PUT /Alertas/atender-todas
export async function atenderTodas() {
  const res = await apiAlertas.put('/Alertas/atender-todas');
  return res.data;
}

// POST /Notificaciones/registro   { token, tipoToken: 'fcm' | 'apns' | 'expo', plataforma }
export async function registrarTokenPush(token, tipoToken, plataforma) {
  await apiAlertas.post('/Notificaciones/registro', { token, tipoToken, plataforma });
}

// POST /Notificaciones/baja   { token }
export async function bajaTokenPush(token) {
  await apiAlertas.post('/Notificaciones/baja', { token });
}
