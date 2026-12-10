import { useCallback, useEffect, useMemo, useRef, useState, type ComponentRef } from 'react';
import type { WebViewMessageEvent } from 'react-native-webview';
import { WebView } from 'react-native-webview';

import type { CategoriaTienda, CredencialMapaDto } from '@/api/types';
import { colors } from '@/theme';

/** Datos mínimos de una tienda para pintar su pin. */
export interface TiendaPin {
  id: string;
  nombre: string;
  categoria: CategoriaTienda;
  lat: number;
  lon: number;
}

interface Props {
  usuario: { lat: number; lon: number } | null;
  tiendas: TiendaPin[];
  credencial: CredencialMapaDto;
  seleccionada: string | null;
  onSeleccionar: (id: string) => void;
  /** El WebView no pudo cargar el SDK o el mapa; la lista de abajo sigue funcionando. */
  onFallo?: () => void;
}

/** Lo que recibe el HTML del mapa: se serializa con JSON.stringify, nunca por concatenación. */
interface CargaMapa {
  usuario: { lat: number; lon: number } | null;
  tiendas: TiendaPin[];
  seleccionada: string | null;
  credencial: { tipo: CredencialMapaDto['tipo']; valor: string; clientId: string | null };
}

const COLORES_CATEGORIA: Record<CategoriaTienda, string> = {
  Super: colors.green,
  Mini: colors.brand,
  Abarrotes: colors.warning,
};

/**
 * HTML del mapa: Azure Maps Web SDK v3 cargado desde el CDN oficial.
 * React Native le pasa los datos por `window.__SPENCER_CARGA` (inyección previa a la carga) y,
 * después, por `window.__spencerMapa(datos)` con injectJavaScript.
 */
const HTML_MAPA = `<!DOCTYPE html>
<html lang="es">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=1, user-scalable=no" />
<link rel="stylesheet" href="https://atlas.microsoft.com/sdk/javascript/mapcontrol/3/atlas.min.css" />
<style>
  html, body { height: 100%; margin: 0; padding: 0; background: ${colors.surface}; overflow: hidden; }
  #mapa { position: absolute; inset: 0; }
  .pin {
    width: 28px; height: 28px; border-radius: 14px; border: 2px solid #FFFFFF;
    color: #FFFFFF; font: 700 13px/24px -apple-system, Roboto, sans-serif; text-align: center;
    box-shadow: 0 1px 4px rgba(0, 0, 0, 0.35); cursor: pointer;
  }
  .pin-sel {
    width: 36px; height: 36px; border-radius: 18px; border: 3px solid ${colors.black};
    font-size: 15px; line-height: 30px;
  }
  .usuario {
    width: 16px; height: 16px; border-radius: 8px; background: ${colors.black};
    border: 3px solid #FFFFFF; box-shadow: 0 0 0 4px rgba(17, 17, 17, 0.18);
  }
</style>
<script src="https://atlas.microsoft.com/sdk/javascript/mapcontrol/3/atlas.min.js"></script>
</head>
<body>
<div id="mapa"></div>
<script>
(function () {
  var COLORES = ${JSON.stringify(COLORES_CATEGORIA)};
  var mapa = null;
  var listo = false;
  var pendiente = null;
  var marcadores = [];

  function enviar(mensaje) {
    if (window.ReactNativeWebView) window.ReactNativeWebView.postMessage(JSON.stringify(mensaje));
  }

  function escapar(texto) {
    return String(texto == null ? '' : texto).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }

  function crearMapa(carga) {
    if (mapa) return;
    if (typeof atlas === 'undefined') {
      enviar({ tipo: 'error', motivo: 'sdk' });
      return;
    }

    var authOptions;
    if (carga.credencial.tipo === 'clave') {
      authOptions = { authType: 'subscriptionKey', subscriptionKey: carga.credencial.valor };
    } else {
      authOptions = {
        authType: 'anonymous',
        clientId: carga.credencial.clientId || '',
        getToken: function (resolve, reject) {
          if (carga.credencial.valor) resolve(carga.credencial.valor);
          else reject(new Error('Sin token de Azure Maps'));
        }
      };
    }

    var centro = [-102.29, 21.88];
    if (carga.usuario) centro = [carga.usuario.lon, carga.usuario.lat];
    else if (carga.tiendas && carga.tiendas.length) centro = [carga.tiendas[0].lon, carga.tiendas[0].lat];

    try {
      mapa = new atlas.Map('mapa', {
        center: centro,
        zoom: 12,
        view: 'Auto',
        showLogo: false,
        showFeedbackLink: false,
        authOptions: authOptions
      });
    } catch (e) {
      enviar({ tipo: 'error', motivo: 'mapa' });
      return;
    }

    mapa.events.add('ready', function () {
      listo = true;
      enviar({ tipo: 'listo' });
      if (pendiente) pintar(pendiente);
    });
    mapa.events.add('error', function () {
      enviar({ tipo: 'error', motivo: 'mapa' });
    });
  }

  function pintar(carga) {
    if (!mapa || !listo) {
      pendiente = carga;
      return;
    }

    for (var i = 0; i < marcadores.length; i++) mapa.markers.remove(marcadores[i]);
    marcadores = [];

    var puntos = [];
    if (carga.usuario) {
      var propio = new atlas.HtmlMarker({
        position: [carga.usuario.lon, carga.usuario.lat],
        anchor: 'center',
        htmlContent: '<div class="usuario"></div>'
      });
      mapa.markers.add(propio);
      marcadores.push(propio);
      puntos.push([carga.usuario.lon, carga.usuario.lat]);
    }

    (carga.tiendas || []).forEach(function (tienda) {
      var color = COLORES[tienda.categoria] || '${colors.text}';
      var elegida = carga.seleccionada != null && String(carga.seleccionada) === String(tienda.id);
      var marcador = new atlas.HtmlMarker({
        position: [tienda.lon, tienda.lat],
        anchor: 'center',
        htmlContent:
          '<div class="pin' + (elegida ? ' pin-sel' : '') + '" style="background:' + color + '">' +
          escapar(String(tienda.nombre || '?').charAt(0).toUpperCase()) +
          '</div>'
      });
      mapa.markers.add(marcador);
      marcadores.push(marcador);
      mapa.events.add('click', marcador, function () {
        enviar({ tipo: 'pin', id: String(tienda.id) });
      });
      puntos.push([tienda.lon, tienda.lat]);
    });

    if (carga.seleccionada != null) {
      var escogida = (carga.tiendas || []).filter(function (t) {
        return String(t.id) === String(carga.seleccionada);
      })[0];
      if (escogida) {
        mapa.setCamera({ center: [escogida.lon, escogida.lat], zoom: 15 });
        return;
      }
    }

    if (puntos.length > 1) {
      mapa.setCamera({ bounds: atlas.data.BoundingBox.fromPositions(puntos), padding: 50, maxZoom: 15 });
    } else if (puntos.length === 1) {
      mapa.setCamera({ center: puntos[0], zoom: 14 });
    }
  }

  window.__spencerMapa = function (carga) {
    try {
      if (!carga || !carga.credencial) return;
      if (!mapa) crearMapa(carga);
      pintar(carga);
    } catch (e) {
      enviar({ tipo: 'error', motivo: 'datos' });
    }
  };

  window.addEventListener('load', function () {
    if (window.__SPENCER_CARGA) window.__spencerMapa(window.__SPENCER_CARGA);
    else enviar({ tipo: 'pedirDatos' });
  });
})();
</script>
</body>
</html>`;

