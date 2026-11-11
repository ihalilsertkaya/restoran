/** Kenar uzunluğu (px). Menü kartı için fazlasıyla yeterli, dosya ~100 KB civarı kalır. */
const SIZE = 800

/**
 * Seçilen fotoğrafı ortasından kare kırpar ve küçültür. Telefon kamerasından gelen
 * 5-10 MB'lık fotoğraflar da sunucuya küçük bir dosya olarak gider.
 */
export async function prepareProductImage(file: File): Promise<Blob> {
  if (!file.type.startsWith('image/')) throw new Error('Lütfen bir görsel seçin.')

  const bitmap = await createImageBitmap(file)
  const side = Math.min(bitmap.width, bitmap.height)
  const target = Math.min(SIZE, side)

  const canvas = document.createElement('canvas')
  canvas.width = target
  canvas.height = target
  const context = canvas.getContext('2d')!
  context.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, target, target)
  bitmap.close()

  // WEBP desteklemeyen eski tarayıcılar PNG döndürür; o durumda JPEG'e düşülür.
  const webp = await toBlob(canvas, 'image/webp', 0.85)
  if (webp?.type === 'image/webp') return webp
  const jpeg = await toBlob(canvas, 'image/jpeg', 0.85)
  if (!jpeg) throw new Error('Görsel işlenemedi.')
  return jpeg
}

const toBlob = (canvas: HTMLCanvasElement, type: string, quality: number) =>
  new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, type, quality))
