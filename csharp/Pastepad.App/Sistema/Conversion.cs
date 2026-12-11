using Pastepad.Nucleo;
using Windows.Graphics.Imaging;

namespace Pastepad.App.Sistema;

/// <summary>
/// Una imagen del portapapeles, ya decodificada: su huella, para no
/// guardarla dos veces, y el PNG que va al disco.
/// </summary>
internal sealed record ImagenLista(int Ancho, int Alto, string Firma, byte[] Png);

/// <summary>
/// Pasar imagenes de DIB a PNG y vuelta, con el codificador de Windows.
///
/// Hasta la 4.15.0 lo que llegaba al portapapeles se escribia tal cual
/// como BMP: una captura de pantalla eran 5-11 MB sin comprimir, en
/// PNG suele quedarse en menos de una decima parte. Y no es solo disco:
/// en un equipo de empresa el antivirus escanea cada archivo que se
/// escribe, y ese trabajo no le cuenta a pastepad sino al antivirus, asi
/// que se nota en todo el equipo sin que pastepad aparezca consumiendo.
/// </summary>
internal static class Conversion
{
    /// <summary>
    /// Decodifica lo que dio el portapapeles y lo comprime en PNG. Lanza
    /// si Windows no lo entiende: quien llama decide que guardar
    /// entonces.
    /// </summary>
    public static async Task<ImagenLista> DibAPng(byte[] dib)
    {
        byte[] bmp = Imagenes.DibABmp(dib);

        BitmapDecoder decodificador;
        byte[] pixeles;

        using (var entrada = new MemoryStream(bmp).AsRandomAccessStream())
        {
            decodificador = await BitmapDecoder.CreateAsync(
                BitmapDecoder.BmpDecoderId, entrada);

            pixeles = await Pixeles(decodificador);
        }

        int ancho = (int)decodificador.PixelWidth;
        int alto = (int)decodificador.PixelHeight;

        // La huella va sobre los pixeles y no sobre el DIB: ver
        // Imagenes.Firma. Fuera del hilo de interfaz, que una captura
        // de 4K son 33 MB de pixeles.
        string firma = await Task.Run(() => Imagenes.Firma(ancho, alto, pixeles));

        var memoria = new MemoryStream();

        using (var salida = memoria.AsRandomAccessStream())
        {
            var codificador = await BitmapEncoder.CreateAsync(
                BitmapEncoder.PngEncoderId, salida);

            codificador.SetPixelData(
                BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                (uint)ancho, (uint)alto, 96, 96, pixeles);

            await codificador.FlushAsync();

            return new ImagenLista(ancho, alto, firma, memoria.ToArray());
        }
    }

    /// <summary>
    /// Lo que hay que poner en el portapapeles para pegar una imagen
    /// guardada: el DIB, que entiende todo el mundo, y el PNG si lo hay,
    /// que es lo que prefieren Office y los navegadores.
    ///
    /// Los .bmp de antes de la 4.17.0 siguen valiendo: se les quita la
    /// cabecera de archivo, como se hacia siempre.
    /// </summary>
    public static async Task<(byte[] Dib, byte[]? Png)?> ParaPegar(string ruta)
    {
        byte[] archivo;

        try
        {
            archivo = await File.ReadAllBytesAsync(ruta);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Registro.Fallo($"leer la imagen {ruta}", e);
            return null;
        }

        if (!ruta.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            return archivo.Length > 14 ? (archivo[14..], null) : null;

        using var entrada = new MemoryStream(archivo).AsRandomAccessStream();

        var decodificador = await BitmapDecoder.CreateAsync(
            BitmapDecoder.PngDecoderId, entrada);

        byte[] pixeles = await Pixeles(decodificador);

        byte[] dib = Imagenes.Dib(
            (int)decodificador.PixelWidth, (int)decodificador.PixelHeight, pixeles);

        return (dib, archivo);
    }

    /// <summary>
    /// BGRA de 8 bits, de arriba abajo y sin tocar el color: lo mismo
    /// entra y lo mismo sale, que es lo que hace falta para que la huella
    /// de dos copias iguales coincida.
    /// </summary>
    static async Task<byte[]> Pixeles(BitmapDecoder decodificador)
    {
        var datos = await decodificador.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Ignore,
            new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);

        return datos.DetachPixelData();
    }
}