/** Serializa para inyectar en el WebView escapando "<" (evita cerrar etiquetas del HTML). */
function serializar(carga: CargaMapa): string {
  return JSON.stringify(carga).replace(/</g, '\\u003c');
}

/**
 * Mapa de tiendas con Azure Maps dentro de un WebView.
 * Al tocar un pin avisa a React Native con `onSeleccionar`; los cambios de filtros o de selección
 * se envían con injectJavaScript.
 */
export function MapaTiendas({ usuario, tiendas, credencial, seleccionada, onSeleccionar, onFallo }: Props) {
  const web = useRef<ComponentRef<typeof WebView>>(null);
  const cargado = useRef(false);

  const carga = useMemo<CargaMapa>(
    () => ({
      usuario: usuario ? { lat: usuario.lat, lon: usuario.lon } : null,
      tiendas: tiendas.map((t) => ({ id: String(t.id), nombre: t.nombre, categoria: t.categoria, lat: t.lat, lon: t.lon })),
      seleccionada,
      credencial: { tipo: credencial.tipo, valor: credencial.valor, clientId: credencial.clientId },
    }),
    [usuario, tiendas, seleccionada, credencial],
  );

  // Solo los datos del primer render viajan antes de cargar el documento; los cambios van por injectJavaScript.
  const [previoALaCarga] = useState(() => `window.__SPENCER_CARGA = ${serializar(carga)}; true;`);

  const inyectar = useCallback(() => {
    web.current?.injectJavaScript(`window.__spencerMapa && window.__spencerMapa(${serializar(carga)}); true;`);
  }, [carga]);

  useEffect(() => {
    if (cargado.current) inyectar();
  }, [inyectar]);

  const alMensaje = (evento: WebViewMessageEvent) => {
    try {
      const mensaje = JSON.parse(evento.nativeEvent.data) as { tipo?: string; id?: string };
      if (mensaje.tipo === 'pin' && mensaje.id) onSeleccionar(mensaje.id);
      else if (mensaje.tipo === 'pedirDatos') inyectar();
      else if (mensaje.tipo === 'error') onFallo?.();
    } catch {
      // Mensajes que no vienen del mapa: se ignoran.
    }
  };

  return (
    <WebView
      ref={web}
      source={{ html: HTML_MAPA }}
      originWhitelist={['*']}
      javaScriptEnabled
      domStorageEnabled
      setSupportMultipleWindows={false}
      injectedJavaScriptBeforeContentLoaded={previoALaCarga}
      onLoadEnd={() => {
        cargado.current = true;
        inyectar();
      }}
      onMessage={alMensaje}
      onError={() => onFallo?.()}
      onHttpError={() => onFallo?.()}
      style={{ flex: 1, backgroundColor: colors.surface }}
    />
  );
}
