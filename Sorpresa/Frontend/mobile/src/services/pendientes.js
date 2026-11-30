import { leer, guardar } from '../storage/local';
import { agendarCita, cancelarCita } from './pacienteService';
import { leerAlerta } from './adminService';
import { avisarCambio } from './conexion';
import { fechaHora } from '../utils/format';

let enviando = false;

export async function getPendientes() {
    return (await leer('pendientes')) || [];
}

export async function agregarPendiente(accion) {
    let lista = await getPendientes();
    if (accion.tipo === 'cita') lista = lista.filter((p) => p.tipo !== 'cita');
    await guardar('pendientes', [...lista, accion]);
    avisarCambio();
}

async function quitar(accion) {
    const texto = JSON.stringify(accion);
    const lista = await getPendientes();
    await guardar('pendientes', lista.filter((p) => JSON.stringify(p) !== texto));
}

async function enviar(accion) {
    if (accion.tipo === 'cita') {
        await agendarCita(accion.doctorId, accion.fechaHora);
        for (const id of accion.previas) await cancelarCita(id).catch(() => {});
    } else {
        await leerAlerta(accion.id);
    }
}

export async function sincronizar() {
    if (enviando) return [];
    enviando = true;
    const mensajes = [];
    let cambios = false;
    try {
        for (const accion of await getPendientes()) {
            try {
                await enviar(accion);
                if (accion.tipo === 'cita') mensajes.push(`Tu cita del ${fechaHora(accion.fechaHora)} quedó agendada`);
            } catch (e) {
                if (e.sinConexion || e.status >= 500 || e.status === 401) break;
                if (accion.tipo === 'cita') mensajes.push(`No se agendó la cita del ${fechaHora(accion.fechaHora)}: ${e.message}`);
            }
            await quitar(accion);
            cambios = true;
        }
    } finally {
        enviando = false;
    }
    if (cambios) avisarCambio();
    return mensajes;
}
