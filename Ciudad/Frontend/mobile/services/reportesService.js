import { Platform } from 'react-native';
import { apiAlertas } from '../api/client';

// GET /Reportes?estado=Abierto   (admin)
export async function getReportes(estado = null) {
  const res = await apiAlertas.get('/Reportes', { params: estado ? { estado } : {} });
  return res.data;
}

// GET /Reportes/mios   (ciudadano)
export async function getMisReportes() {
  const res = await apiAlertas.get('/Reportes/mios');
  return res.data;
}

// POST /Reportes   (el usuario se toma del token)
export async function createReporte(reporte) {
  const res = await apiAlertas.post('/Reportes', reporte);
  return res.data;
}

// PUT /Reportes/{id}/estado   estado: 'Abierto' | 'EnRevision' | 'Atendido' | 'Descartado'
export async function cambiarEstadoReporte(id, estado) {
  await apiAlertas.put(`/Reportes/${id}/estado`, { estado });
}

// POST /Reportes/clasificar  -> manda la foto (campo "foto") y regresa
// { tipo, confianza, esVehiculo, etiquetas, fotoUrl, fotoVistaUrl, motor }
export async function clasificarFoto(uri, mimeType = 'image/jpeg') {
  const formData = new FormData();
  const extension = mimeType === 'image/png' ? 'png' : 'jpg';

  if (Platform.OS === 'web') {
    // en web la foto es un blob: hay que mandarlo como archivo
    const blob = await (await fetch(uri)).blob();
    formData.append('foto', blob, `foto.${extension}`);
  } else {
    formData.append('foto', { uri, name: `foto.${extension}`, type: mimeType });
  }

  const res = await apiAlertas.post('/Reportes/clasificar', formData, {
    headers: { 'Content-Type': 'multipart/form-data' },
    transformRequest: (datos) => datos,   // que axios no convierta el FormData a JSON
  });
  return res.data;
}
