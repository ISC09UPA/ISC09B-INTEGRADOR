import apiClient from '../api/client';

export async function getCola() {
    const res = await apiClient.get('/doctor/queue');
    return res.data;
}

export async function getAgenda() {
    const res = await apiClient.get('/doctor/citas');
    return res.data;
}

export async function llamarSiguiente() {
    await apiClient.post('/doctor/queue/next', {});
}

export async function iniciarConsulta(id) {
    await apiClient.post(`/turnos/${id}/start`, {});
}

export async function finalizarConsulta(id) {
    await apiClient.post(`/turnos/${id}/finish`, {});
}
