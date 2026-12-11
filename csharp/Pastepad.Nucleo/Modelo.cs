namespace Pastepad.Nucleo;

/// <summary>
/// Las reglas de los datos, sin nada de interfaz. Todo lo de aqui se
/// puede probar sin abrir una ventana.
/// </summary>
public static class Modelo
{
    public static Fragmento CrearFragmento(
        string texto,
        string? fuente = null,
        int? tam = null,
        int negrita = 0,
        int cursiva = 0,
        int subrayado = 0,
        string? color = null) => new()
        {
            T = texto,
            F = fuente ?? Config.FuenteDef,
            S = tam ?? Config.TamDef,
            B = negrita,
            I = cursiva,
            U = subrayado,
            C = color ?? Config.ColorDef,
        };

    public static string TextoDe(IEnumerable<Fragmento> fragmentos) =>
        string.Concat(fragmentos.Select(f => f.T));

    /// <summary>
    /// Los dos caracteres con los que puede venir partido un texto.
    ///
    /// El TextBox de WinUI devuelve el salto de linea como \r a secas
    /// —comprobado leyendo el snippets.json que escribio el programa—,
    /// mientras que lo que llega del portapapeles trae \r\n. Partir solo
    /// por \n dejaba las sesenta lineas pegadas en una.
    /// </summary>
    static readonly char[] Saltos = ['\r', '\n'];

    /// <summary>
    /// Las lineas con algo escrito, venga el texto partido como venga.
    /// Las vacias se caen: son separacion, no contenido.
    /// </summary>
    public static List<string> LineasDe(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return [];

        var salida = new List<string>();

        foreach (var linea in texto.Split(Saltos))
        {
            string limpio = linea.Trim();
            if (limpio.Length > 0) salida.Add(limpio);
        }

        return salida;
    }

    /// <summary>
    /// Deja todos los saltos en \r\n, que es como los espera Windows.
    ///
    /// Lo que sale del TextBox lleva \r a secas y asi se guardaba en
    /// snippets.json; pegado en el Bloc de notas, un texto de tres
    /// lineas salia en una sola.
    /// </summary>
    public static string NormalizarSaltos(string texto) =>
        string.IsNullOrEmpty(texto)
            ? texto
            : texto.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

    /// <summary>
    /// Un apunte nuevo para el bloc.
    ///
    /// La fecha entra como parametro y no se lee del reloj aqui: asi
    /// esto se puede probar sin depender de que hora sea, que es la
    /// misma razon por la que el resto del nucleo no toca el reloj.
    ///
    /// El formato es el de ida y vuelta de .NET —«O»—, que es ISO-8601 y
    /// ordena igual alfabeticamente que cronologicamente. No hace falta
    /// pasarle una cultura: la documentacion dice que «because the "O"
    /// or "o" standard format specifier conforms to an international
    /// standard, the formatting or parsing operation that uses the
    /// specifier always uses the invariant culture». Con cualquier otro
    /// —«d», «G»— el archivo se escribiria distinto en cada region.
    /// </summary>
    public static Nota CrearNota(
        string texto, DateTimeOffset cuando, string titulo = "") =>
        CrearNota([CrearFragmento(texto)], cuando, titulo);

    public static Nota CrearNota(
        IReadOnlyList<Fragmento> runs, DateTimeOffset cuando,
        string titulo = "") => new()
    {
        Titulo = titulo.Trim(),
        Runs = LimpiarRuns(runs),
        Editada = Sello(cuando),
    };

    /// <summary>
    /// Como se llama un apunte en la lista: el nombre que le puso el
    /// usuario si lo tiene, y si no su primera linea, como en las notas
    /// rapidas de Windows.
    /// </summary>
    public static string NombreDe(Nota apunte) =>
        apunte.Titulo.Length > 0
            ? apunte.Titulo
            : PrimeraLinea(TextoDe(apunte.Runs));

    /// <summary>
    /// Una fecha tal y como se escribe en el archivo. En un solo sitio
    /// para que crear un apunte y retocarlo no puedan usar formatos
    /// distintos, que dejaria la lista ordenada de cualquier manera.
    /// </summary>
    public static string Sello(DateTimeOffset cuando) => cuando.ToString("O");

