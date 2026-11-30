import React, { useState, useEffect } from 'react';
import { View, Text } from 'react-native';
import { C } from '../theme';
import { estaConectado, alCambiarConexion } from '../services/conexion';

export default function EstadoConexion() {
    const [conectado, setEstado] = useState(estaConectado());

    useEffect(() => {
        setEstado(estaConectado());
        return alCambiarConexion(setEstado);
    }, []);

    if (conectado) return null;
    return (
        <View style={{ margin: 12, marginBottom: 0, padding: 10, borderRadius: 10, borderWidth: 1, borderColor: C.bad, backgroundColor: C.badS }}>
            <Text style={{ color: C.bad, textAlign: 'center', fontWeight: '600' }}>Sin conexión</Text>
        </View>
    );
}
