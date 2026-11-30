import apiClient from '../api/client';

export async function login(correo, password) {
    const res = await apiClient.post('/auth/login', { correo, password });
    return res.data;
}

export async function register(nombre, correo, password) {
    await apiClient.post('/auth/register', { nombre, correo, password });
}

export async function reenviarConfirmacion(correo) {
    await apiClient.post('/auth/resend-confirmation', { correo });
}

export async function getMiPerfil() {
    const res = await apiClient.get('/auth/me');
    return res.data;
}