    /// <summary>
    /// Las primeras lineas de un apunte, para verlo en su tarjeta sin
    /// abrirlo.
    ///
    /// No es <see cref="UnaLinea"/>: una nota rapida no cabe en un
    /// renglon, y aplastarla en uno deja tarjetas que empiezan todas
    /// igual —«Security details», «Security details»— sin nada que las
    /// distinga. Aqui se conservan los saltos.
    ///
    /// Las lineas en blanco del principio se saltan: un apunte que
    /// empieza con un hueco no puede gastar su primera linea visible en
    /// nada.
    /// </summary>
    public static string Vistazo(string texto, int lineas = 6, int tope = 240)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";

        var sueltas = NormalizarSaltos(texto).Split("\r\n");

        int i = 0;
        while (i < sueltas.Length && sueltas[i].Trim().Length == 0) i++;

        var salen = sueltas.Skip(i).Take(lineas).Select(l => l.TrimEnd()).ToList();

        // Un hueco al final de lo que se ve es una linea desperdiciada.
        while (salen.Count > 0 && salen[^1].Length == 0)
            salen.RemoveAt(salen.Count - 1);

        var vista = string.Join('\n', salen);

        // El recorte por caracteres es la segunda red: seis lineas de mil
        // caracteres cada una siguen sin caber en una tarjeta.
        if (vista.Length > tope)
            vista = vista[..tope].TrimEnd() + "…";

