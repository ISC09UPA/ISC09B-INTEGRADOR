import React, { useState } from 'react';
import { Text, ScrollView, ActivityIndicator, KeyboardAvoidingView, Keyboard } from 'react-native';
import { C, st } from '../theme';
import { Btn, Lbl, Field, ErrorBanner } from '../components/ui';
import { register } from '../services/authService';

export default function RegisterScreen({ goLogin }) {
  const [f, setF] = useState({ name: '', email: '', pass: '', pass2: '' });
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const set = (k) => (v) => { setF({ ...f, [k]: v }); setErr(''); };

  const submit = async () => {
    Keyboard.dismiss();
    const correo = f.email.trim().toLowerCase();
    if (f.name.trim().length < 2) return setErr('Escribe tu nombre');
    if (!/^\S+@\S+\.\S+$/.test(correo)) return setErr('Correo no válido');
    if (f.pass.length < 8) return setErr('La contraseña debe tener al menos 8 caracteres');
    if (f.pass.length > 72) return setErr('La contraseña no puede pasar de 72 caracteres');
    if (f.pass !== f.pass2) return setErr('Las contraseñas no coinciden');
    setBusy(true);
    try {
      await register(f.name.trim(), correo, f.pass);
      goLogin('Cuenta creada. Te enviamos un correo: confírmalo y luego inicia sesión.');
    } catch (e) {
      setErr(e.message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior="padding">
    <ScrollView contentContainerStyle={st.centrado} keyboardShouldPersistTaps="handled">
      <Text style={st.titulo}>Crear cuenta</Text>
      <Text style={st.subtitulo}>Regístrate como paciente</Text>
      <Field label="Nombre completo" value={f.name} onChange={set('name')} />
      <Field label="Correo" value={f.email} onChange={set('email')} kb="email-address" />
      <Field label="Contraseña" value={f.pass} onChange={set('pass')} secure />
      <Field label="Confirmar contraseña" value={f.pass2} onChange={set('pass2')} secure />
      <ErrorBanner msg={err} />
      {busy ? <ActivityIndicator color={C.teal} /> : <Btn label="Crear cuenta" onPress={submit} />}
      <Btn kind="sec" label="Ya tengo cuenta" onPress={() => goLogin('')} disabled={busy} />
    </ScrollView>
    </KeyboardAvoidingView>
  );
}
