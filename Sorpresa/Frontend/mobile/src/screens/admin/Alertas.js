import React, { useState } from 'react';
import { Text, ActivityIndicator } from 'react-native';
import { C } from '../../theme';
import { Card, Row, Lbl, Pill, Btn, ErrorBanner, Empty } from '../../components/ui';
import { getAlertas, leerAlerta } from '../../services/adminService';
import { getPendientes, agregarPendiente } from '../../services/pendientes';
import { useActualizar } from '../../hooks/useActualizar';
import { fechaHora } from '../../utils/format';

const Loading = () => <ActivityIndicator color={C.teal} style={{ marginTop: 20 }} />;

export default function Alertas() {
  const [data, setData] = useState(null);
  const [error, setError] = useState('');
  const [err, setErr] = useState('');
  const [pendientes, setPendientes] = useState([]);

  async function cargar() {
    try {
      setData(await getAlertas());
      setError('');
    } catch (e) {
      setError(e.message);
    }
  }

  useActualizar(async () => {
    cargar();
    setPendientes((await getPendientes()).filter((p) => p.tipo === 'alerta').map((p) => p.id));
  });

  const leer = async (id) => {
    setErr('');
    try {
      await leerAlerta(id);
      await cargar();
    } catch (e) {
      if (e.sinConexion) await agregarPendiente({ tipo: 'alerta', id });
      else setErr(e.message);
    }
  };
  if (!data && !error) return <Loading />;
  return (<>
    <ErrorBanner msg={err || error} />
    {(data || []).map((a) => (
      <Card key={a.id} style={!a.leida ? { borderColor: a.tipo === 'SalaLlena' ? C.warn : C.bad } : undefined}>
        <Row>
          <Pill t={a.tipo === 'SalaLlena' ? 'Sala llena' : 'Acceso denegado'} k={a.tipo === 'SalaLlena' ? 'warn' : 'bad'} />
          <Lbl>{fechaHora(a.creadoEn)}</Lbl>
        </Row>
        <Text>{a.mensaje}</Text>
        {!a.leida && (pendientes.includes(a.id)
          ? <Lbl>Se marcará como leída al recuperar la conexión</Lbl>
          : <Btn kind="sec" label="Marcar como leída" onPress={() => leer(a.id)} />)}
      </Card>
    ))}
    {!data?.length && <Empty>Sin alertas</Empty>}
  </>);
}
