import React, { useState, useEffect, useCallback } from 'react';
import { View, Text, TouchableOpacity, StyleSheet, ActivityIndicator } from 'react-native';
import * as SplashScreen from 'expo-splash-screen';
import * as SecureStore from 'expo-secure-store';
import { StatusBar } from 'expo-status-bar';
import { SafeAreaView } from 'react-native-safe-area-context';

import LoginScreen     from './src/screens/LoginScreen';
import RegisterScreen  from './src/screens/RegisterScreen';
import AdminScreen     from './src/screens/AdminScreen';
import DoctorScreen    from './src/screens/DoctorScreen';
import PacienteScreen  from './src/screens/PacienteScreen';

import { setToken, setSesionVencida } from './src/api/client';
import { getMiPerfil } from './src/services/authService';
import { borrarSesion } from './src/storage/local';
import { useMonitor } from './src/hooks/useMonitor';
import EstadoConexion from './src/components/EstadoConexion';
import { C, st } from './src/theme';

const TOKEN_KEY = 'auth_token';

const saveToken  = (t) => SecureStore.setItemAsync(TOKEN_KEY, t).catch(() => {});
const clearToken = () => SecureStore.deleteItemAsync(TOKEN_KEY).catch(() => {});

const normalizaRol = (r) => {
  const v = String(r || '').toLowerCase();
  if (v.startsWith('admin')) return 'admin';
  if (v === 'doctor' || v === 'paciente') return v;
  return null;
};

export default function App() {
  const [booting, setBooting] = useState(true);
  const [bootError, setBootError] = useState('');
  const [session, setSession] = useState(null);
  const [auth, setAuth] = useState('login');
  const [notice, setNotice] = useState('');

  const logout = useCallback(async () => {
    setToken(null);
    await clearToken();
    await borrarSesion();
    setSession(null);
    setAuth('login');
  }, []);

  const abrirSesion = useCallback(async (token) => {
    setToken(token);
    const me = await getMiPerfil();
    const rol = normalizaRol(me.rol);
    if (!rol) throw new Error(`Rol "${me.rol}" no soportado en esta app`);
    setSession({ id: String(me.id), nombre: me.nombre, rol, tag: me.tag ?? (rol === 'paciente' ? `APP-${me.id}` : null) });
  }, []);

  const onSession = useCallback(async (loginResp) => {
    try {
      await borrarSesion();
      await abrirSesion(loginResp.token);
      await saveToken(loginResp.token);
    } catch (e) {
      setToken(null);
      throw e;
    }
  }, [abrirSesion]);

  const intentarRestaurar = useCallback(async () => {
    setBootError('');
    setBooting(true);
    try {
      const token = await SecureStore.getItemAsync(TOKEN_KEY).catch(() => null);
      if (token) await abrirSesion(token);
    } catch (e) {
      if (e.status === 401) await logout();
      else setBootError(e.message);
    } finally {
      setBooting(false);
      SplashScreen.hideAsync();
    }
  }, [abrirSesion, logout]);

  useEffect(() => {
    setSesionVencida(logout);
    intentarRestaurar();
  }, [intentarRestaurar, logout]);

  useMonitor(session);

  return (
    <SafeAreaView style={st.safe}>
      <StatusBar style="dark" />
      <View style={styles.contenido}>
      <EstadoConexion />
      {booting && (
        <View style={styles.center}><ActivityIndicator size="large" color={C.teal} /></View>
      )}

      {!booting && !!bootError && (
        <View style={styles.center}>
          <Text style={{ color: C.bad, textAlign: 'center', marginBottom: 12 }}>{bootError}</Text>
          <TouchableOpacity onPress={intentarRestaurar}><Text style={styles.link}>Reintentar</Text></TouchableOpacity>
          <TouchableOpacity onPress={logout} style={{ marginTop: 16 }}><Text style={styles.link}>Cerrar sesión</Text></TouchableOpacity>
        </View>
      )}

      {!booting && !bootError && !session && auth === 'login' && (
        <LoginScreen
          onSession={onSession}
          notice={notice}
          goRegister={() => { setNotice(''); setAuth('register'); }}
        />
      )}
      {!booting && !bootError && !session && auth === 'register' && (
        <RegisterScreen goLogin={(msg = '') => { setNotice(msg); setAuth('login'); }} />
      )}

      {!booting && !bootError && session?.rol === 'admin' && (
        <AdminScreen nombre={session.nombre} onLogout={logout} />
      )}
      {!booting && !bootError && session?.rol === 'doctor' && (
        <DoctorScreen nombre={session.nombre} onLogout={logout} />
      )}
      {!booting && !bootError && session?.rol === 'paciente' && (
        <PacienteScreen nombre={session.nombre} tag={session.tag} onLogout={logout} />
      )}
      </View>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  contenido: { flex: 1, width: '100%', maxWidth: 600, alignSelf: 'center' },
  center: { flex: 1, alignItems: 'center', justifyContent: 'center', padding: 24 },
  link: { color: C.teal, fontWeight: '700', fontSize: 16 },
});
