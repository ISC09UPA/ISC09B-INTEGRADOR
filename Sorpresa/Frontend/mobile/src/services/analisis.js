import { leer, guardar } from '../storage/local';

export const MINUTOS_INICIALES = 8;

export function textoHora(h) {
    return `${h % 12 || 12}:00 ${h < 12 ? 'a. m.' : 'p. m.'}`;
}

export async function registrarSala(sala) {
    const muestras = (await leer('datos:sala')) || [];
    const ultima = muestras[muestras.length - 1];
    if (ultima && Date.now() - ultima.t < 60000) return;
    muestras.push({ t: Date.now(), personas: sala.personas, enEspera: sala.enEspera, capacidad: sala.capacidad });
    await guardar('datos:sala', muestras.slice(-3000));
}

const promedio = (lista) => lista.reduce((suma, n) => suma + n, 0) / lista.length;

export async function getResumenSala() {
    const muestras = (await leer('datos:sala')) || [];
    if (!muestras.length) return null;

    const grupos = {};
    for (const m of muestras) {
        const hora = new Date(m.t).getHours();
        (grupos[hora] = grupos[hora] || []).push(m);
    }
    const horas = Object.keys(grupos).map(Number).sort((a, b) => a - b).map((hora) => ({
        hora,
        personas: promedio(grupos[hora].map((m) => m.personas)),
        enEspera: promedio(grupos[hora].map((m) => m.enEspera)),
    }));

    const pico = horas.reduce((mayor, h) => (h.personas > mayor.personas ? h : mayor));
    const capacidad = muestras[muestras.length - 1].capacidad;

    let recomendacion = 'Todavía no se han detectado personas en la sala.';
    if (pico.personas > 0) {
        recomendacion = capacidad > 0 && pico.personas >= capacidad * 0.8
            ? `A las ${textoHora(pico.hora)} la sala casi se llena: conviene dar menos citas en esa hora.`
            : 'La sala tiene espacio suficiente incluso en su hora de más gente.';
    }

    return {
        promedio: promedio(muestras.map((m) => m.personas)),
        enEspera: promedio(muestras.map((m) => m.enEspera)),
        maximo: Math.max(...muestras.map((m) => m.personas)),
        pico,
        recomendacion,
    };
}

let anterior = null;

export async function registrarEspera(turno) {
    if (!turno?.activo || turno.estado !== 'EnEspera') {
        anterior = null;
        return;
    }
    const ahora = Date.now();
    if (!anterior || anterior.codigo !== turno.codigo || turno.posicion > anterior.posicion) {
        anterior = { codigo: turno.codigo, posicion: turno.posicion, desde: ahora, medible: false };
        return;
    }
    if (turno.posicion === anterior.posicion) return;

    if (anterior.medible) {
        const minutos = (ahora - anterior.desde) / 60000 / (anterior.posicion - turno.posicion);
        if (minutos >= 1 && minutos <= 60) {
            const lista = (await leer('datos:espera')) || [];
            await guardar('datos:espera', [...lista, minutos].slice(-20));
        }
    }
    anterior = { codigo: turno.codigo, posicion: turno.posicion, desde: ahora, medible: true };
}

export async function getEsperaPorPaciente() {
    const lista = (await leer('datos:espera')) || [];
    return {
        minutos: lista.length ? promedio(lista) : MINUTOS_INICIALES,
        mediciones: lista.length,
    };
}
