import React, { useState } from 'react';
import { Text, ScrollView, ActivityIndicator, KeyboardAvoidingView, Keyboard } from 'react-native';
import { C, st } from '../theme';
import { Btn, Lbl, Field, ErrorBanner } from '../components/ui';
import { login, reenviarConfirmacion } from '../services/authService';

export default function LoginScreen({ onSession, goRegister, notice }) {
  const [correo, setCorreo] = useState('');
  const [pass, setPass] = useState('');
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const [pendiente, setPendiente] = useState(false);
  const [info, setInfo] = useState('');

  const submit = async () => {
    Keyboard.dismiss();
    if (!correo.trim() || !pass) return setErr('Escribe tu correo y contraseña');
    setBusy(true);
    try {
      const r = await login(correo.trim().toLowerCase(), pass);
      setPass('');
      await onSession(r);
    } catch (e) {
      setPendiente(e.status === 403);
      setErr(e.status === 401 ? 'Correo o contraseña incorrectos' : e.message);
    } finally {
      setBusy(false);
    }
  };

  const reenviar = async () => {
    Keyboard.dismiss();
    setBusy(true);
    try {
      await reenviarConfirmacion(correo.trim().toLowerCase());
      setErr('');
      setPendiente(false);
      setInfo('Te enviamos un nuevo correo de confirmación. Revisa tu bandeja (y el spam).');
    } catch (e) {
      setErr(e.message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior="padding">
    <ScrollView contentContainerStyle={st.centrado} keyboardShouldPersistTaps="handled">
      <Text style={st.titulo}>Consultorio Inteligente</Text>
      <Text style={st.subtitulo}>Inicia sesión para continuar</Text>
      <Field label="Correo" value={correo} onChange={(v) => { setCorreo(v); setErr(''); setPendiente(false); setInfo(''); }} kb="email-address" />
      <Field label="Contraseña" value={pass} onChange={(v) => { setPass(v); setErr(''); }} secure />
      <ErrorBanner msg={err} />
      {!!(info || notice) && !err && <Text style={{ color: C.ok }}>{info || notice}</Text>}
      {pendiente && !busy && <Btn kind="sec" label="Reenviar correo de confirmación" onPress={reenviar} />}
      {busy ? <ActivityIndicator color={C.teal} /> : <Btn label="Iniciar sesión" onPress={submit} />}
      <Btn kind="sec" label="Crear una cuenta" onPress={goRegister} disabled={busy} />
    </ScrollView>
    </KeyboardAvoidingView>
  );
}
