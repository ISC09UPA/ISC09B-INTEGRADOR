#!/usr/bin/env python3
"""
INTERNET PARA LA RASPBERRY POR EL CABLE DE LA LAPTOP (sin Wi-Fi y sin configurar nada en Windows)

6_PRUEBA_FINAL.bat se conecta con  ssh -R 1080 ...  y eso abre en la Raspberry un proxy SOCKS
(127.0.0.1:1080) que sale a internet por la laptop. Python (urllib, pip) no habla SOCKS, así que este
puente escucha en 127.0.0.1:8888 como proxy HTTP y pasa cada conexión al SOCKS.
prueba_remota.sh lo arranca solo y exporta  https_proxy=http://127.0.0.1:8888  para cruce.py y pip.
La librería de IoT Hub usa directamente el SOCKS (variable CRUCE_SOCKS, ver nube.py).

    python3 puente_internet.py               # escucha en 127.0.0.1:8888 (Ctrl+C para terminar)
    python3 puente_internet.py --probar      # dice si la Raspberry ya tiene internet por la laptop

Solo escucha en 127.0.0.1: nadie de la red puede usarlo.
"""
import argparse
import os
import socket
import socketserver
import struct
import sys
import threading
import time
from urllib.parse import urlsplit

SOCKS = ("127.0.0.1", 1080)
PUERTO = 8888
MAX_CABECERA = 64 * 1024
ERRORES_SOCKS = {1: "falla general del proxy", 2: "conexión no permitida", 3: "red inalcanzable",
                 4: "servidor inalcanzable (¿la laptop tiene internet?)", 5: "conexión rechazada",
                 6: "tiempo agotado", 7: "comando no soportado", 8: "tipo de dirección no soportado"}
_bitacora = None


def anotar(texto):
    if _bitacora:
        try:
            with open(_bitacora, "a", encoding="utf-8") as f:
                f.write(time.strftime("%H:%M:%S ") + texto + "\n")
        except OSError:
            pass


def _recibir(s, n):
    datos = b""
    while len(datos) < n:
        parte = s.recv(n - len(datos))
        if not parte:
            raise ConnectionError("el proxy SOCKS cerró la conexión (¿se cerró la ventana de ssh?)")
        datos += parte
    return datos


def socks_conectar(host, puerto, socks=SOCKS, timeout=20):
    """Conexión TCP a host:puerto a través del SOCKS5 de ssh. El nombre se resuelve en la laptop."""
    s = socket.create_connection(socks, timeout=timeout)
    try:
        s.sendall(b"\x05\x01\x00")                       # versión 5, 1 método: sin contraseña
        if _recibir(s, 2) != b"\x05\x00":
            raise ConnectionError("el proxy SOCKS no aceptó la conexión")
        nombre = host.encode("idna")
        s.sendall(b"\x05\x01\x00\x03" + bytes([len(nombre)]) + nombre + struct.pack(">H", int(puerto)))
        _, codigo, _, tipo = _recibir(s, 4)
        if codigo:
            raise ConnectionError(f"{host}:{puerto}: {ERRORES_SOCKS.get(codigo, f'error SOCKS {codigo}')}")
        _recibir(s, {1: 4, 4: 16}.get(tipo) or _recibir(s, 1)[0])   # dirección que asignó el proxy
        _recibir(s, 2)                                               # y su puerto
        s.settimeout(None)
        return s
    except Exception:
        s.close()
        raise


def _copiar(origen, destino):
    try:
        while True:
            datos = origen.recv(65536)
            if not datos:
                break
            destino.sendall(datos)
    except OSError:
        pass
    finally:
        try:
            destino.shutdown(socket.SHUT_WR)
        except OSError:
            pass


def _unir(a, b):
    """Pasa bytes en los dos sentidos hasta que ambos lados cierran."""
    hilo = threading.Thread(target=_copiar, args=(b, a), daemon=True)
    hilo.start()
    _copiar(a, b)
    hilo.join(600)
    for s in (a, b):
        try:
            s.close()
        except OSError:
            pass


def _separar_host(texto, puerto_omision):
    if texto.startswith("["):                            # [ipv6]:puerto
        host, _, resto = texto[1:].partition("]")
        return host, int(resto[1:]) if resto.startswith(":") else puerto_omision
    host, _, puerto = texto.rpartition(":")
    if not host or not puerto.isdigit():
        return texto, puerto_omision
    return host, int(puerto)


