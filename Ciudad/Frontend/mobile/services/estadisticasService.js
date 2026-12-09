import { apiUsuarios } from '../api/client';

// GET /Estadisticas/flujo
export async function getFlujo() {
  const res = await apiUsuarios.get('/Estadisticas/flujo');
  return res.data;
}

// GET /Estadisticas/prediccion   (también para el ciudadano)
export async function getPrediccion() {
  const res = await apiUsuarios.get('/Estadisticas/prediccion');
  return res.data;
}

// GET /Estadisticas/comparativo
export async function getComparativo() {
  const res = await apiUsuarios.get('/Estadisticas/comparativo');
  return res.data;
}

// GET /Estadisticas/relacion
export async function getRelacion() {
  const res = await apiUsuarios.get('/Estadisticas/relacion');
  return res.data;
}
