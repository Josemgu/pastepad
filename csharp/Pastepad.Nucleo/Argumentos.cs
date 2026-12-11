namespace Pastepad.Nucleo;

/// <summary>
/// Componer la linea de comandos con la que Windows tiene que volver a
/// abrirnos despues de una actualizacion.
///
/// Esto vive en el nucleo y no junto a la llamada al sistema por lo de
/// siempre: es la parte que se puede equivocar en silencio. Si el
/// entrecomillado falla, pastepad no revienta —vuelve a abrirse
/// tranquilamente sobre OTRA carpeta de datos—, y la carpeta de al lado
/// es el historial real del usuario.
///
/// La ruta de pruebas con la que se comprobo todo esto era la corta de
/// 8.3 y no llevaba un solo espacio, asi que la rama que importa no se
/// ejecuto ni una vez. El escritorio del usuario si los lleva.
/// </summary>
public static class Argumentos
{
    /// <summary>
    /// Une los argumentos en una sola linea, entrecomillando los que
    /// llevan espacios. El nombre del ejecutable se deja fuera a
    /// proposito: RegisterApplicationRestart dice "do not include the
    /// name of the executable in the command line; this function adds it
    /// for you".
    ///
    /// Devuelve null si no hay nada que registrar, porque para esa API
    /// una cadena vacia y null significan lo mismo —borrar lo registrado—
    /// y asi el que llama no tiene que acordarse.
    /// </summary>
    public static string? Componer(IEnumerable<string> partes)
    {
        var linea = string.Join(' ', partes.Select(Entrecomillar));
        return linea.Length == 0 ? null : linea;
    }

    /// <summary>
    /// Entrecomilla como lo deshace Windows al arrancar —las reglas de
    /// CommandLineToArgvW—, no solo envolviendo en comillas.
    ///
    /// Hasta la 4.18.0 se envolvia y ya, y eso fallaba en tres casos que
    /// reabrian pastepad sobre otra carpeta: una ruta acabada en barra
    /// —«C:\Mis datos\» se leia con una comilla pegada al final—, una con
    /// tabulador, que no se entrecomillaba y se partia en dos, y un
    /// argumento vacio, que desaparecia.
    /// </summary>
    static string Entrecomillar(string parte)
    {
        // Sin nada que lo parta no se toca: entrecomillar de mas tampoco
        // es gratis, hay programas que se comen las comillas literalmente.
        if (parte.Length > 0 && parte.IndexOfAny([' ', '\t', '"']) < 0) return parte;

        // Si ya venia entrecomillado, no se envuelve dos veces.
        if (parte.Length >= 2 && parte[0] == '"' && parte[^1] == '"')
            return parte;

        var salida = new System.Text.StringBuilder(parte.Length + 2).Append('"');
        int barras = 0;

        foreach (char c in parte)
        {
            if (c == '\\')
            {
                barras++;
                continue;
            }

            // Las barras delante de una comilla se doblan, y la comilla se
            // escapa: si no, se leeria como el final del argumento.
            if (c == '"')
            {
                salida.Append('\\', barras * 2 + 1).Append('"');
                barras = 0;
                continue;
            }

            salida.Append('\\', barras).Append(c);
            barras = 0;
        }

        // Las del final van delante de la comilla de cierre: tambien se
        // doblan.
        return salida.Append('\\', barras * 2).Append('"').ToString();
    }
}