class Manejador(socketserver.BaseRequestHandler):
    def handle(self):
        cliente = self.request
        cliente.settimeout(60)
        datos = b""
        try:
            while b"\r\n\r\n" not in datos:
                parte = cliente.recv(8192)
                if not parte:
                    return
                datos += parte
                if len(datos) > MAX_CABECERA:
                    return
            cabecera, _, resto = datos.partition(b"\r\n\r\n")
            lineas = cabecera.decode("latin-1").split("\r\n")
            metodo, destino, version = (lineas[0].split(" ") + ["", "", ""])[:3]

            if metodo.upper() == "CONNECT":               # HTTPS, IoT Hub por websockets, pip, etc.
                host, puerto = _separar_host(destino, 443)
                try:
                    servidor = socks_conectar(host, puerto)
                except Exception as e:
                    anotar(f"CONNECT {host}:{puerto} falló: {e}")
                    cliente.sendall(f"HTTP/1.1 502 Bad Gateway\r\nContent-Type: text/plain; charset=utf-8\r\n"
                                    f"Connection: close\r\n\r\n{e}\r\n".encode("utf-8"))
                    return
                cliente.sendall(b"HTTP/1.1 200 Connection established\r\n\r\n")
                if resto:
                    servidor.sendall(resto)
            else:                                         # HTTP simple: GET http://host/ruta HTTP/1.1
                url = urlsplit(destino)
                if url.scheme != "http" or not url.hostname:
                    cliente.sendall(b"HTTP/1.1 400 Bad Request\r\nConnection: close\r\n\r\n")
                    return
                ruta = (url.path or "/") + ("?" + url.query if url.query else "")
                encabezados = [l for l in lineas[1:] if l and l.split(":")[0].strip().lower()
                               not in ("proxy-connection", "connection", "keep-alive")]
                peticion = "\r\n".join([f"{metodo} {ruta} {version}"] + encabezados + ["Connection: close", "", ""])
                try:
                    servidor = socks_conectar(url.hostname, url.port or 80)
                except Exception as e:
                    anotar(f"{metodo} {destino} falló: {e}")
                    cliente.sendall(b"HTTP/1.1 502 Bad Gateway\r\nConnection: close\r\n\r\n")
                    return
                servidor.sendall(peticion.encode("latin-1") + resto)
            cliente.settimeout(None)
            _unir(cliente, servidor)
        except OSError as e:
            anotar(f"conexión cortada: {e}")


class Servidor(socketserver.ThreadingTCPServer):
    daemon_threads = True
    allow_reuse_address = True


def escuchar(puerto=PUERTO):
    servidor = Servidor(("127.0.0.1", puerto), Manejador)
    threading.Thread(target=servidor.serve_forever, daemon=True).start()
    return servidor


def puerto_abierto(puerto, host="127.0.0.1"):
    try:
        socket.create_connection((host, puerto), timeout=2).close()
        return True
    except OSError:
        return False


def probar(host="www.microsoft.com", puerto=443, proxy=f"http://127.0.0.1:{PUERTO}", timeout=20):
    """(True, detalle) si a través del puente se abre una conexión TCP a host:puerto (sin depender de TLS)."""
    if not puerto_abierto(SOCKS[1]):
        return False, ("no hay túnel SOCKS en 127.0.0.1:1080: conéctense con 6_PRUEBA_FINAL.bat "
                       "(usa ssh -R 1080)")
    p = urlsplit(proxy)
    inicio = time.time()
    try:
        s = socket.create_connection((p.hostname or "127.0.0.1", p.port or PUERTO), timeout=timeout)
        try:
            s.sendall(f"CONNECT {host}:{puerto} HTTP/1.1\r\nHost: {host}:{puerto}\r\n\r\n".encode())
            respuesta = b""
            while b"\r\n\r\n" not in respuesta:
                parte = s.recv(4096)
                if not parte:
                    break
                respuesta += parte
        finally:
            s.close()
    except OSError as e:
        return False, f"el puente no responde ({e})"
    linea = respuesta.split(b"\r\n", 1)[0].decode("latin-1")
    if len(linea.split()) > 1 and linea.split()[1] == "200":
        return True, f"{host} alcanzable en {time.time() - inicio:.1f} s"
    detalle = respuesta.partition(b"\r\n\r\n")[2].decode("utf-8", "replace").strip()
    return False, detalle or linea or "sin respuesta"


def main():
    global _bitacora
    p = argparse.ArgumentParser(description="Internet para la Raspberry por el cable de la laptop")
    p.add_argument("--puerto", type=int, default=PUERTO)
    p.add_argument("--probar", action="store_true", help="solo prueba si hay internet por la laptop")
    p.add_argument("--silencioso", action="store_true", help="no imprime nada (errores en datos/puente.log)")
    a = p.parse_args()
    carpeta = os.path.join(os.path.dirname(os.path.abspath(__file__)), "datos")
    os.makedirs(carpeta, exist_ok=True)
    _bitacora = os.path.join(carpeta, "puente.log")

    if a.probar:
        propio = None
        if not puerto_abierto(a.puerto):
            propio = escuchar(a.puerto)
        ok, detalle = probar(proxy=f"http://127.0.0.1:{a.puerto}")
        print(("✔ La Raspberry tiene internet por la laptop: " if ok else "✘ Sin internet por la laptop: ") + detalle)
        if propio:
            propio.shutdown()
        sys.exit(0 if ok else 1)

    if puerto_abierto(a.puerto):
        if not a.silencioso:
            print(f"Ya hay un puente escuchando en 127.0.0.1:{a.puerto}")
        return
    try:
        Servidor(("127.0.0.1", a.puerto), Manejador).serve_forever() if a.silencioso else _primer_plano(a.puerto)
    except KeyboardInterrupt:
        pass


def _primer_plano(puerto):
    print(f"Puente a internet escuchando en 127.0.0.1:{puerto} -> SOCKS {SOCKS[0]}:{SOCKS[1]} (Ctrl+C para salir)")
    print(f"Usen:  export https_proxy=http://127.0.0.1:{puerto}")
    Servidor(("127.0.0.1", puerto), Manejador).serve_forever()


if __name__ == "__main__":
    main()
