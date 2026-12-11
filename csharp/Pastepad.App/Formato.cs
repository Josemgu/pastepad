using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls;
using Pastepad.Nucleo;
using Windows.UI;

namespace Pastepad.App;

/// <summary>
/// El puente entre el <see cref="RichEditBox"/> y los fragmentos que van
/// a snippets.json.
///
/// El editor de texto enriquecido lo pone WinUI: <c>RichEditBox</c> con
/// su <c>ITextDocument</c>. La barra de botones no, y no es un olvido —
/// la propia documentacion del control lo dice: "los botones de formato
/// no son parte del rich edit box; deberias ofrecer al menos un juego
/// minimo y programar sus acciones".
///
/// Lo que se guarda sigue siendo lo de siempre: una lista de
/// <see cref="Fragmento"/> con fuente, tamaño, negrita, cursiva,
/// subrayado y color. No hace falta tocar el formato del archivo.
/// </summary>
internal static class Formato
{
    /// <summary>
    /// El color con que se ENSEÑA el negro de fabrica en cada caja.
    ///
    /// Lo guardado va en negro #000000 porque acaba en un correo, que se
    /// lee sobre blanco. Desde la 4.18.0 el editor de los guardados tiene
    /// el fondo del panel, que en tema oscuro es casi negro: el texto de
    /// fabrica no se veria. Asi que el negro entra en pantalla con el
    /// color del texto del tema y sale otra vez como negro al guardar. Lo
    /// que lleva un color elegido a proposito se queda como esta.
    ///
    /// Por caja y sin retenerla: la tabla no impide que una caja que ya
    /// nadie usa se libere.
    /// </summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RichEditBox, string>
        _tintas = new();

    static string TintaDe(RichEditBox caja) =>
        _tintas.TryGetValue(caja, out var tinta) ? tinta : Config.ColorDef;

