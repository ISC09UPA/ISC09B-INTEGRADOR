import { useEffect, useRef } from 'react';
import { getMiTurno } from '../services/pacienteService';
import { getCola } from '../services/doctorService';
import { getSala } from '../services/adminService';
import { sincronizar } from '../services/pendientes';
import { pedirPermiso, avisar } from '../services/notificaciones';
import { registrarSala, registrarEspera } from '../services/analisis';
import { estaConectado } from '../services/conexion';
import { useActualizar } from './useActualizar';

export function useMonitor(session) {
    const antes = useRef(null);
    const revisando = useRef(false);

    useEffect(() => {
        antes.current = null;
        if (!session) return;
        pedirPermiso();
    }, [session]);

    async function revisar() {
        if (!session || revisando.current) return;
        revisando.current = true;
        try {
            for (const mensaje of await sincronizar()) avisar('Consultorio', mensaje);

            if (session.rol === 'paciente') {
                const t = await getMiTurno();
                if (!estaConectado()) return;
                const clave = t?.activo ? `${t.codigo}-${t.estado}-${t.posicion === 1}` : '';
                if (clave && clave !== antes.current) {
                    if (t.estado === 'Llamado') avisar('¡Es tu turno!', 'Pasa al consultorio');
                    else if (t.estado === 'EnEspera' && t.posicion === 1) avisar('Eres el siguiente', `Turno ${t.codigo}`);
                }
                antes.current = clave;
                await registrarEspera(t);
            } else if (session.rol === 'doctor') {
                const cola = await getCola();
                if (!estaConectado()) return;
                const ids = cola.filter((x) => x.estado === 'EnEspera').map((x) => x.id);
                if (antes.current && ids.some((id) => !antes.current.includes(id))) {
                    avisar('Nuevo paciente', 'Llegó alguien a la fila de espera');
                }
                antes.current = ids;
            } else {
                const sala = await getSala();
                if (!estaConectado()) return;
                if (antes.current !== null && sala.alertasSinLeer > antes.current) {
                    avisar('Nueva alerta', 'Revisa la pestaña Alertas');
                }
                antes.current = sala.alertasSinLeer;
                await registrarSala(sala);
            }
        } catch (e) {
            console.log(e);
        } finally {
            revisando.current = false;
        }
    }

    useActualizar(revisar, 10000);

    useEffect(() => {
        revisar();
    }, [session]);
}
