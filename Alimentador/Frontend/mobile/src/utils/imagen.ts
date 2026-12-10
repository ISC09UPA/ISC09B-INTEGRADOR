import { ImageManipulator, SaveFormat } from 'expo-image-manipulator';

/** El backend rechaza fotos de más de 5 MB (POST /api/identificaciones). */
export const MAX_BYTES_FOTO = 5 * 1024 * 1024;
const MAX_ANCHO_FOTO = 1280;
const CALIDADES = [0.7, 0.5, 0.4];

/** Tamaño del archivo en bytes; null si la plataforma no lo expone. */
async function tamanoDeArchivo(uri: string): Promise<number | null> {
  try {
    const blob = await (await fetch(uri)).blob();
    return blob.size;
  } catch {
    return null;
  }
}

/**
 * Reduce la foto antes de subirla: ancho máximo 1280 px y JPEG con calidad 0.7,
 * que deja archivos de unos cientos de KB. Si aun así pasara de 5 MB se vuelve a
 * comprimir con menos calidad. Devuelve la URI del archivo temporal (siempre .jpg).
 */
export async function reducirFoto(uri: string): Promise<string> {
  // maxWidth reduce el tamaño al decodificar, sin cargar la foto completa en memoria.
  const contexto = ImageManipulator.manipulate(uri, { maxWidth: MAX_ANCHO_FOTO });
  const imagen = await contexto.renderAsync();

  let reducida = await imagen.saveAsync({ format: SaveFormat.JPEG, compress: CALIDADES[0] });
  for (const calidad of CALIDADES.slice(1)) {
    const tamano = await tamanoDeArchivo(reducida.uri);
    if (tamano === null || tamano <= MAX_BYTES_FOTO) break;
    reducida = await imagen.saveAsync({ format: SaveFormat.JPEG, compress: calidad });
  }
  return reducida.uri;
}
