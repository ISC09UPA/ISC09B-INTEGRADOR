import { Platform } from 'react-native';
import Constants from 'expo-constants';
import * as Device from 'expo-device';
import * as Notifications from 'expo-notifications';
import { registrarTokenPush, bajaTokenPush } from './alertasService';

// ============================================================================
// Notificaciones
// - LOCALES: la app revisa /Alertas/resumen cada pocos segundos y, si llega una
//   alerta nueva, muestra una notificación en el teléfono. Funcionan en Expo Go.
// - PUSH (Azure Notification Hubs): en una build de desarrollo/producción con
//   Firebase configurado, la app registra su token en el backend y Azure envía
//   la alerta aunque la app esté cerrada. Ver Docs/GUIA_AZURE.md, sección 8.
// ============================================================================

const esWeb = Platform.OS === 'web';
const enExpoGo = Constants.executionEnvironment === 'storeClient';
let tokenRegistrado = null;

if (!esWeb) {
  Notifications.setNotificationHandler({
    handleNotification: async () => ({
      shouldShowBanner: true,
      shouldShowList: true,
      shouldPlaySound: true,
      shouldSetBadge: false,
    }),
  });
}

export async function prepararNotificaciones() {
  if (esWeb) return false;
  try {
    if (Platform.OS === 'android') {
      await Notifications.setNotificationChannelAsync('alertas', {
        name: 'Alertas del cruce',
        importance: Notifications.AndroidImportance.HIGH,
        vibrationPattern: [0, 250, 250, 250],
        lightColor: '#d9d9d9',
      });
    }
    const actual = await Notifications.getPermissionsAsync();
    if (actual.granted) return true;
    const pedido = await Notifications.requestPermissionsAsync();
    return pedido.granted;
  } catch {
    return false;
  }
}

// Notificación local inmediata (alerta nueva detectada por la app)
export async function mostrarNotificacionLocal(titulo, cuerpo, datos = {}) {
  if (esWeb) return;
  try {
    await Notifications.scheduleNotificationAsync({
      content: { title: titulo, body: cuerpo, data: datos, sound: 'default' },
      trigger: Platform.OS === 'android' ? { channelId: 'alertas' } : null,
    });
  } catch {
    // sin permiso de notificaciones: la alerta igual aparece dentro de la app
  }
}

// Registra el teléfono en el backend para recibir push de Azure Notification Hubs
export async function registrarParaPush() {
  if (esWeb || enExpoGo || !Device.isDevice) return null;   // Expo Go ya no admite push remoto
  try {
    const permitido = await prepararNotificaciones();
    if (!permitido) return null;

    // Token nativo (FCM en Android, APNs en iOS) -> Notification Hubs
    const nativo = await Notifications.getDevicePushTokenAsync();
    const tipo = Platform.OS === 'ios' ? 'apns' : 'fcm';
    await registrarTokenPush(nativo.data, tipo, Platform.OS);
    tokenRegistrado = nativo.data;

    // Token de Expo (opcional, si el proyecto tiene projectId de EAS) -> Expo Push
    const projectId = Constants.expoConfig?.extra?.eas?.projectId;
    if (projectId) {
      const expo = await Notifications.getExpoPushTokenAsync({ projectId });
      await registrarTokenPush(expo.data, 'expo', Platform.OS);
    }
    return tokenRegistrado;
  } catch (error) {
    console.log('No se pudo registrar para notificaciones push:', error?.message);
    return null;
  }
}

export async function darDeBajaPush() {
  if (!tokenRegistrado) return;
  try {
    await bajaTokenPush(tokenRegistrado);
  } catch {
    // si falla, el backend la limpia cuando el token deje de ser válido
  }
  tokenRegistrado = null;
}

// Cuando el usuario toca una notificación
export function escucharToques(callback) {
  if (esWeb) return () => {};
  const sub = Notifications.addNotificationResponseReceivedListener((r) =>
    callback(r.notification.request.content.data || {})
  );
  return () => sub.remove();
}
