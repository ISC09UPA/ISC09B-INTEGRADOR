let conectado = true;
const oyentesConexion = new Set();
const oyentesCambios = new Set();
let ultimaReconexion = 0;

export function estaConectado() {
    return conectado;
}

export function setConectado(valor) {
    if (valor === conectado) return;
    conectado = valor;
    oyentesConexion.forEach((f) => f(valor));
    if (valor && Date.now() - ultimaReconexion > 5000) {
        ultimaReconexion = Date.now();
        avisarCambio();
    }
}

export function alCambiarConexion(funcion) {
    oyentesConexion.add(funcion);
    return () => oyentesConexion.delete(funcion);
}

export function avisarCambio() {
    oyentesCambios.forEach((f) => f());
}

export function alHaberCambios(funcion) {
    oyentesCambios.add(funcion);
    return () => oyentesCambios.delete(funcion);
}