    static bool EsFabrica(string hex) =>
        string.Equals(hex, Config.ColorDef, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// El editor separa los parrafos con \r a secas y lo guardado lleva
    /// \r\n. Sin convertirlo, las posiciones se corren un caracter por
    /// cada salto y el formato se aplica desplazado.
    /// </summary>
    static string ParaElEditor(string t) =>
        Modelo.NormalizarSaltos(t).Replace("\r\n", "\r");

    public static string AHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    // ------------------------------------------------------- cargar

    /// <param name="tinta">
    /// Con que color enseñar el negro de fabrica en esta caja. Nulo es
    /// enseñarlo negro, que es lo que quiere una hoja clara.
    /// </param>
    public static void Cargar(
        RichEditBox caja, IReadOnlyList<Fragmento> runs, string? tinta = null)
    {
        if (tinta is not null) _tintas.AddOrUpdate(caja, tinta);
        else _tintas.Remove(caja);

        string enPantalla = TintaDe(caja);
        var doc = caja.Document;

        var trozos = runs
            .Select(f => (Frag: f, Texto: ParaElEditor(f.T)))
            .Where(x => x.Texto.Length > 0)
            .ToList();

        // Lo que se escriba en un documento vacio sale con esto: sin
        // fijarlo, una nota nueva se guardaba con la fuente que el
        // control trae de serie y no con la Calibri 11 de siempre.
        var porDefecto = doc.GetDefaultCharacterFormat();
        Vestir(porDefecto, Modelo.CrearFragmento(""), enPantalla);
        doc.SetDefaultCharacterFormat(porDefecto);

        doc.BatchDisplayUpdates();

        try
        {
            doc.SetText(TextSetOptions.None,
                        string.Concat(trozos.Select(x => x.Texto)));

            int i = 0;

            foreach (var (frag, texto) in trozos)
            {
                var rango = doc.GetRange(i, i + texto.Length);

                var cf = rango.CharacterFormat;
                Vestir(cf, frag, enPantalla);
                rango.CharacterFormat = cf;

                i += texto.Length;
            }
        }
        finally
        {
            doc.ApplyDisplayUpdates();
        }

        // El cursor al principio y sin seleccionar nada: abrir un
        // guardado con todo el texto marcado invita a borrarlo de un
        // teclazo.
        doc.Selection.SetRange(0, 0);
    }

    static void Vestir(ITextCharacterFormat cf, Fragmento f, string tinta)
    {
        cf.Name = f.F;
        cf.Size = f.S;
        cf.Bold = f.B != 0 ? FormatEffect.On : FormatEffect.Off;
        cf.Italic = f.I != 0 ? FormatEffect.On : FormatEffect.Off;
        cf.Underline = f.U != 0 ? UnderlineType.Single : UnderlineType.None;
        cf.ForegroundColor = Estilo.Desde(EsFabrica(f.C) ? tinta : f.C);
    }

    // -------------------------------------------------------- leer

    /// <summary>
    /// El texto plano, que es lo que se pega sin formato, lo que se
    /// busca y de donde sale el titulo.
    /// </summary>
    public static string TextoPlano(RichEditBox caja)
    {
        caja.Document.GetText(TextGetOptions.None, out string t);

        // El documento siempre acaba en un salto de parrafo que el
        // usuario no escribio.
        return t.TrimEnd('\r');
    }

    /// <summary>
    /// El documento convertido en fragmentos. Se recorre por tramos de
    /// formato igual —<c>TextRangeUnit.CharacterFormat</c>, que la
    /// documentacion define como "un tramo de caracteres con las mismas
    /// propiedades de formato"—, no caracter a caracter: con una
    /// plantilla de cien lineas serian miles de llamadas.
    /// </summary>
    public static List<Fragmento> Leer(RichEditBox caja)
    {
        var doc = caja.Document;
        string texto = TextoPlano(caja);
        string tinta = TintaDe(caja);

        var salida = new List<Fragmento>();
        if (texto.Length == 0) return salida;

        int i = 0;

        // Tope de vueltas: si el recorrido por tramos no avanzara, esto
        // seria un bucle infinito con la ventana colgada.
        for (int vuelta = 0; i < texto.Length && vuelta <= texto.Length; vuelta++)
        {
            var marca = doc.GetRange(i, i);
            marca.MoveEnd(TextRangeUnit.CharacterFormat, 1);

            int fin = marca.EndPosition;
            if (fin <= i || fin > texto.Length) fin = texto.Length;

            var f = De(doc.GetRange(i, fin).CharacterFormat, texto[i..fin], tinta);

            if (salida.Count > 0 && Modelo.MismoFormato(salida[^1], f))
                salida[^1].T += f.T;
            else
                salida.Add(f);

            i = fin;
        }

        // El formato es un adorno; el texto no. Si el recorrido no
        // reprodujo el documento carácter por carácter, se guarda plano
        // antes que guardar mal — y se deja dicho por que.
        string rearmado = Modelo.TextoDe(salida);

        if (rearmado != texto)
        {
            Registro.Anotar(
                $"el recorrido por tramos de formato dio {rearmado.Length} "
                + $"caracteres y el documento tiene {texto.Length}; "
                + "se guarda sin formato para no perder texto");

            return [Modelo.CrearFragmento(texto)];
        }

        return salida;
    }

    static Fragmento De(ITextCharacterFormat cf, string texto, string tinta)
    {
        // Lo que esta en la tinta de pantalla es el negro de fabrica.
        string color = AHex(cf.ForegroundColor);
        if (string.Equals(color, tinta, StringComparison.OrdinalIgnoreCase))
            color = Config.ColorDef;

        string fuente = cf.Name;
        if (string.IsNullOrWhiteSpace(fuente)) fuente = Config.FuenteDef;

        int tam = (int)Math.Round(cf.Size);
        if (tam <= 0) tam = Config.TamDef;

        return Modelo.CrearFragmento(
            texto,
            fuente,
            tam,
            cf.Bold == FormatEffect.On ? 1 : 0,
            cf.Italic == FormatEffect.On ? 1 : 0,
            cf.Underline is UnderlineType.None or UnderlineType.Undefined ? 0 : 1,
            color);
    }

    // ------------------------------------------------- la seleccion

    public static void Negrita(RichEditBox caja) =>
        Cambiar(caja, cf => cf.Bold = Alternar(cf.Bold));

    public static void Cursiva(RichEditBox caja) =>
        Cambiar(caja, cf => cf.Italic = Alternar(cf.Italic));

    public static void Subrayado(RichEditBox caja) =>
        Cambiar(caja, cf => cf.Underline =
            cf.Underline == UnderlineType.Single
                ? UnderlineType.None
                : UnderlineType.Single);

    /// <summary>
    /// Vuelve todo a Calibri 11 sin adornos, en el negro de fabrica: el
    /// que se ve en esta caja, que se guarda como negro.
    /// </summary>
    public static void Limpiar(RichEditBox caja) => Cambiar(caja, cf =>
    {
        cf.Name = Config.FuenteDef;
        cf.Size = Config.TamDef;
        cf.Bold = FormatEffect.Off;
        cf.Italic = FormatEffect.Off;
        cf.Underline = UnderlineType.None;
        cf.ForegroundColor = Estilo.Desde(TintaDe(caja));
    });

    /// <summary>
    /// <c>FormatEffect.Undefined</c> sale cuando la seleccion mezcla
    /// trozos en negrita y trozos sin ella. Ahi se pone negrita a todo,
    /// que es lo que hace Word.
    /// </summary>
    static FormatEffect Alternar(FormatEffect actual) =>
        actual == FormatEffect.On ? FormatEffect.Off : FormatEffect.On;

    static void Cambiar(RichEditBox caja, Action<ITextCharacterFormat> que)
    {
        var sel = caja.Document.Selection;
        if (sel is null) return;

        var cf = sel.CharacterFormat;
        que(cf);
        sel.CharacterFormat = cf;

        caja.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
    }

    // --------------------------------------------------------- vinetas

    public static void Vinetas(RichEditBox caja) =>
        PorLineas(caja, Modelo.AlternarVinetas);

    public static void Numeros(RichEditBox caja) =>
        PorLineas(caja, Modelo.AlternarNumeros);

    /// <summary>
    /// Aplica un cambio de principio de linea a los parrafos tocados.
    ///
    /// **Solo se reescribe el trocito que cambia**, no la linea entera.
    /// Sustituir el parrafo completo le pone a todo el formato del primer
    /// caracter: poner una viñeta a una linea con una palabra en negrita
    /// se llevaba la negrita por delante.
    /// </summary>
    static void PorLineas(RichEditBox caja, Func<string, string> cambio)
    {
        var doc = caja.Document;
        var sel = doc.Selection;
        if (sel is null) return;

        int a = Math.Min(sel.StartPosition, sel.EndPosition);
        int b = Math.Max(sel.StartPosition, sel.EndPosition);

        var bloque = doc.GetRange(a, b);
        bloque.Expand(TextRangeUnit.Paragraph);

        int inicio = bloque.StartPosition;
        string antes = bloque.Text;

        // Expand se lleva tambien el salto final del ultimo parrafo, y
        // con el aparecia una linea vacia de mas al final.
        bool salto = antes.EndsWith('\r');
        if (salto) antes = antes[..^1];

        string despues = cambio(antes);
        if (despues == antes) return;

        var viejas = antes.Split('\r');
        var nuevas = despues.Split('\r');

        if (viejas.Length != nuevas.Length) return;

        doc.BatchDisplayUpdates();

        try
        {
            // De atras hacia delante: cada cambio mueve lo que viene
            // despues, y las posiciones de delante siguen valiendo.
            int desde = inicio + antes.Length;

            for (int i = viejas.Length - 1; i >= 0; i--)
            {
                desde -= viejas[i].Length;

                int comun = 0;

                while (comun < viejas[i].Length && comun < nuevas[i].Length
                       && viejas[i][^(comun + 1)] == nuevas[i][^(comun + 1)])
                {
                    comun++;
                }

                int quita = viejas[i].Length - comun;
                string pon = nuevas[i][..(nuevas[i].Length - comun)];

                if (quita > 0 || pon.Length > 0)
                    doc.GetRange(desde, desde + quita).Text = pon;

                desde--;   // el \r que separa esta linea de la anterior
            }
        }
        finally
        {
            doc.ApplyDisplayUpdates();
        }

        caja.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
    }

    // ------------------------------------------------- barra de un apunte

    /// <summary>
    /// La barra corta de un apunte: negrita, cursiva, subrayado, viñetas,
    /// numeracion y quitar el formato. Sin fuente, tamaño ni color: un
    /// apunte no sale de pastepad, y lo que sirve ahi es marcar lo
    /// importante y hacer listas.
    ///
    /// Con iconos de Segoe Fluent Icons y no con letras. Los botones
    /// llevan el estilo de los de la cabecera, cuya fuente es la de
    /// iconos, y una letra escrita en esa fuente salia como un cuadrado
    /// vacio: el usuario vio una fila de cuadrados. La numeracion es texto
    /// y por eso lleva su propia fuente.
    /// </summary>
    public static void LlenarBarra(
        Microsoft.UI.Xaml.Controls.Panel barra, RichEditBox caja)
    {
        barra.Children.Clear();

        barra.Children.Add(Boton(Textos.T("Negrita"), Icono("\uE8DD"), () => Negrita(caja), caja));
        barra.Children.Add(Boton(Textos.T("Cursiva"), Icono("\uE8DB"), () => Cursiva(caja), caja));
        barra.Children.Add(Boton(Textos.T("Subrayado"), Icono("\uE8DC"), () => Subrayado(caja), caja));
        barra.Children.Add(Boton(Textos.T("Viñetas"), Icono("\uE8FD"), () => Vinetas(caja), caja));

        barra.Children.Add(Boton(Textos.T("Numeración"), new TextBlock
        {
            Text = "1.",
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe UI"),
            FontSize = 12,
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center,
            VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center,
        }, () => Numeros(caja), caja));

        barra.Children.Add(Boton(
            Textos.T("Quitar el formato"), Icono(Estilo.Iconos.Escoba), () => Limpiar(caja), caja));
    }

    static FontIcon Icono(string glifo) => new()
    {
        Glyph = glifo,
        FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"),
        FontSize = 13,
    };

    static Button Boton(string rotulo, Microsoft.UI.Xaml.UIElement dentro,
                        Action accion, RichEditBox caja)
    {
        var b = new Button
        {
            Content = dentro,
            Style = (Microsoft.UI.Xaml.Style)
                Microsoft.UI.Xaml.Application.Current.Resources["PpIconoCabecera"],
        };

        ToolTipService.SetToolTip(b, rotulo);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, rotulo);

        b.Click += (_, _) =>
        {
            accion();

            // El formato se aplica a la seleccion; devolverle el foco a la
            // caja deja seguir escribiendo sin tener que hacer clic.
            caja.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
        };

        return b;
    }
}
