import AsyncStorage from '@react-native-async-storage/async-storage';

export async function leer(clave) {
    try {
        const texto = await AsyncStorage.getItem(clave);
        return texto ? JSON.parse(texto) : null;
    } catch (e) {
        console.log(e);
        return null;
    }
}

export async function guardar(clave, valor) {
    try {
        await AsyncStorage.setItem(clave, JSON.stringify(valor));
    } catch (e) {
        console.log(e);
    }
}

export async function borrarSesion() {
    try {
        const claves = await AsyncStorage.getAllKeys();
        await Promise.all(claves
            .filter((c) => c.startsWith('cache:') || c === 'pendientes')
            .map((c) => AsyncStorage.removeItem(c)));
    } catch (e) {
        console.log(e);
    }
}
