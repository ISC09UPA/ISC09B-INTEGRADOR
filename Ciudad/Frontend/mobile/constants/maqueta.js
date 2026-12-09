// La maqueta real: 2 calles de un solo sentido que se cruzan y 2 semáforos.
//   Calle 1 (semáforo 1) = carril "Norte" del backend: baja de norte a sur.
//   Calle 2 (semáforo 2) = carril "Este" del backend: va de este a oeste.
// Si el servidor manda otros carriles (Sur, Oeste: datos de prueba), la app no los muestra.
export const CALLES = {
  Norte: { calle: 'Calle 1', semaforo: 'Semáforo 1' },
  Este: { calle: 'Calle 2', semaforo: 'Semáforo 2' },
};

export const soloMaqueta = (carriles = []) => carriles.filter((c) => CALLES[c.nombre]);

export const nombreCalle = (nombre) => CALLES[nombre]?.calle || nombre;

// Fases del semáforo: NorteSur = verde para la calle 1 · EsteOeste = verde para la calle 2
export const FASES = [
  { valor: 'NorteSur', texto: 'Calle 1' },
  { valor: 'EsteOeste', texto: 'Calle 2' },
];
export const nombreFase = (valor) => FASES.find((f) => f.valor === valor)?.texto || valor;

// Gráficas por carril: deja solo las 2 calles de la maqueta (etiquetas y todas las series del mismo largo)
export function filtrarSeriesPorCalle(etiquetas = [], ...series) {
  const indices = etiquetas.map((e, i) => (CALLES[e] ? i : -1)).filter((i) => i >= 0);
  if (indices.length === 0) return [etiquetas, ...series];
  return [indices.map((i) => nombreCalle(etiquetas[i])), ...series.map((s) => (s ? indices.map((i) => s[i]) : s))];
}
