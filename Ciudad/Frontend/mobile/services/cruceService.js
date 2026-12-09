import { apiUsuarios } from '../api/client';

// GET /Cruce   (admin)
export async function getCruce() {
  const res = await apiUsuarios.get('/Cruce');
  return res.data;
}

// PUT /Cruce/modo
export async function cambiarModo(adaptativo) {
  const res = await apiUsuarios.put('/Cruce/modo', { adaptativo });
  return res.data;
}

// PUT /Cruce/fase     fase: 'NorteSur' | 'EsteOeste'
export async function forzarFase(fase) {
  const res = await apiUsuarios.put('/Cruce/fase', { fase });
  return res.data;
}

// POST /Cruce/emergencia
export async function emergencia(activa, fase) {
  const res = await apiUsuarios.post('/Cruce/emergencia', { activa, fase });
  return res.data;
}

// GET /Cruce/trafico   (vista ciudadano)
export async function getTrafico() {
  const res = await apiUsuarios.get('/Cruce/trafico');
  return res.data;
}

// GET /Dispositivos/camara   (última captura de la cámara del cruce + densidad por carril)
export async function getCamara() {
  const res = await apiUsuarios.get('/Dispositivos/camara');
  return res.data;
}
