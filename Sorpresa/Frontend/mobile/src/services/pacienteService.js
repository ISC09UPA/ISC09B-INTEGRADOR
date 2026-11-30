import apiClient from '../api/client';

export async function getMiTurno() {
    const res = await apiClient.get('/turnos/mine');
    return res.data;
}

export async function getMisCitas() {
    const res = await apiClient.get('/citas/mine');
    return res.data;
}

export async function getDoctores() {
    const res = await apiClient.get('/doctors');
    return res.data;
}

export async function agendarCita(doctorId, fechaHora) {
    await apiClient.post('/citas', { doctorId, fechaHora });
}

export async function cancelarCita(id) {
    await apiClient.post(`/citas/${id}/cancel`, {});
}

export async function getOcupados(doctorId) {
    const res = await apiClient.get(`/schedule/occupied?doctorId=${doctorId}`);
    return res.data;
}
