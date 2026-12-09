using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Pastepad.Nucleo;

/// <summary>
/// Lo que se le hace a una imagen copiada sin necesidad de dibujarla:
/// ponerle o quitarle cabeceras y sacarle una huella. Vive en el nucleo
/// para que se pueda probar; decodificar y comprimir es cosa de la capa
/// grafica, que este ensamblado no conoce.
/// </summary>
public static class Imagenes
{
    const int CabeceraArchivo = 14;
    const int CabeceraInfo = 40;

    const uint BI_RGB = 0;
    const uint BI_BITFIELDS = 3;
    const uint BI_ALPHABITFIELDS = 6;

    /// <summary>
    /// Le pone cabecera de archivo BMP a los bytes crudos del
    /// portapapeles (CF_DIB), para que un decodificador lo entienda.
    ///
    /// Hasta la 4.15.0 el desplazamiento a los pixeles iba fijo en 54
    /// —14 de archivo mas 40 de BITMAPINFOHEADER—, que solo es verdad sin
    /// mascaras ni paleta. Un DIB con BI_BITFIELDS lleva 12 bytes de
    /// mascaras antes de los pixeles, y uno de 8 bits su paleta: con 54
    /// el visor leia las mascaras como pixeles y la imagen salia
    /// desplazada.
    /// </summary>
    public static byte[] DibABmp(byte[] dib)
    {
        var salida = new byte[CabeceraArchivo + dib.Length];

        salida[0] = (byte)'B';
        salida[1] = (byte)'M';

        BinaryPrimitives.WriteInt32LittleEndian(salida.AsSpan(2), salida.Length);
        BinaryPrimitives.WriteInt32LittleEndian(
            salida.AsSpan(10), CabeceraArchivo + InicioPixeles(dib));

        dib.CopyTo(salida, CabeceraArchivo);
        return salida;
    }

    /// <summary>
    /// Donde empiezan los pixeles dentro de un DIB: cabecera, mascaras si
    /// las hay fuera de ella, y paleta.
    /// </summary>
    public static int InicioPixeles(ReadOnlySpan<byte> dib)
    {
        if (dib.Length < CabeceraInfo) return Math.Min(dib.Length, CabeceraInfo);

        int tamCabecera = BinaryPrimitives.ReadInt32LittleEndian(dib);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
        uint compresion = BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]);
        uint coloresUsados = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);

        // Las cabeceras V4 y V5 ya llevan las mascaras dentro; solo la de
        // 40 bytes las deja fuera, a continuacion.
        int mascaras = tamCabecera == CabeceraInfo
            ? compresion switch
            {
                BI_BITFIELDS => 12,
                BI_ALPHABITFIELDS => 16,
                _ => 0,
            }
            : 0;

        long colores = coloresUsados != 0
            ? coloresUsados
            : bits is > 0 and <= 8 ? 1L << bits : 0;

        long inicio = (long)tamCabecera + mascaras + colores * 4;

        return (int)Math.Clamp(inicio, 0, dib.Length);
    }

    /// <summary>
    /// Arma un CF_DIB de 32 bits a partir de pixeles BGRA de arriba
    /// abajo, que es como los entrega el decodificador.
    ///
    /// Las filas se escriben de abajo arriba y con alto positivo a
    /// proposito: el alto negativo, que permitiria copiarlas tal cual,
    /// es legal pero hay programas que lo leen al reves.
    /// </summary>
    public static byte[] Dib(int ancho, int alto, ReadOnlySpan<byte> bgra)
    {
        int fila = ancho * 4;

        if (ancho <= 0 || alto <= 0 || bgra.Length < (long)fila * alto)
            throw new ArgumentException("los pixeles no cuadran con el tamaño");

        var salida = new byte[CabeceraInfo + fila * alto];
        var cabecera = salida.AsSpan(0, CabeceraInfo);

        BinaryPrimitives.WriteInt32LittleEndian(cabecera, CabeceraInfo);
        BinaryPrimitives.WriteInt32LittleEndian(cabecera[4..], ancho);
        BinaryPrimitives.WriteInt32LittleEndian(cabecera[8..], alto);
        BinaryPrimitives.WriteUInt16LittleEndian(cabecera[12..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(cabecera[14..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(cabecera[16..], BI_RGB);
        BinaryPrimitives.WriteInt32LittleEndian(cabecera[20..], fila * alto);

        for (int y = 0; y < alto; y++)
        {
            bgra.Slice(y * fila, fila).CopyTo(
                salida.AsSpan(CabeceraInfo + (alto - 1 - y) * fila, fila));
        }

        return salida;
    }

    /// <summary>
    /// Huella de lo que se ve, no de los bytes que llegaron.
    ///
    /// Recortes y otros programas ponen la misma captura en el
    /// portapapeles en dos tandas, y Windows sube la secuencia en cada
    /// una: pastepad guardaba dos archivos de 9 MB por captura, a uno o
    /// dos segundos de distancia. Las dos tandas no tienen por que traer
    /// el DIB byte a byte igual —cambia la cabecera, o una lo sintetiza
    /// Windows desde la otra—, asi que se compara lo que importa: tamaño
    /// y pixeles ya decodificados.
    /// </summary>
    public static string Firma(int ancho, int alto, ReadOnlySpan<byte> pixeles)
    {
        using var suma = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        Span<byte> medidas = stackalloc byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(medidas, ancho);
        BinaryPrimitives.WriteInt32LittleEndian(medidas[4..], alto);

        suma.AppendData(medidas);
        suma.AppendData(pixeles);

        return Convert.ToHexString(suma.GetHashAndReset());
    }

    /// <summary>Para el registro: «812 KB», «8,8 MB».</summary>
    public static string Legible(long bytes) =>
        bytes < 1024 * 1024
            ? $"{Math.Max(1, bytes / 1024)} KB"
            : $"{bytes / (1024.0 * 1024.0):F1} MB";
}
