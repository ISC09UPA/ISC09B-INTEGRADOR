import { useState } from 'react';
import {
  View,
  Text,
  TextInput,
  Pressable,
  StyleSheet,
  KeyboardAvoidingView,
  Platform,
  ScrollView,
  ActivityIndicator,
} from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { auth } from '../api';
import { MensajeError } from '../components/EstadoCarga';
import { colors, radius } from '../theme';

const MIN_CONTRASENA = 8; // Igual que [MinLength(8)] en el back.

/**
 * "¿Olvidaste tu contraseña?" en tres pasos:
 *   1. correo → el back manda un código de 6 dígitos (Azure Communication Services · Email)
 *   2. código + contraseña nueva
 *   3. listo → regresa al login
 */
export default function RecoverPasswordScreen({ onVolver }) {
  const [paso, setPaso] = useState('correo'); // 'correo' | 'codigo' | 'listo'
  const [correo, setCorreo] = useState('');
  const [codigo, setCodigo] = useState('');
  const [contrasena, setContrasena] = useState('');
  const [enviando, setEnviando] = useState(false);
  const [error, setError] = useState(null);
  const [reenviado, setReenviado] = useState(false);

  const correoValido = correo.trim().includes('@');
  const codigoValido = /^\d{6}$/.test(codigo);
  const contrasenaCorta = contrasena.length > 0 && contrasena.length < MIN_CONTRASENA;
  const nuevaValida = codigoValido && contrasena.length >= MIN_CONTRASENA;

  const ejecutar = async (llamada) => {
    if (enviando) return;
    setEnviando(true);
    setError(null);
    try {
      await llamada();
    } catch (err) {
      setError(err.message); // 400: "El código no es válido o ya venció."
    } finally {
      setEnviando(false);
    }
  };

  const pedirCodigo = (reenviar = false) =>
    ejecutar(async () => {
      await auth.recuperar(correo.trim());
      setReenviado(reenviar);
      setPaso('codigo');
    });

  const cambiar = () =>
    ejecutar(async () => {
      await auth.restablecer({ correo: correo.trim(), codigo, nuevaContrasena: contrasena });
      setPaso('listo');
    });

  return (
    <KeyboardAvoidingView style={styles.root} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <ScrollView contentContainerStyle={styles.scroll} keyboardShouldPersistTaps="handled">
        <View style={styles.hero}>
          <Pressable style={styles.back} onPress={onVolver}>
            <Ionicons name="chevron-back" size={20} color={colors.green900} />
          </Pressable>
          <Text style={styles.title}>Recuperar contraseña</Text>
          <Text style={styles.subtitle}>
            {paso === 'correo'
              ? 'Te mandaremos un código de 6 dígitos al correo de tu cuenta.'
              : paso === 'codigo'
                ? `Escribe el código que mandamos a ${correo.trim()} y tu contraseña nueva.`
                : 'Tu contraseña quedó cambiada.'}
          </Text>
        </View>

        <View style={styles.sheet}>
          {paso === 'correo' && (
            <>
              <Campo
                label="Correo"
                value={correo}
                onChangeText={setCorreo}
                placeholder="tu@correo.com"
                keyboardType="email-address"
                autoCapitalize="none"
              />
              <MensajeError mensaje={error} />
              <Boton texto="Enviar código" onPress={() => pedirCodigo()} activo={correoValido} enviando={enviando} />
            </>
          )}

          {paso === 'codigo' && (
            <>
              <Campo
                label="Código"
                value={codigo}
                onChangeText={(t) => setCodigo(t.replace(/\D/g, '').slice(0, 6))}
                placeholder="123456"
                keyboardType="number-pad"
                style={[styles.input, styles.inputCodigo]}
              />
              <Campo
                label="Contraseña nueva"
                value={contrasena}
                onChangeText={setContrasena}
                placeholder="Mínimo 8 caracteres"
                secureTextEntry
              />
              {contrasenaCorta && (
                <Text style={styles.hint}>La contraseña debe tener al menos {MIN_CONTRASENA} caracteres.</Text>
              )}

              <View style={styles.note}>
                <Ionicons name="mail-outline" size={18} color={colors.inkSoft} />
                <Text style={styles.noteText}>
                  {reenviado
                    ? 'Si tu correo tiene cuenta, te mandamos otro código. '
                    : 'Si tu correo tiene cuenta, ya te llegó el código. '}
                  Revisa también la carpeta de spam. El código vence en 15 minutos.
                </Text>
              </View>

              <MensajeError mensaje={error} />
              <Boton texto="Cambiar contraseña" onPress={cambiar} activo={nuevaValida} enviando={enviando} />

              <Pressable style={styles.linkBtn} onPress={() => pedirCodigo(true)} disabled={enviando}>
                <Text style={styles.linkText}>Mandar otro código</Text>
              </Pressable>
            </>
          )}

          {paso === 'listo' && (
            <>
              <View style={styles.listo}>
                <Ionicons name="checkmark-circle" size={56} color={colors.green700} />
                <Text style={styles.listoText}>Ya puedes iniciar sesión con tu contraseña nueva.</Text>
              </View>
              <Boton texto="Iniciar sesión" onPress={onVolver} activo enviando={false} />
            </>
          )}
        </View>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

function Campo({ label, style, ...props }) {
  return (
    <View style={styles.field}>
      <Text style={styles.label}>{label}</Text>
      <TextInput style={style ?? styles.input} placeholderTextColor="#8a9b92" autoCorrect={false} {...props} />
    </View>
  );
}

function Boton({ texto, onPress, activo, enviando }) {
  return (
    <Pressable
      onPress={onPress}
      disabled={!activo || enviando}
      style={({ pressed }) => [
        styles.btnPrimary,
        pressed && { opacity: 0.85 },
        (!activo || enviando) && { opacity: 0.5 },
      ]}
    >
      {enviando ? <ActivityIndicator color={colors.green900} /> : <Text style={styles.btnPrimaryText}>{texto}</Text>}
    </Pressable>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.green900 },
  scroll: { flexGrow: 1 },

  hero: { paddingTop: 60, paddingHorizontal: 28, paddingBottom: 32, gap: 12 },
  back: {
    width: 40,
    height: 40,
    borderRadius: 20,
    backgroundColor: colors.green100,
    alignItems: 'center',
    justifyContent: 'center',
  },
  title: { marginTop: 12, fontSize: 30, fontWeight: '800', color: '#fff' },
  subtitle: { fontSize: 15, lineHeight: 22, color: colors.green100 },

  sheet: {
    flex: 1,
    backgroundColor: colors.surface,
    borderTopLeftRadius: radius.xl,
    borderTopRightRadius: radius.xl,
    padding: 28,
    paddingBottom: 36,
    gap: 16,
  },
  field: { gap: 6 },
  label: { fontSize: 13, fontWeight: '600', color: colors.inkSoft },
  input: {
    paddingVertical: 14,
    paddingHorizontal: 16,
    borderWidth: 1,
    borderColor: colors.border,
    borderRadius: radius.md,
    fontSize: 15,
    color: colors.ink,
  },
  inputCodigo: {
    paddingVertical: 14,
    paddingHorizontal: 16,
    borderWidth: 1,
    borderColor: colors.border,
    borderRadius: radius.md,
    fontSize: 24,
    fontWeight: '800',
    letterSpacing: 8,
    textAlign: 'center',
    color: colors.ink,
  },
  hint: { fontSize: 12, color: colors.red, marginTop: -8 },

  note: {
    flexDirection: 'row',
    gap: 8,
    alignItems: 'flex-start',
    backgroundColor: colors.green50,
    borderRadius: radius.md,
    padding: 12,
  },
  noteText: { flex: 1, fontSize: 12, lineHeight: 18, color: colors.inkSoft },

  btnPrimary: {
    marginTop: 4,
    paddingVertical: 16,
    borderRadius: radius.lg,
    backgroundColor: colors.green700,
    alignItems: 'center',
  },
  btnPrimaryText: { color: colors.green900, fontSize: 16, fontWeight: '700' },

  linkBtn: { alignSelf: 'center', paddingVertical: 4 },
  linkText: { fontSize: 14, fontWeight: '600', color: colors.red },

  listo: { alignItems: 'center', gap: 12, paddingVertical: 12 },
  listoText: { fontSize: 15, lineHeight: 22, textAlign: 'center', color: colors.ink },
});
