import { useState } from 'react';
import { Text, TouchableOpacity, ScrollView, KeyboardAvoidingView, Platform, StyleSheet } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import Boton from '../components/Boton';
import Campo from '../components/Campo';
import { useAuth } from '../context/AuthContext';
import { registrar } from '../services/authService';
import { mensajeError } from '../api/client';
import { colores } from '../constants/theme';

// Registro de ciudadanos (los administradores se crean en la base de datos)
export default function RegistroScreen({ navigation }) {
  const { iniciarSesion } = useAuth();
  const [nombre, setNombre] = useState('');
  const [correo, setCorreo] = useState('');
  const [password, setPassword] = useState('');
  const [confirmacion, setConfirmacion] = useState('');
  const [errores, setErrores] = useState({});
  const [error, setError] = useState('');
  const [cargando, setCargando] = useState(false);

  function validar() {
    const e = {};
    if (nombre.trim().length < 3) e.nombre = 'Escribe tu nombre completo';
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(correo.trim())) e.correo = 'Correo no válido';
    if (password.length < 8) e.password = 'Mínimo 8 caracteres';
    else if (!/[a-zA-Z]/.test(password) || !/\d/.test(password)) e.password = 'Combina letras y números';
    if (confirmacion !== password) e.confirmacion = 'Las contraseñas no coinciden';
    setErrores(e);
    return Object.keys(e).length === 0;
  }

  async function crearCuenta() {
    if (!validar()) return;
    try {
      setCargando(true);
      setError('');
      await iniciarSesion(await registrar(nombre, correo, password));
    } catch (err) {
      setError(mensajeError(err, 'No se pudo crear la cuenta'));
    } finally {
      setCargando(false);
    }
  }

  return (
    <SafeAreaView style={styles.pantalla}>
      <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
        <ScrollView contentContainerStyle={styles.contenedor} keyboardShouldPersistTaps="handled">
          <TouchableOpacity onPress={() => navigation.goBack()}>
            <Text style={styles.volver}>‹ Regresar</Text>
          </TouchableOpacity>
          <Text style={styles.titulo}>Crear cuenta</Text>

          <Campo etiqueta="Nombre completo" value={nombre} onChangeText={setNombre} autoCapitalize="words" error={errores.nombre} />
          <Campo etiqueta="Correo" value={correo} onChangeText={setCorreo} keyboardType="email-address" autoCapitalize="none" error={errores.correo} />
          <Campo etiqueta="Contraseña" value={password} onChangeText={setPassword} secreto autoCapitalize="none" placeholder="8+ letras y números" error={errores.password} />
          <Campo etiqueta="Confirmar contraseña" value={confirmacion} onChangeText={setConfirmacion} secreto autoCapitalize="none" error={errores.confirmacion} onSubmitEditing={crearCuenta} />

          {error !== '' && <Text style={styles.error}>{error}</Text>}

          <Boton titulo="Crear cuenta" onPress={crearCuenta} cargando={cargando} style={{ marginTop: 22 }} />
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  pantalla: { flex: 1, backgroundColor: colores.fondo },
  contenedor: { padding: 24, maxWidth: 480, width: '100%', alignSelf: 'center' },
  volver: { color: colores.gris, fontSize: 15, marginBottom: 18, marginTop: 4 },
  titulo: { fontSize: 28, fontWeight: '700', color: colores.texto },
  error: { color: colores.rojo, marginTop: 12, fontSize: 13 },
});
