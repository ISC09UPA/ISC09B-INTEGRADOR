import React, { useState } from 'react';
import { View, ScrollView } from 'react-native';
import { st } from '../theme';
import { Tabs, Header } from '../components/ui';
import Estado from './admin/Estado';
import Alertas from './admin/Alertas';
import Analisis from './admin/Analisis';

export default function AdminScreen({ nombre, onLogout }) {
  const [tab, setTab] = useState('Estado');
  return (
    <View style={{ flex: 1 }}>
      <Header sub={`Administrador · ${nombre}`} title={tab} onBack={onLogout} />
      <ScrollView contentContainerStyle={st.body}>
        {tab === 'Estado' && <Estado />}
        {tab === 'Alertas' && <Alertas />}
        {tab === 'Análisis' && <Analisis />}
      </ScrollView>
      <Tabs items={['Estado', 'Alertas', 'Análisis']} value={tab} onChange={setTab} />
    </View>
  );
}
