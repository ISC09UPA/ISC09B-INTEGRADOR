import React, { useState } from 'react';
import { View, Text, ActivityIndicator, Image } from 'react-native';
import { C, st } from '../../theme';
import { Card, Row, Lbl, ErrorBanner } from '../../components/ui';
import { getSala } from '../../services/adminService';
import { useActualizar } from '../../hooks/useActualizar';
import { fechaHora } from '../../utils/format';

const Loading = () => <ActivityIndicator color={C.teal} style={{ marginTop: 20 }} />;

export default function Estado() {
  const [s, setSala] = useState(null);
  const [error, setError] = useState('');
  const [foto, setFoto] = useState(null);

  async function cargar() {
    try {
      const datos = await getSala();
      setSala(datos);
      setFoto((previa) => (datos.fotoUrl && (!previa || previa.marca !== datos.actualizadoEn || previa.fallo)
        ? { uri: datos.fotoUrl, marca: datos.actualizadoEn }
        : previa));
      setError('');
    } catch (e) {
      setError(e.message);
    }
  }

  useActualizar(cargar);

  if (!s && !error) return <Loading />;
  const over = s && s.capacidad > 0 && s.personas >= s.capacidad;
  return (<>
    <ErrorBanner msg={error} />
    {!!s?.alertasSinLeer && (
      <View style={st.alert}><Text><Text style={{ fontWeight: '700' }}>{s.alertasSinLeer} alerta(s) sin leer</Text> · revisa la pestaña Alertas</Text></View>
    )}
    {over && <View style={[st.alert, { borderColor: C.warn, backgroundColor: C.warnS }]}><Text><Text style={{ fontWeight: '700' }}>Sala llena</Text> · {s.personas} personas (capacidad {s.capacidad})</Text></View>}
    {s && (<>
      <Card>
        <Row><Lbl>Personas en la sala (última foto)</Lbl><Text style={{ fontWeight: '700' }}>{s.personas}{s.capacidad ? ` / ${s.capacidad}` : ''}</Text></Row>
        {s.capacidad > 0 && <View style={st.bar}><View style={[st.barI, { width: Math.min(100, (s.personas / s.capacidad) * 100) + '%', backgroundColor: over ? C.warn : C.teal }]} /></View>}
      </Card>
      <Card>
        <Row><Lbl>Foto de la sala</Lbl><Lbl>{s.actualizadoEn ? fechaHora(s.actualizadoEn) : ''}</Lbl></Row>
        {foto && !foto.fallo
          ? <Image source={{ uri: foto.uri }} resizeMode="cover" onError={() => setFoto((p) => p && { ...p, fallo: true })}
              style={{ width: '100%', aspectRatio: 16 / 9, borderRadius: 8, marginTop: 8, backgroundColor: C.line }} />
          : <Text style={{ marginTop: 8 }}>{s.fotoUrl ? 'No se pudo cargar la foto' : 'Todavía no hay foto de la sala'}</Text>}
      </Card>
      <Row style={{ gap: 8 }}>
        <Card style={{ flex: 1 }}><Lbl>En espera</Lbl><Text style={st.big}>{s.enEspera}</Text></Card>
        <Card style={{ flex: 1 }}><Lbl>En consulta</Lbl><Text style={st.big}>{s.enConsulta}</Text></Card>
      </Row>
    </>)}
  </>);
}
