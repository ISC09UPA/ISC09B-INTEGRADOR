// Notificaciones del celular (locales) a partir de los avisos en vivo de SignalR.
// Se activan al iniciar sesión (App.js) y se apagan al salir.
//
// Son locales: las crea la propia app cuando le llega un aviso, así que salen con la app
// abierta o en segundo plano mientras siga conectada, pero NO con la app cerrada (eso
// serían notificaciones push, que necesitan Firebase).
//
// Quién recibe qué:
//   Usuario → su entrada, en qué cajón se estacionó, su salida y cuando se libera un lugar.
//   Admin   → cada entrada y salida, en qué cajón se estacionó cada auto, las alertas y
//             cuando se libera un lugar.
import { Platform } from 'react-native';
import * as Notifications from 'expo-notifications';
import { EVENTOS, escucharEnVivo } from './api';

const CANAL = 'avisos';

const TITULO_ALERTA = {
  EntradaNegada: 'Entrada negada',
  PlacaNoLegible: 'Placa no legible',
  CajonSinSalida: 'Auto sin cajón',
};

const soportadas = Platform.OS !== 'web';

if (soportadas) {
  // Sin esto, con la app abierta las notificaciones no se muestran.
  Notifications.setNotificationHandler({
    handleNotification: async () => ({
      shouldShowBanner: true,
      shouldShowList: true,
      shouldPlaySound: true,
      shouldSetBadge: false,
    }),
  });
}

let detener = null;

const textoPlaca = (placa) => placa ?? 'placa no legible';

async function mostrar(titulo, cuerpo) {
  try {
    await Notifications.scheduleNotificationAsync({
      content: { title: titulo, body: cuerpo },
      trigger: Platform.OS === 'android' ? { channelId: CANAL } : null, // inmediata
    });
  } catch {
    // Sin permiso de notificaciones: la app sigue funcionando igual.
  }
}

async function prepararPermisos() {
  if (Platform.OS === 'android') {
    // Android 8+ necesita un canal; con importancia alta sale como banner con sonido.
    await Notifications.setNotificationChannelAsync(CANAL, {
      name: 'Avisos del estacionamiento',
      importance: Notifications.AndroidImportance.HIGH,
    });
  }
  const actual = await Notifications.getPermissionsAsync();
  if (!actual.granted) await Notifications.requestPermissionsAsync();
}

/** Empieza a convertir los avisos en vivo en notificaciones, según el rol del usuario. */
export function activarNotificaciones(usuario) {
  desactivarNotificaciones();
  if (!soportadas) return;

  const esAdmin = usuario.rol === 'Administrador';

  const quitar = [
    // Al usuario solo le llegan los de sus autos; al admin, todos.
    escucharEnVivo(EVENTOS.acceso, ({ tipo, placa, cajon }) => {
      const entrada = tipo === 'Entrada';
      if (esAdmin) {
        mostrar(
          entrada ? 'Entró un auto' : 'Salió un auto',
          entrada
            ? textoPlaca(placa)
            : `${textoPlaca(placa)}${cajon ? ` · dejó el cajón ${cajon}` : ''}`,
        );
      } else {
        mostrar(
          entrada ? 'Registramos tu entrada' : 'Registramos tu salida',
          entrada ? `${placa}. Busca un cajón libre.` : `${placa}. ¡Buen viaje!`,
        );
      }
    }),

    escucharEnVivo(EVENTOS.estacionado, ({ cajon, placa }) => {
      if (esAdmin) mostrar(`Auto en el cajón ${cajon}`, `${textoPlaca(placa)} se estacionó en el cajón ${cajon}.`);
      else mostrar('Te estacionaste', `Tu auto ${placa} está en el cajón ${cajon}.`);
    }),

    escucharEnVivo(EVENTOS.cajon, ({ numero, estado, libres, total }) => {
      if (estado === 'Libre') {
        mostrar('Se liberó un lugar', `El cajón ${numero} está libre · ${libres} de ${total} disponibles.`);
      }
    }),
  ];

  if (esAdmin) {
    quitar.push(
      escucharEnVivo(EVENTOS.alerta, (alerta) => {
        mostrar(`Alerta: ${TITULO_ALERTA[alerta.tipo] ?? 'aviso'}`, alerta.mensaje);
      }),
    );
  }

  detener = () => quitar.forEach((fn) => fn());

  // Se pide el permiso después de escuchar, para no perder avisos mientras el usuario responde.
  prepararPermisos().catch(() => {});
}

export function desactivarNotificaciones() {
  detener?.();
  detener = null;
}
