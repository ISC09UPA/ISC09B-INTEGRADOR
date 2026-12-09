import { useEffect } from 'react';
import { View, ActivityIndicator } from 'react-native';
import { NavigationContainer, DarkTheme, createNavigationContainerRef } from '@react-navigation/native';
import { createNativeStackNavigator } from '@react-navigation/native-stack';
import { createBottomTabNavigator } from '@react-navigation/bottom-tabs';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { StatusBar } from 'expo-status-bar';
import { Ionicons } from '@expo/vector-icons';

import { AuthProvider, useAuth } from './context/AuthContext';
import { AlertasProvider, useAlertas } from './context/AlertasContext';
import { escucharToques } from './services/notificaciones';
import { colores } from './constants/theme';

import LoginScreen from './screens/LoginScreen';
import RegistroScreen from './screens/RegistroScreen';
// Administrador
import CruceScreen from './screens/CruceScreen';
import CamaraScreen from './screens/CamaraScreen';
import EstadisticasScreen from './screens/EstadisticasScreen';
import AlertasScreen from './screens/AlertasScreen';
// Ciudadano
import TraficoScreen from './screens/TraficoScreen';
import ReportarScreen from './screens/ReportarScreen';

const Stack = createNativeStackNavigator();
const Tab = createBottomTabNavigator();
const navegacion = createNavigationContainerRef();

const tema = {
  ...DarkTheme,
  colors: { ...DarkTheme.colors, background: colores.fondo, card: colores.barra, border: colores.linea, primary: colores.claro },
};

// Barra inferior: iconos en gris, la pestaña activa en gris claro
function opcionesTab(iconos) {
  return ({ route }) => ({
    headerShown: false,
    tabBarIcon: ({ color, size }) => <Ionicons name={iconos[route.name]} color={color} size={size} />,
    tabBarActiveTintColor: colores.texto,
    tabBarInactiveTintColor: '#7a7a7a',
    tabBarStyle: { backgroundColor: colores.barra, borderTopColor: colores.linea },
  });
}

// Administrador: estado y control del cruce, cámara, estadísticas y alertas/reportes
function AdminTabs() {
  const { pendientes } = useAlertas();
  return (
    <Tab.Navigator
      screenOptions={opcionesTab({
        Cruce: 'git-network-outline',
        Camara: 'videocam-outline',
        Estadisticas: 'bar-chart-outline',
        Alertas: 'notifications-outline',
      })}
    >
      <Tab.Screen name="Cruce" component={CruceScreen} />
      <Tab.Screen name="Camara" component={CamaraScreen} options={{ title: 'Cámara' }} />
      <Tab.Screen name="Estadisticas" component={EstadisticasScreen} options={{ title: 'Estadísticas' }} />
      <Tab.Screen
        name="Alertas"
        component={AlertasScreen}
        options={{
          tabBarBadge: pendientes > 0 ? (pendientes > 99 ? '99+' : pendientes) : undefined,
          tabBarBadgeStyle: { backgroundColor: colores.claro, color: colores.oscuro, fontSize: 10 },
        }}
      />
    </Tab.Navigator>
  );
}

function Admin() {
  return (
    <AlertasProvider>
      <AdminTabs />
    </AlertasProvider>
  );
}

// Ciudadano: tráfico en tiempo real y reportes con foto
function Ciudadano() {
  return (
    <Tab.Navigator screenOptions={opcionesTab({ Trafico: 'map-outline', Reportar: 'camera-outline' })}>
      <Tab.Screen name="Trafico" component={TraficoScreen} options={{ title: 'Tráfico' }} />
      <Tab.Screen name="Reportar" component={ReportarScreen} />
    </Tab.Navigator>
  );
}

function Navegacion() {
  const { usuario, cargando } = useAuth();

  // Al tocar la notificación de una alerta se abre la pestaña "Alertas"
  useEffect(
    () =>
      escucharToques((datos) => {
        if (datos?.pantalla === 'Alertas' && usuario?.rol === 'admin' && navegacion.isReady()) {
          navegacion.navigate('Admin', { screen: 'Alertas' });
        }
      }),
    [usuario]
  );

  if (cargando) {
    return (
      <View style={{ flex: 1, backgroundColor: colores.fondo, justifyContent: 'center' }}>
        <ActivityIndicator color={colores.claro} />
      </View>
    );
  }

  return (
    <NavigationContainer theme={tema} ref={navegacion}>
      <Stack.Navigator screenOptions={{ headerShown: false }}>
        {!usuario ? (
          <>
            <Stack.Screen name="Login" component={LoginScreen} />
            <Stack.Screen name="Registro" component={RegistroScreen} />
          </>
        ) : usuario.rol === 'admin' ? (
          <Stack.Screen name="Admin" component={Admin} />
        ) : (
          <Stack.Screen name="Ciudadano" component={Ciudadano} />
        )}
      </Stack.Navigator>
    </NavigationContainer>
  );
}

export default function App() {
  return (
    <SafeAreaProvider>
      <AuthProvider>
        <StatusBar style="light" />
        <Navegacion />
      </AuthProvider>
    </SafeAreaProvider>
  );
}
