import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { establecerToken, alSesionExpirada } from '../api/client';
import { guardarSesion, leerSesion, borrarSesion } from '../storage/sesion';
import { darDeBajaPush } from '../services/notificaciones';

const AuthContext = createContext(null);

// Sesión del usuario: token JWT + datos (rol). Se guarda cifrada para no pedir
// login cada vez que se abre la app, y se descarta al vencer el token.
export function AuthProvider({ children }) {
  const [usuario, setUsuarioEstado] = useState(null);   // null = sin sesión
  const [cargando, setCargando] = useState(true);       // leyendo la sesión guardada
  const [aviso, setAviso] = useState('');               // ej. "Tu sesión expiró"

  const cerrarSesion = useCallback(async (mensaje = '') => {
    await darDeBajaPush();
    establecerToken(null);
    await borrarSesion();
    setUsuarioEstado(null);
    setAviso(mensaje);
  }, []);

  const iniciarSesion = useCallback(async (sesion) => {
    establecerToken(sesion.token);
    await guardarSesion(sesion);
    setAviso('');
    setUsuarioEstado(sesion.usuario);
  }, []);

  // Restaurar sesión guardada al abrir la app
  useEffect(() => {
    (async () => {
      const guardada = await leerSesion();
      if (guardada?.token && new Date(guardada.expiraEn) > new Date()) {
        establecerToken(guardada.token);
        setUsuarioEstado(guardada.usuario);
      } else if (guardada) {
        await borrarSesion();
      }
      setCargando(false);
    })();
  }, []);

  // Si la API responde 401 (token vencido o inválido) se regresa al login
  useEffect(() => {
    alSesionExpirada(() => cerrarSesion('Tu sesión expiró. Inicia sesión de nuevo.'));
  }, [cerrarSesion]);

  const valor = useMemo(
    () => ({ usuario, cargando, aviso, iniciarSesion, cerrarSesion }),
    [usuario, cargando, aviso, iniciarSesion, cerrarSesion]
  );

  return <AuthContext.Provider value={valor}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  return useContext(AuthContext);
}
