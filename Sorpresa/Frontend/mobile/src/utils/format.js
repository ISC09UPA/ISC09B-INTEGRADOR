export function parse(iso) {
    if (!iso) return null;
    const fecha = new Date(/(Z|[+-]\d\d:?\d\d)$/.test(iso) ? iso : iso + 'Z');
    return isNaN(fecha) ? null : fecha;
}

export function fechaHora(iso) {
    const fecha = parse(iso);
    return fecha ? fecha.toLocaleString('es-MX', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' }) : '—';
}

export function fechaLarga(iso) {
    const fecha = parse(iso);
    return fecha ? fecha.toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'long' }) : '—';
}

export function hora(iso) {
    const fecha = parse(iso);
    return fecha ? fecha.toLocaleTimeString('es-MX', { hour: 'numeric', minute: '2-digit' }) : '—';
}
