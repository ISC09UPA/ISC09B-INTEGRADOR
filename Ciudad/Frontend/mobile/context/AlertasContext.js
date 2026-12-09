import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import { AppState } from 'react-native';
import { getResumenAlertas } from '../services/alertasService';
import { mostrarNotificacionLocal, prepararNotificaciones, registrarParaPush } from '../services/notificaciones';

const AlertasContext = createContext({ pendientes: 0, refrescar: () => {} });
const INTERVALO_MS = 8000;

// Solo para el ADMINISTRADOR: revisa las alertas cada 8 s, pone el número en la
// pestaña "Alertas" y avisa con una notificación cuando llega una nueva (por ejemplo, congestión).
export function AlertasProvider({ children }) {
  const [pendientes, setPendientes] = useState(0);
  const ultimaVista = useRef(null);

  const refrescar = useCallback(async () => {
    try {
      const r = await getResumenAlertas();
      setPendientes(r.pendientes);
      const nueva = r.ultima && ultimaVista.current !== null && r.ultima.id > ultimaVista.current && !r.ultima.atendida;
      if (nueva) mostrarNotificacionLocal(r.ultima.titulo, r.ultima.detalle, { alertaId: r.ultima.id, pantalla: 'Alertas' });
      if (r.ultimaId != null) ultimaVista.current = Math.max(ultimaVista.current ?? 0, r.ultimaId);
    } catch {
      // sin conexión: se reintenta en el siguiente ciclo
    }
  }, []);

  useEffect(() => {
    prepararNotificaciones();
    registrarParaPush();
    refrescar();

    let id = setInterval(refrescar, INTERVALO_MS);
    // en segundo plano se pausa; al volver se revisa de inmediato
    const sub = AppState.addEventListener('change', (estado) => {
      clearInterval(id);
      if (estado === 'active') {
        refrescar();
        id = setInterval(refrescar, INTERVALO_MS);
      }
    });
    return () => {
      clearInterval(id);
      sub.remove();
    };
  }, [refrescar]);

  return <AlertasContext.Provider value={{ pendientes, refrescar }}>{children}</AlertasContext.Provider>;
}

export function useAlertas() {
  return useContext(AlertasContext);
}
