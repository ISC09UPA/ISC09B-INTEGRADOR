import { parse } from './format';

export const DURACION_MINUTOS = 30;
export const HORARIOS = ['9:00', '9:30', '10:00', '10:30', '11:00', '12:00'];

export function dias() {
    return Array.from({ length: 4 }, (_, i) => {
        const d = new Date();
        d.setDate(d.getDate() + i);
        const iso = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
        const etiqueta = i === 0 ? 'Hoy' : i === 1 ? 'Mañana' : d.toLocaleDateString('es-MX', { weekday: 'short', day: 'numeric' });
        return { iso, etiqueta };
    });
}

export function slotsDelDia(iso) {
    const [y, m, d] = iso.split('-').map(Number);
    return HORARIOS.map((hora) => {
        const [h, min] = hora.split(':').map(Number);
        const f = new Date(y, m - 1, d, h, min);
        return { hora, fechaHora: f.toISOString(), pasado: f.getTime() <= Date.now() };
    });
}

export function vigentes(lista) {
    return (lista || [])
        .filter((c) => c.estado === 'Agendada' && (parse(c.fechaHora)?.getTime() ?? 0) >= Date.now() - 3600000)
        .sort((a, b) => parse(a.fechaHora) - parse(b.fechaHora));
}
