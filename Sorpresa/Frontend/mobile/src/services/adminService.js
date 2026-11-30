import apiClient from '../api/client';

export async function getSala() {
    const res = await apiClient.get('/admin/room');
    return res.data;
}

export async function getAlertas() {
    const res = await apiClient.get('/admin/alertas');
    return res.data;
}

export async function leerAlerta(id) {
    await apiClient.post(`/admin/alertas/${id}/read`, {});
}
