/**
 * Pantalla 10: Plantas (dentro de Más).
 * Lista de plantas con chip de conexión.
 */
import React from 'react';
import { Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Feather } from '@expo/vector-icons';
import { LinearGradient } from 'expo-linear-gradient';
import { useApp } from '../../context/AppContext';
import {
  Card,
  EmptyState,
  ScreenHeader,
  StatusChip,
} from '../../components';
import { plural } from '../../utils/formatters';
import { colors, radii, spacing, typography } from '../../theme';

export default function PlantsDevicesScreen({ navigation }) {
  const { plantas, activarPlanta, mostrarToast } = useApp();

  /** Sugerido: tocar una planta la define como planta activa. */
  const seleccionarPlanta = async (id) => {
    try {
      await activarPlanta(id);
      const planta = plantas.find((p) => p.id === id);
      mostrarToast('exito', `${planta?.nombre ?? 'Planta'} es ahora la planta activa.`);
    } catch (error) {
      mostrarToast('error', error.message);
    }
  };

  return (
    <SafeAreaView edges={['top']} style={styles.pantalla}>
      <ScrollView contentContainerStyle={styles.contenido} showsVerticalScrollIndicator={false}>
        {/* Encabezado */}
        <ScreenHeader
          title="Plantas"
          subtitle={`${plantas.length} ${plural(plantas.length, 'planta registrada', 'plantas registradas')}`}
        />

        {/* Estado vacío sin plantas */}
        {plantas.length === 0 ? (
          <EmptyState
            icon="leaf"
            title="Aún no hay plantas"
            description="Aún no se ha registrado ninguna planta."
          />
        ) : (
          <View style={styles.lista}>
            {plantas.map((planta) => (
              <Pressable
                key={planta.id}
                accessibilityRole="button"
                onPress={() => seleccionarPlanta(planta.id)}
                style={({ pressed }) => [pressed && styles.pulsado]}
              >
                <Card style={styles.tarjetaPlanta}>
                  <LinearGradient
                    colors={[planta.colorFoto, colors.primaryDark]}
                    start={{ x: 0, y: 0 }}
                    end={{ x: 1, y: 1 }}
                    style={styles.fotoPlanta}
                  />
                  <View style={styles.plantaTextos}>
                    <Text style={styles.plantaNombre} numberOfLines={1}>
                      {planta.nombre}
                    </Text>
                    <Text style={styles.plantaUbicacion} numberOfLines={1}>
                      {planta.ubicacion}
                    </Text>
                    <StatusChip
                      label={planta.enLinea ? 'En línea' : 'Sin conexión'}
                      tone={planta.enLinea ? 'success' : 'info'}
                      dot
                    />
                  </View>
                  <Feather name="chevron-right" size={18} color={colors.textTertiary} />
                </Card>
              </Pressable>
            ))}
          </View>
        )}
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  pantalla: {
    flex: 1,
    backgroundColor: colors.background,
  },
  contenido: {
    padding: spacing.screen,
    paddingBottom: spacing.xxxl,
    gap: spacing.lg,
  },
  pulsado: {
    opacity: 0.8,
  },
  lista: {
    gap: spacing.md,
  },
  tarjetaPlanta: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  fotoPlanta: {
    width: 56,
    height: 56,
    borderRadius: radii.md,
  },
  plantaTextos: {
    flex: 1,
    gap: 2,
  },
  plantaNombre: {
    ...typography.bodyBold,
    color: colors.textPrimary,
  },
  plantaUbicacion: {
    ...typography.caption,
    color: colors.textSecondary,
    marginBottom: spacing.xs,
  },
});
