import React, { useState } from 'react';
import { View } from 'react-native';
import { Tabs, Header } from '../components/ui';
import MiTurno from './paciente/MiTurno';
import Agendar from './paciente/Agendar';
import LlaveNfcScreen from './LlaveNfcScreen';

const TABS = ['Mi turno', 'Agendar', 'Mi pase'];

export default function PacienteScreen({ nombre, tag, onLogout }) {
  const [tab, setTab] = useState('Mi turno');
  const [ocupados, setOcupados] = useState([]);

  return (
    <View style={{ flex: 1 }}>
      <Header sub={'Paciente · ' + nombre} title={tab} onBack={onLogout} />
      {tab === 'Mi turno' && <MiTurno goAgendar={() => setTab('Agendar')} goPase={() => setTab('Mi pase')} />}
      {tab === 'Agendar' && (
        <Agendar
          ocupados={ocupados}
          marcarOcupado={(clave) => setOcupados((lista) => [...lista, clave])}
          onListo={() => setTab('Mi turno')}
        />
      )}
      {tab === 'Mi pase' && <View style={{ flex: 1 }}><LlaveNfcScreen tag={tag} /></View>}
      <Tabs items={TABS} value={tab} onChange={setTab} />
    </View>
  );
}
