import React, { useState } from 'react';
import { View, Text, ScrollView, ActivityIndicator } from 'react-native';
import { C, st } from '../theme';
import { Card, Row, Lbl, Pill, Btn, Tabs, Header, ErrorBanner, Empty } from '../components/ui';
import { getCola, getAgenda, llamarSiguiente, iniciarConsulta, finalizarConsulta } from '../services/doctorService';
import { useActualizar } from '../hooks/useActualizar';
import { fechaHora } from '../utils/format';

export default function DoctorScreen({ nombre, onLogout }) {
  const [turnos, setTurnos] = useState([]);
  const [citas, setCitas] = useState(null);
  const [cargando, setCargando] = useState(true);
  const [errorCola, setErrorCola] = useState('');
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const [tab, setTab] = useState('Fila');

  async function cargarCola() {
    try {
      setTurnos(await getCola());
      setErrorCola('');
    } catch (e) {
      setErrorCola(e.message);
    }
    setCargando(false);
  }

  async function cargarCitas() {
    try {
      setCitas(await getAgenda());
    } catch (e) {
      console.log(e);
    }
  }

  useActualizar(cargarCola, 5000);
  useActualizar(cargarCitas, 30000);

  const called = turnos.find((t) => t.estado === 'Llamado' || t.estado === 'EnConsulta') || null;
  const queue = turnos.filter((t) => t.estado === 'EnEspera');
  const status = called ? (called.estado === 'EnConsulta' ? 'inconsult' : 'called') : 'idle';

  const run = (fn) => async () => {
    setBusy(true); setErr('');
    try { await fn(); await cargarCola(); }
    catch (e) { setErr(e.message); }
    finally { setBusy(false); }
  };

  return (
    <View style={{ flex: 1 }}>
      <Header sub={nombre} title={tab === 'Fila' ? 'Fila de espera' : 'Próximas citas'} onBack={onLogout} />
      <ScrollView contentContainerStyle={st.body}>
        <ErrorBanner msg={err || errorCola} />
        {cargando ? <ActivityIndicator color={C.teal} /> : tab === 'Fila' ? (<>
          <Card style={[st.grande, { borderColor: C.teal }]}>
            <Row style={{ alignSelf: 'stretch' }}>
              <Lbl>{status === 'inconsult' ? 'En consulta' : status === 'called' ? 'Llamado, esperando' : 'Libre'}</Lbl>
              {called && <Pill t={status === 'inconsult' ? 'En curso' : 'Llamado'} k="ok" />}
            </Row>
            <Text style={[st.big, { fontSize: 64, color: C.teal }]}>{called ? called.codigo : '—'}</Text>
            <Text style={{ fontSize: 17 }}>{called ? called.paciente : 'Sin paciente'}</Text>
          </Card>
          <Card>
            <Row><Text style={{ fontWeight: '700' }}>Siguientes</Text><Pill t={queue.length + ' en espera'} /></Row>
            {queue.map((q) => (
              <Row key={q.id} style={st.item}>
                <Text style={st.num}>{q.codigo}</Text>
                <Text style={{ flex: 1 }}>{q.paciente}</Text>
              </Row>
            ))}
            {!queue.length && <Empty>Fila vacía</Empty>}
          </Card>
          <Btn label={'Llamar siguiente' + (queue[0] ? ' (' + queue[0].codigo + ')' : '')}
            onPress={run(llamarSiguiente)} disabled={busy || !queue.length || status !== 'idle'} />
          <Btn kind="sec" label="Iniciar consulta" onPress={run(() => iniciarConsulta(called.id))} disabled={busy || status !== 'called'} />
          <Btn kind="red" label="Finalizar consulta" onPress={run(() => finalizarConsulta(called.id))} disabled={busy || status !== 'inconsult'} />
        </>) : (
          <Card>
            {(citas || []).map((c) => (
              <Row key={c.id} style={st.item}>
                <Text style={{ color: C.mute }}>{fechaHora(c.fechaHora)}</Text>
                <Text style={{ flex: 1, marginLeft: 10 }}>{c.paciente}</Text>
              </Row>
            ))}
            {citas && !citas.length && <Empty>Sin citas agendadas</Empty>}
          </Card>
        )}
      </ScrollView>
      <Tabs items={['Fila', 'Citas']} value={tab} onChange={setTab} />
    </View>
  );
}
