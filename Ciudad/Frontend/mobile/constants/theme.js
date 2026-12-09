// Paleta en grises: oscuro (fondo), medio (tarjetas) y claro (textos y botones).
// Los únicos colores son los del semáforo y del nivel de tráfico, porque ahí el color es la información.
export const colores = {
  fondo: '#1f1f1f',
  barra: '#262626',
  tarjeta: '#2c2c2c',
  tarjeta2: '#383838',
  linea: '#444444',
  texto: '#f2f2f2',
  gris: '#a6a6a6',
  claro: '#d9d9d9',
  oscuro: '#1f1f1f',
  verde: '#5fb760',
  amarillo: '#e2b93b',
  rojo: '#d9534f',
};

// Color que manda la API ("red", "yellow", "green", "blue") -> color real
export const colorSemaforo = {
  red: colores.rojo,
  yellow: colores.amarillo,
  green: colores.verde,
  blue: colores.gris,
};

// Nivel de tráfico que manda la API -> color
export const colorNivel = { Baja: colores.verde, Media: colores.amarillo, Alta: colores.rojo };
