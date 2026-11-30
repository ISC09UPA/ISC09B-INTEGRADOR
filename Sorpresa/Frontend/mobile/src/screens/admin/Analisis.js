import React, { useState } from 'react';
import { Text, ActivityIndicator } from 'react-native';
import { C, st } from '../../theme';
import { Card, Empty } from '../../components/ui';
import { getResumenSala, textoHora } from '../../services/analisis';
import { useActualizar } from '../../hooks/useActualizar';

function Dato({ titulo, valor }) {
    return (
        <Card style={st.grande}>
            <Text style={st.subtitulo}>{titulo}</Text>
            <Text style={[st.big, { fontSize: 40, color: C.teal }]}>{valor}</Text>
        </Card>
    );
}

export default function Analisis() {
    const [datos, setDatos] = useState(undefined);

    async function cargar() {
        setDatos(await getResumenSala());
    }

    useActualizar(cargar, 10000);

    if (datos === undefined) return <ActivityIndicator color={C.teal} style={{ marginTop: 20 }} />;
    if (!datos) return <Empty>Aún no hay datos. Deja la app abierta para registrarlos.</Empty>;

    return (<>
        <Dato titulo="Hora con más gente" valor={datos.maximo ? textoHora(datos.pico.hora) : '—'} />
        <Dato titulo="Máximo de personas en la sala" valor={datos.maximo} />
        <Dato titulo="Promedio de personas en la sala" valor={Math.round(datos.promedio)} />
        <Dato titulo="Promedio de pacientes esperando" valor={Math.round(datos.enEspera)} />
        <Card style={{ backgroundColor: C.soft, borderColor: C.teal, padding: 16 }}>
            <Text style={{ textAlign: 'center', color: C.ink }}>{datos.recomendacion}</Text>
        </Card>
    </>);
}
