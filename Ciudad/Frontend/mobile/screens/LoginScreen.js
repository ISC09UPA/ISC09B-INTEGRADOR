import { useState } from 'react';
import { Text, TouchableOpacity, ScrollView, KeyboardAvoidingView, Platform, StyleSheet } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import Boton from '../components/Boton';
import Campo from '../components/Campo';
import Segmentado from '../components/Segmentado';
import { useAuth } from '../context/AuthContext';
import { login } from '../services/authService';
import { mensajeError, URL_USUARIOS } from '../api/client';
import { colores } from '../constants/theme';

// Usuarios de prueba (solo se precargan en modo desarrollo)
const DEMO = { admin: 'admin@crucesmart.mx', ciudadano: 'ana@email.com' };

export default function LoginScreen({ navigation }) {
  const { iniciarSesion, aviso } = useAuth();
  const [rol, setRol] = useState('admin');
  const [correo, setCorreo] = useState(__DEV__ ? DEMO.admin : '');
  const [password, setPassword] = useState(__DEV__ ? '12345678' : '');
  const [error, setError] = useState('');
  const [cargando, setCargando] = useState(false);

  function cambiarRol(nuevo) {
    setRol(nuevo);
    if (__DEV__) setCorreo(DEMO[nuevo]);
    setError('');
  }

  async function entrar() {
    if (!correo.trim() || !password) {
      setError('Escribe tu correo y contraseña');
      return;
    }
    try {
      setCargando(true);
      setError('');
      await iniciarSesion(await login(correo, password, rol));   // con sesión, la navegación cambia sola
    } catch (err) {
      setError(mensajeError(err, 'No se pudo iniciar sesión'));
    } finally {
      setCargando(false);
    }
  }

  return (
    <SafeAreaView style={styles.pantalla}>
      <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
        <ScrollView contentContainerStyle={styles.contenedor} keyboardShouldPersistTaps="handled">
          <Text style={styles.marca}>CruceSmart</Text>
          <Text style={styles.descripcion}>Semáforo inteligente</Text>

          {!!aviso && <Text style={styles.aviso}>{aviso}</Text>}

          <Segmentado
            opciones={[
              { valor: 'admin', texto: 'Administrador' },
              { valor: 'ciudadano', texto: 'Ciudadano' },
            ]}
            valor={rol}
            onCambiar={cambiarRol}
          />

          <Campo etiqueta="Correo" value={correo} onChangeText={setCorreo} keyboardType="email-address" autoCapitalize="none" autoComplete="email" placeholder="tu@correo.com" />
          <Campo etiqueta="Contraseña" value={password} onChangeText={setPassword} secreto autoCapitalize="none" onSubmitEditing={entrar} returnKeyType="go" />

          {error !== '' && <Text style={styles.error}>{error}</Text>}

          <Boton titulo="Entrar" onPress={entrar} cargando={cargando} style={{ marginTop: 22 }} />

          {rol === 'ciudadano' && (
            <TouchableOpacity style={{ marginTop: 18, alignItems: 'center' }} onPress={() => navigation.navigate('Registro')}>
              <Text style={styles.link}>Crear cuenta</Text>
            </TouchableOpacity>
          )}

          {__DEV__ && <Text style={styles.servidor}>Servidor: {URL_USUARIOS}</Text>}
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  pantalla: { flex: 1, backgroundColor: colores.fondo },
  contenedor: { padding: 24, paddingTop: 48, maxWidth: 480, width: '100%', alignSelf: 'center' },
  marca: { fontSize: 32, fontWeight: '800', color: colores.texto },
  descripcion: { fontSize: 15, color: colores.gris, marginTop: 4, marginBottom: 28 },
  aviso: { color: colores.texto, backgroundColor: colores.tarjeta2, borderRadius: 8, padding: 10, marginBottom: 12 },
  error: { color: colores.rojo, marginTop: 12, fontSize: 13 },
  link: { color: colores.claro, fontWeight: '700', fontSize: 14, textDecorationLine: 'underline' },
  servidor: { textAlign: 'center', color: colores.linea, fontSize: 11, marginTop: 28 },
});
