import * as Notifications from 'expo-notifications';
import { Platform } from 'react-native';

if (Platform.OS !== 'web') {
    Notifications.setNotificationHandler({
        handleNotification: async () => ({
            shouldShowBanner: true,
            shouldShowList: true,
            shouldPlaySound: true,
            shouldSetBadge: false,
        }),
    });
}

export async function pedirPermiso() {
    if (Platform.OS === 'web') return;
    try {
        if (Platform.OS === 'android') {
            await Notifications.setNotificationChannelAsync('avisos', {
                name: 'Avisos del consultorio',
                importance: Notifications.AndroidImportance.HIGH,
            });
        }
        await Notifications.requestPermissionsAsync();
    } catch (e) {
        console.log(e);
    }
}

export async function avisar(titulo, texto) {
    if (Platform.OS === 'web') return console.log(`AVISO: ${titulo} - ${texto}`);
    try {
        await Notifications.scheduleNotificationAsync({
            content: { title: titulo, body: texto },
            trigger: Platform.OS === 'android' ? { channelId: 'avisos' } : null,
        });
    } catch (e) {
        console.log(e);
    }
}
