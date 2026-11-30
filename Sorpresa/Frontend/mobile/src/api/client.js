import axios from 'axios';
import { leer, guardar } from '../storage/local';
import { setConectado } from '../services/conexion';

const apiClient = axios.create({
    baseURL: 'https://consultorio-augfhpfhg3h9dpfg.westus3-01.azurewebsites.net/api/v1',
    timeout: 15000,
    headers: {
        'Content-Type': 'application/json',
    },
});

let alVencerSesion = () => {};

export function setSesionVencida(funcion) {
    alVencerSesion = funcion;
}

export function getToken() {
    return apiClient.defaults.headers.common.Authorization?.replace('Bearer ', '');
}

export function setToken(token) {
    if (token) {
        apiClient.defaults.headers.common.Authorization = `Bearer ${token}`;
    } else {
        delete apiClient.defaults.headers.common.Authorization;
    }
}

apiClient.interceptors.response.use(
    async (res) => {
        setConectado(true);
        if (res.config.method === 'get') await guardar(`cache:${res.config.url}`, res.data);
        return res;
    },
    async (err) => {
        const status = err.response?.status;
        const data = err.response?.data;
        const sinServidor = !status || [502, 503, 504].includes(status);
        setConectado(!sinServidor);

        if (sinServidor && err.config?.method === 'get') {
            const guardado = await leer(`cache:${err.config.url}`);
            if (guardado !== null) return { data: guardado, config: err.config, deCache: true };
        }

        let mensaje = 'No se pudo conectar con el servidor';
        if (err.code === 'ECONNABORTED') {
            mensaje = 'El servidor tardó demasiado en responder';
        } else if (status) {
            const validacion = data?.errors && Object.values(data.errors).flat()[0];
            mensaje = data?.message || validacion || data?.title || `Error del servidor (${status})`;
            if (data?.message === 'Invalid credentials') mensaje = 'Correo o contraseña incorrectos';
        }

        if (status === 401 && apiClient.defaults.headers.common.Authorization) alVencerSesion();

        const error = new Error(mensaje);
        error.status = status;
        error.sinConexion = sinServidor;
        return Promise.reject(error);
    }
);

export default apiClient;
