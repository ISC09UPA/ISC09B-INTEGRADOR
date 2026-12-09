import { apiUsuarios } from '../api/client';

// POST /Auth/login      rol: 'admin' | 'ciudadano'  ->  { token, expiraEn, usuario }
export async function login(correo, password, rol) {
  const res = await apiUsuarios.post('/Auth/login', { correo: correo.trim(), password, rol });
  return res.data;
}

// POST /Auth/registro   (cuenta de ciudadano)  ->  { token, expiraEn, usuario }
export async function registrar(nombre, correo, password) {
  const res = await apiUsuarios.post('/Auth/registro', { nombre: nombre.trim(), correo: correo.trim(), password });
  return res.data;
}

// GET /Auth/yo
export async function getPerfil() {
  const res = await apiUsuarios.get('/Auth/yo');
  return res.data;
}