        return vista;
    }

    /// <summary>
    /// La primera linea con algo escrito, con los espacios de dentro
    /// normalizados. Ni corta ni añade: lo que devuelve esta contenido
    /// tal cual en el texto del usuario.
    ///
    /// Es la que vale para GUARDAR. Para la pantalla esta
    /// <see cref="UnaLinea"/>, que marca el recorte con puntos
    /// suspensivos — y esos puntos no pueden acabar en un archivo.
    /// </summary>
    public static string PrimeraLinea(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return "";

        foreach (var linea in texto.Split(Saltos))
        {
            string limpio = string.Join(" ", linea.Split(
                (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

            if (limpio.Length > 0) return limpio;
        }

        return "";
    }

    /// <summary>
    /// Un guardado nuevo a partir de lo que el usuario escribio.
    ///
    /// Vive aqui y no en cada dialogo porque el titulo es un dato que va
    /// a snippets.json y tiene que decidirse en un solo sitio. Se
    /// guardaba resumido con <see cref="UnaLinea"/>, y el resumen dejaba
    /// los puntos suspensivos DENTRO del archivo: quien leyera el titulo
    /// se encontraba un texto que el usuario nunca escribio. Acortarlo
    /// para que quepa en la fila es cosa de la interfaz, que es la unica
    /// que sabe cuanto cabe.
    ///
    /// El texto se guarda con los saltos normalizados por el mismo
    /// motivo: es el unico sitio por el que pasa lo que el usuario
    /// escribio antes de llegar al archivo.
    ///
    /// <paramref name="titulo"/> es para los marcadores. En un texto la
    /// primera linea sirve de titulo, pero en un enlace la primera linea
    /// ES la direccion, y una lista de direcciones no se puede buscar
    /// por nombre. Vacio o en blanco vuelve a la primera linea, que es
    /// lo de siempre.
    /// </summary>
    public static Snippet CrearSnippet(
        string texto, string categoria, string? titulo = null,
        string? tipo = null)
    {
        string limpio = NormalizarSaltos(texto);
        string nombre = (titulo ?? "").Trim();

        return new Snippet
        {
            Titulo = nombre.Length > 0 ? nombre : PrimeraLinea(limpio),
            Categoria = categoria,
            Runs = [CrearFragmento(limpio)],
            Tipo = Tipos.ParaGuardar(tipo, limpio),
        };
    }

    /// <summary>
    /// Lo mismo, pero conservando el formato que trae cada fragmento.
    /// Es por donde pasa lo que sale del editor con barra de formato.
    ///
    /// El titulo se saca del texto completo, no del primer fragmento:
    /// poner en negrita las tres primeras palabras no puede cambiar como
    /// se llama el guardado.
    /// </summary>
    public static Snippet CrearSnippet(
        IReadOnlyList<Fragmento> runs, string categoria, string? titulo = null,
        string? tipo = null)
    {
        var limpios = LimpiarRuns(runs);

        string nombre = (titulo ?? "").Trim();

        return new Snippet
        {
            Titulo = nombre.Length > 0
                ? nombre
                : PrimeraLinea(TextoDe(limpios)),
            Categoria = categoria,
            Runs = limpios,
            Tipo = Tipos.ParaGuardar(tipo, TextoDe(limpios)),
        };
    }

    /// <summary>
    /// Resumen de una linea, para ensenar. Corta antes de separar en
    /// palabras: con textos de miles de lineas, hacerlo al reves cuesta
    /// casi un segundo.
    /// </summary>
    public static string UnaLinea(string texto, int tope = 52)
    {
        if (string.IsNullOrEmpty(texto)) return "";

        int corte = tope * 4;
        string crudo = texto.Length > corte ? texto[..corte] : texto;

        string limpio = string.Join(" ", crudo.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (texto.Length > crudo.Length || limpio.Length > tope)
            return limpio[..Math.Min(tope, limpio.Length)] + "...";

        return limpio;
    }

    // ---------------------------------------------------------- enlaces

    /// <summary>
    /// True si el texto es una direccion web y nada mas. Solo si el
    /// texto entero es el enlace: un parrafo que menciona una url de
    /// pasada no cuenta, porque abrirlo no seria lo que el usuario
    /// espera al hacer clic.
    /// </summary>
    public static bool EsEnlace(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return false;

        string t = texto.Trim();

        // Los dos saltos: lo que sale del TextBox viene partido con \r a
        // secas, y un texto de varias lineas no es un enlace aunque la
        // primera lo parezca.
        if (t.Contains(' ') || t.IndexOfAny(Saltos) >= 0 || t.Length > 2000)
            return false;

        string bajo = t.ToLowerInvariant();

        return bajo.StartsWith("http://", StringComparison.Ordinal)
            || bajo.StartsWith("https://", StringComparison.Ordinal)
            || bajo.StartsWith("www.", StringComparison.Ordinal);
    }

    /// <summary>La direccion lista para abrir en el navegador.</summary>
    public static string UrlDe(string texto)
    {
        string t = texto.Trim();

        return t.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? "https://" + t
            : t;
    }

    /// <summary>El dominio suelto, para mostrarlo debajo del titulo.</summary>
    public static string DominioDe(string texto)
    {
        string t = UrlDe(texto);

        foreach (var prefijo in new[] { "https://", "http://" })
        {
            if (t.StartsWith(prefijo, StringComparison.Ordinal))
            {
                t = t[prefijo.Length..];
                break;
            }
        }

        if (t.StartsWith("www.", StringComparison.Ordinal))
            t = t[4..];

        string dominio = t.Split('/')[0];

        return dominio.Length > 60 ? dominio[..60] : dominio;
    }

    // ------------------------------------------- vinetas y sangrias

    /// <summary>
    /// La viñeta va **en el texto** y no como lista del editor, y es una
    /// decision, no un atajo.
    ///
    /// Una lista de verdad es formato de parrafo —ITextParagraphFormat
    /// .ListType—, y lo que guarda un <see cref="Fragmento"/> es formato
    /// de caracter: fuente, tamaño, negrita, cursiva, subrayado y color.
    /// Guardar listas obligaria a cambiar el formato de snippets.json y a
    /// reescribir el generador de RTF, y encima dejaria sin respuesta que
    /// texto plano produce una lista al pegar sin formato.
    ///
    /// Con la viñeta dentro del texto, lo que se ve es lo que se guarda,
    /// lo que se pega con formato y lo que se pega sin el. Y "Quitar
    /// numeración y viñetas" del dialogo de listas ya sabe deshacerlo.
    /// </summary>
    public const string Vineta = "• ";

    static string[] Lineas(string bloque) => bloque.Split('\r');

    static bool ConVineta(string linea) =>
        linea.StartsWith(Vineta, StringComparison.Ordinal);

    /// <summary>El "12. " del principio, o 0 si no lo lleva.</summary>
    static int LargoDelNumero(string linea)
    {
        int i = 0;
        while (i < linea.Length && char.IsAsciiDigit(linea[i])) i++;

        // Hasta tres cifras. Con mas ya no es la marca de una lista sino
        // texto —«2026. Resumen»—, y tomarlo por marca lo borraba al poner
        // viñetas o numeros, sin forma de recuperarlo.
        if (i == 0 || i > 3 || i + 1 >= linea.Length) return 0;

        return linea[i] == '.' && linea[i + 1] == ' ' ? i + 2 : 0;
    }

    static string SinMarca(string linea) =>
        ConVineta(linea) ? linea[Vineta.Length..]
                         : linea[LargoDelNumero(linea)..];

    /// <summary>
    /// Pone viñetas a las lineas del bloque, o se las quita si ya las
    /// llevan todas. Alternar y no solo poner: es lo que hace el boton de
    /// viñetas en cualquier editor.
    /// </summary>
    public static string AlternarVinetas(string bloque)
    {
        var lineas = Lineas(bloque);
        var conAlgo = lineas.Where(l => l.Trim().Length > 0).ToList();

        if (conAlgo.Count == 0) return bloque;

        bool quitar = conAlgo.All(ConVineta);

        return string.Join('\r', lineas.Select(l =>
            l.Trim().Length == 0 ? l : quitar ? SinMarca(l) : Vineta + SinMarca(l)));
    }

    /// <summary>Lo mismo numerando desde 1.</summary>
    public static string AlternarNumeros(string bloque)
    {
        var lineas = Lineas(bloque);
        var conAlgo = lineas.Where(l => l.Trim().Length > 0).ToList();

        if (conAlgo.Count == 0) return bloque;

        bool quitar = conAlgo.All(l => LargoDelNumero(l) > 0);

        int n = 0;

        return string.Join('\r', lineas.Select(l =>
        {
            if (l.Trim().Length == 0) return l;
            if (quitar) return SinMarca(l);

            n++;
            return $"{n}. " + SinMarca(l);
        }));
    }

    // -------------------------------------------- la carpeta en lineas

    /// <summary>
    /// Los guardados de una carpeta repartidos entre los que caben en
    /// una linea y los que no.
    ///
    /// El editor de carpeta ensena una nota por linea, asi que una nota
    /// que ya lleva saltos dentro no se puede representar ahi: partirla
    /// la convertiria en varias notas sin que nadie lo haya pedido. Se
    /// quedan fuera de la caja y fuera de peligro, y el dialogo dice
    /// cuantas son.
    /// </summary>
    public sealed record CarpetaEnLineas(
        List<Snippet> DeUnaLinea, List<Snippet> DeVariasLineas)
    {
        /// <summary>Lo que se carga en la caja: una nota por linea.</summary>
        public string Texto =>
            string.Join("\r\n", DeUnaLinea.Select(s => TextoDe(s.Runs).Trim()));
    }

    public static CarpetaEnLineas PartirCarpeta(IReadOnlyList<Snippet> dentro)
    {
        var unas = new List<Snippet>();
        var varias = new List<Snippet>();

        foreach (var s in dentro)
        {
            string t = TextoDe(s.Runs).Trim();

            // Uno que solo tiene espacios tampoco cabe en la caja: entraria
            // como una linea en blanco, que la caja descarta, y se contaria
            // como borrado sin que nadie lo haya tocado.
            (t.Length == 0 || t.IndexOfAny(Saltos) >= 0 ? varias : unas).Add(s);
        }

        return new CarpetaEnLineas(unas, varias);
    }

    /// <summary>
    /// Lo que quedaria en la carpeta con el texto que hay en la caja.
    /// <paramref name="Quitadas"/> son las notas que desaparecen: es el
    /// numero que hay que ensenar antes de guardar.
    /// </summary>
    public sealed record FusionCarpeta(
        List<Snippet> Resultado,
        List<Snippet> Quitadas,
        int Conservadas,
        int Nuevas);

    /// <summary>
    /// Rearma la carpeta a partir del texto editado, una nota por linea.
    ///
    /// **Las lineas que no cambiaron reutilizan su misma nota**, el
    /// objeto tal cual y no una copia. Con 3000 lineas, rehacerlas todas
    /// seria tirar el nombre propio de cada marcador y el formato de cada
    /// una para arreglar las cien que el usuario si toco. Solo se crea
    /// nota nueva para lo que no estaba antes.
    ///
    /// El emparejamiento va por texto exacto y en cola: dos notas con el
    /// mismo texto son dos notas, y la segunda linea repetida tiene que
    /// quedarse con la segunda nota, no con la primera otra vez.
    /// </summary>
    public static FusionCarpeta FusionarCarpeta(
        CarpetaEnLineas antes, string editado, string carpeta)
    {
        var porTexto = new Dictionary<string, Queue<Snippet>>(StringComparer.Ordinal);

        foreach (var s in antes.DeUnaLinea)
        {
            string t = TextoDe(s.Runs).Trim();

            if (!porTexto.TryGetValue(t, out var cola))
                porTexto[t] = cola = new Queue<Snippet>();

            cola.Enqueue(s);
        }

        var resultado = new List<Snippet>();
        int conservadas = 0;
        int nuevas = 0;

        foreach (var linea in LineasDe(editado))
        {
            if (porTexto.TryGetValue(linea, out var cola) && cola.Count > 0)
            {
                resultado.Add(cola.Dequeue());
                conservadas++;
                continue;
            }

            resultado.Add(CrearSnippet(linea, carpeta));
            nuevas++;
        }

        var quitadas = porTexto.Values.SelectMany(c => c).ToList();

        // Las de varias lineas nunca estuvieron en la caja, asi que no
        // pueden haberse borrado ahi. Vuelven intactas y al final.
        resultado.AddRange(antes.DeVariasLineas);

        return new FusionCarpeta(resultado, quitadas, conservadas, nuevas);
    }

    // ------------------------------------------------------- plantillas

    /// <summary>
    /// Los [[campos]] de una plantilla, en orden y sin repetir.
    /// </summary>
    public static List<string> CamposDe(string texto)
    {
        var campos = new List<string>();
        string resto = texto;

        while (true)
        {
            int i = resto.IndexOf("[[", StringComparison.Ordinal);
            if (i < 0) break;

            int j = resto.IndexOf("]]", i, StringComparison.Ordinal);

            // La version en Python no comprobaba esto y reventaba con un
            // texto como "]] [[x", donde el cierre va antes que la
            // apertura. Aqui simplemente se deja de buscar.
            if (j < 0) break;

            string nombre = resto[(i + 2)..j].Trim();

            if (nombre.Length > 0 && !campos.Contains(nombre))
                campos.Add(nombre);

            resto = resto[(j + 2)..];
        }

        return campos;
    }

    /// <summary>Todo menos el texto.</summary>
    /// <summary>
    /// Deja los fragmentos como tienen que ir al archivo: sin trozos
    /// vacios, con los saltos normalizados, y uniendo los seguidos que
    /// comparten formato.
    ///
    /// Ese ultimo paso no es cosmetico: sin el, escribir caracter a
    /// caracter dejaba un fragmento por pulsacion. Un apunte de mil
    /// letras serian mil objetos en notas.json.
    ///
    /// Nunca devuelve la lista vacia: un contenido sin nada sigue siendo
    /// un fragmento, y el resto del programa cuenta con que haya al menos
    /// uno.
    /// </summary>
    public static List<Fragmento> LimpiarRuns(IReadOnlyList<Fragmento> runs)
    {
        var limpios = new List<Fragmento>();

        // Se juntan primero y se normalizan los saltos despues. Al reves, un
        // \r\n partido entre dos fragmentos —\r al final de uno, \n al
        // principio del siguiente— se normalizaba por separado y se
        // convertia en dos saltos: una linea en blanco que nadie escribio.
        foreach (var f in runs)
        {
            string t = f.T;

            if (limpios.Count > 0 && limpios[^1].T.EndsWith('\r') && t.StartsWith('\n'))
                t = t[1..];

            if (t.Length == 0) continue;

            if (limpios.Count > 0 && MismoFormato(limpios[^1], f))
            {
                limpios[^1].T += t;
                continue;
            }

            limpios.Add(Copiar(f, t));
        }

        foreach (var f in limpios) f.T = NormalizarSaltos(f.T);

        if (limpios.Count == 0) limpios.Add(CrearFragmento(""));

        return limpios;
    }

    public static bool MismoFormato(Fragmento a, Fragmento b) =>
        a.F == b.F && a.S == b.S && a.B == b.B
        && a.I == b.I && a.U == b.U
        && string.Equals(a.C, b.C, StringComparison.OrdinalIgnoreCase);

    static Fragmento Copiar(Fragmento f, string texto) => new()
    {
        T = texto,
        F = f.F,
        S = f.S,
        B = f.B,
        I = f.I,
        U = f.U,
        C = f.C,
    };

    /// <summary>
    /// Sustituye los [[campos]] por sus valores conservando el formato.
    ///
    /// Trabaja sobre el texto entero y no fragmento a fragmento. Desde
    /// que hay barra de formato, un guardado puede tener varios
    /// fragmentos y el corte cae donde el usuario haya puesto negrita:
    /// poner en negrita solo "nombre" dentro de "[[nombre]]" partia el
    /// campo en tres, ningun fragmento contenia "[[nombre]]" entero, y lo
    /// que se pegaba llevaba los corchetes dentro.
    ///
    /// El valor toma el formato del fragmento donde empieza el campo.
    /// </summary>
    public static List<Fragmento> Rellenar(
        IEnumerable<Fragmento> fragmentos,
        IReadOnlyDictionary<string, string> valores)
    {
        // Los vacios estorban al recorrido y no aportan nada.
        var trozos = fragmentos.Where(f => f.T.Length > 0).ToList();
        if (trozos.Count == 0) return [];

        string todo = TextoDe(trozos);

        var campos = new List<(int Inicio, int Largo, string Valor)>();
        int busca = 0;

        while (true)
        {
            int a = todo.IndexOf("[[", busca, StringComparison.Ordinal);
            if (a < 0) break;

            int b = todo.IndexOf("]]", a, StringComparison.Ordinal);
            if (b < 0) break;

            if (valores.TryGetValue(todo[(a + 2)..b].Trim(), out var valor))
                campos.Add((a, b + 2 - a, valor));

            busca = b + 2;
        }

        if (campos.Count == 0) return [.. trozos.Select(f => Copiar(f, f.T))];

        var piezas = new List<(int Cual, string Texto)>();

        int cual = 0;    // fragmento en el que va el recorrido
        int usado = 0;   // caracteres ya consumidos de ese fragmento
        int donde = 0;   // posicion dentro de `todo`

        void Avanzar(int cuantos, bool emitir)
        {
            while (cuantos > 0)
            {
                if (usado == trozos[cual].T.Length) { cual++; usado = 0; }

                int coge = Math.Min(cuantos, trozos[cual].T.Length - usado);

                if (emitir) piezas.Add((cual, trozos[cual].T.Substring(usado, coge)));

                usado += coge;
                cuantos -= coge;
                donde += coge;
            }
        }

        foreach (var (inicio, largo, valor) in campos)
        {
            Avanzar(inicio - donde, true);

            // El formato del valor es el del sitio donde empieza el
            // campo, no el de donde acaba.
            if (usado == trozos[cual].T.Length && cual + 1 < trozos.Count)
            {
                cual++;
                usado = 0;
            }

            piezas.Add((cual, valor));
            Avanzar(largo, false);
        }

        Avanzar(todo.Length - donde, true);

        var salida = new List<Fragmento>();

        foreach (var (indice, texto) in piezas)
        {
            if (texto.Length == 0) continue;

            // Piezas seguidas con el mismo formato vuelven a ser una
            // sola: si no, cada pegado multiplicaria los fragmentos.
            if (salida.Count > 0 && MismoFormato(salida[^1], trozos[indice]))
            {
                salida[^1].T += texto;
                continue;
            }

            salida.Add(Copiar(trozos[indice], texto));
        }

        return salida;
    }
}
