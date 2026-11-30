import React, { useState } from 'react';
import { View, Text, ScrollView, ActivityIndicator } from 'react-native';
import { C, st } from '../../theme';
import { Card, Lbl, Pill, Btn, ErrorBanner } from '../../components/ui';
import { getMiTurno, getMisCitas } from '../../services/pacienteService';
import { getPendientes } from '../../services/pendientes';
import { getEsperaPorPaciente, MINUTOS_INICIALES } from '../../services/analisis';
import { useActualizar } from '../../hooks/useActualizar';
import { fechaHora, fechaLarga, hora } from '../../utils/format';
import { vigentes } from '../../utils/horarios';

export default function MiTurno({ goAgendar, goPase }) {
  const [t, setTurno] = useState(null);
  const [citas, setCitas] = useState(null);
  const [errorTurno, setErrorTurno] = useState('');
  const [errorCitas, setErrorCitas] = useState('');
  const [espera, setEspera] = useState({ minutos: MINUTOS_INICIALES });
  const [pendiente, setPendiente] = useState(null);

  async function cargarTurno() {
    try {
      setTurno(await getMiTurno());
      setErrorTurno('');
    } catch (e) {
      setErrorTurno(e.message);
    }
  }

  async function cargarCitas() {
    try {
      setCitas(await getMisCitas());
      setErrorCitas('');
    } catch (e) {
      setErrorCitas(e.message);
    }
  }

  useActualizar(async () => {
    cargarTurno();
    cargarCitas();
    setEspera(await getEsperaPorPaciente());
    setPendiente((await getPendientes()).find((p) => p.tipo === 'cita'));
  });

  const c = vigentes(citas)[0] || null;
  const antes = t?.estado === 'EnEspera' ? Math.max(0, (t.posicion ?? 1) - 1) : 0;

  return (
    <ScrollView contentContainerStyle={st.body}>
      <ErrorBanner msg={errorTurno || errorCitas} />
      {!t && !errorTurno ? <ActivityIndicator color={C.teal} /> : (<>
        {t?.activo && t.estado === 'Llamado' && (
          <View style={[st.alert, { borderColor: C.ok, backgroundColor: C.okS }]}>
            <Text style={{ fontWeight: '700' }}>🔔 ¡Es tu turno! Pasa al consultorio</Text>
          </View>
        )}
        {t?.activo && t.estado === 'EnConsulta' && <Card><Text style={{ fontWeight: '700' }}>Estás en consulta</Text></Card>}

        {!t?.activo && (
          <Card style={[st.grande, { backgroundColor: C.soft, borderColor: C.teal }]}>
            <Text style={st.titulo}>Aún no has llegado</Text>
            <Text style={st.subtitulo}>Acerca tu teléfono al sensor de la puerta para registrar tu llegada y recibir turno.</Text>
            <View style={{ alignSelf: 'stretch' }}><Btn label="Abrir Mi pase" onPress={goPase} /></View>
          </Card>
        )}

        {t?.activo && (<>
          <Card style={st.grande}>
            <Text style={st.subtitulo}>Tu turno</Text>
            <Text style={[st.big, { fontSize: 88, color: C.teal }]}>{t.codigo}</Text>
            {t.estado === 'EnEspera' && <Pill t={antes === 0 ? 'Eres el siguiente' : 'Tienes ' + antes + ' paciente(s) antes'} k="warn" />}
          </Card>
          {t.estado === 'EnEspera' && (
            <Card style={{ alignItems: 'center', padding: 18 }}>
              <Lbl>Espera estimada</Lbl>
              <Text style={[st.big, { fontSize: 36 }]}>{Math.round((antes + 1) * espera.minutos)} min</Text>
            </Card>
          )}
        </>)}
      </>)}

      {pendiente && (
        <View style={[st.alert, { borderColor: C.warn, backgroundColor: C.warnS }]}>
          <Text>Cita del {fechaHora(pendiente.fechaHora)} pendiente: se enviará al recuperar la conexión</Text>
        </View>
      )}

      <Card style={{ alignItems: 'center', padding: 20, gap: 8 }}>
        {!citas && !errorCitas ? <ActivityIndicator color={C.teal} /> : c ? (<>
          <Lbl>Próxima cita</Lbl>
          <Text style={[st.big, { fontSize: 40 }]}>{hora(c.fechaHora)}</Text>
          <Text style={{ fontSize: 17, fontWeight: '700', color: C.ink }}>{fechaLarga(c.fechaHora)}</Text>
          <Text style={st.subtitulo}>{c.consultorio} · {c.doctor}</Text>
          <View style={{ alignSelf: 'stretch' }}><Btn kind="sec" label="Reagendar cita" onPress={goAgendar} /></View>
        </>) : (<>
          <Text style={{ fontSize: 17, fontWeight: '700', color: C.ink }}>No tienes una cita agendada</Text>
          <View style={{ alignSelf: 'stretch' }}><Btn kind="sec" label="Agendar una cita" onPress={goAgendar} /></View>
        </>)}
      </Card>
    </ScrollView>
  );
}
