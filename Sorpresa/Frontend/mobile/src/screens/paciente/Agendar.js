import React, { useState, useEffect } from 'react';
import { View, Text, TouchableOpacity, ScrollView, ActivityIndicator } from 'react-native';
import { C, st } from '../../theme';
import { Card, Lbl, Btn, ErrorBanner } from '../../components/ui';
import { getMisCitas, getDoctores, getOcupados, agendarCita, cancelarCita } from '../../services/pacienteService';
import { agregarPendiente } from '../../services/pendientes';
import { useActualizar } from '../../hooks/useActualizar';
import { parse } from '../../utils/format';
import { dias, slotsDelDia, vigentes, DURACION_MINUTOS } from '../../utils/horarios';

export default function Agendar({ ocupados, marcarOcupado, onListo }) {
  const opciones = dias();
  const [dia, setDia] = useState(opciones[0].iso);
  const [lista, setDoctores] = useState(null);
  const [citas, setCitas] = useState([]);
  const [doctorId, setDoctorId] = useState(null);
  const [sel, setSel] = useState(null);
  const [err, setErr] = useState('');
  const [errorDoctores, setErrorDoctores] = useState('');
  const [busy, setBusy] = useState(false);
  const [reservados, setReservados] = useState({ doctorId: null, horas: [] });

  async function cargar() {
    try {
      setDoctores(await getDoctores());
      setErrorDoctores('');
    } catch (e) {
      setErrorDoctores(e.message);
    }
    try {
      setCitas(await getMisCitas());
    } catch (e) {
      console.log(e);
    }
  }

  useActualizar(cargar, 30000);

  const doctor = lista?.find((d) => d.id === doctorId) || lista?.[0];

  async function cargarOcupados() {
    if (!doctor) return;
    try {
      setReservados({ doctorId: doctor.id, horas: await getOcupados(doctor.id) });
    } catch (e) {
      console.log(e);
    }
  }

  useEffect(() => {
    cargarOcupados();
  }, [doctor?.id]);

  useActualizar(cargarOcupados, 10000);

  const reservado = (fechaISO) => reservados.doctorId === doctor?.id
    && reservados.horas.some((h) => Math.abs(parse(h).getTime() - new Date(fechaISO).getTime()) < DURACION_MINUTOS * 60000);

  const clave = (fechaISO) => `${doctor?.id}|${fechaISO}`;

  const slots = slotsDelDia(dia).map((x) => ({
    ...x,
    usado: reservado(x.fechaHora) || ocupados.includes(clave(x.fechaHora)) || vigentes(citas).some((c) =>
      c.doctor === doctor?.nombre && parse(c.fechaHora).getTime() === new Date(x.fechaHora).getTime()),
  }));
  const elegido = slots.find((x) => x.fechaHora === sel && !x.usado && !x.pasado);

  const cambiarDia = (iso) => { setDia(iso); setSel(null); setErr(''); };

  const confirmar = async () => {
    setBusy(true); setErr('');
    const previas = vigentes(citas).map((c) => c.id);
    try {
      await agendarCita(doctor.id, elegido.fechaHora);
      for (const id of previas) await cancelarCita(id).catch(() => {});
      onListo();
    } catch (e) {
      if (e.sinConexion) {
        await agregarPendiente({ tipo: 'cita', doctorId: doctor.id, fechaHora: elegido.fechaHora, previas });
        onListo();
      } else {
        if (e.status === 409) marcarOcupado(clave(elegido.fechaHora));
        setErr(e.message);
        setSel(null);
      }
    }
    setBusy(false);
  };

  return (
    <ScrollView contentContainerStyle={st.body}>
      <ErrorBanner msg={err || errorDoctores} />
      <Card>
        <Lbl>Doctor</Lbl>
        {!lista && !errorDoctores ? <ActivityIndicator color={C.teal} /> : !doctor ? (
          <Text style={{ fontWeight: '700' }}>No hay doctores disponibles</Text>
        ) : (
          <View style={st.slots}>
            {lista.map((d) => (
              <TouchableOpacity key={d.id} onPress={() => { setDoctorId(d.id); setSel(null); }}
                style={[st.chip, doctor.id === d.id && { backgroundColor: C.teal }]}>
                <Text style={{ color: doctor.id === d.id ? '#fff' : C.ink, textAlign: 'center' }}>
                  {d.nombre}{d.especialidad ? ` · ${d.especialidad}` : ''}
                </Text>
              </TouchableOpacity>
            ))}
          </View>
        )}
      </Card>
      <Card>
        <Lbl>Día</Lbl>
        <View style={st.slots}>
          {opciones.map((d) => (
            <TouchableOpacity key={d.iso} onPress={() => cambiarDia(d.iso)} style={[st.slot, dia === d.iso && { backgroundColor: C.teal }]}>
              <Text style={{ color: dia === d.iso ? '#fff' : C.ink }}>{d.etiqueta}</Text>
            </TouchableOpacity>
          ))}
        </View>
      </Card>
      <Card>
        <Lbl>Horarios</Lbl>
        <View style={st.slots}>
          {slots.map((x) => {
            const activo = elegido?.fechaHora === x.fechaHora;
            return (
              <TouchableOpacity key={x.fechaHora} disabled={x.pasado || x.usado}
                onPress={() => setSel(x.fechaHora)}
                style={[st.slot, activo && { backgroundColor: C.teal }, x.pasado && { opacity: 0.35 }, x.usado && { backgroundColor: C.badS, borderColor: C.bad }]}>
                <Text style={{ color: x.usado ? C.bad : activo ? '#fff' : C.ink }}>{x.hora}</Text>
                {x.usado && <Text style={{ color: C.bad, fontSize: 10, fontWeight: '700' }}>Ocupado</Text>}
              </TouchableOpacity>
            );
          })}
        </View>
      </Card>
      <Btn label={elegido ? 'Confirmar cita · ' + elegido.hora : 'Elige un horario'} onPress={confirmar} disabled={!elegido || busy || !doctor} />
    </ScrollView>
  );
}
