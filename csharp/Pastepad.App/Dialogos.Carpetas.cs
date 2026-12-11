using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Pastepad.Nucleo;
using Windows.System;

namespace Pastepad.App;

/// <summary>
/// Los dialogos de carpetas: agregar una lista de golpe, renombrar y
/// quitar carpetas, y editar el contenido de una carpeta linea a linea.
/// </summary>
public static partial class Dialogos
{
    // ---------------------------------------------------- lista masiva

    /// <summary>
    /// La maqueta 07: pegar varias lineas y crear una nota por cada una
    /// o una sola con todo. Devuelve null si se cancelo.
    /// </summary>
    public static async Task<List<string>?> Lista(XamlRoot raiz, string carpeta)
    {
        var caja = Campo(lineas: 8, alto: 150);

        var porLinea = new RadioButton
        {
            Content = Textos.T("Una nota por cada línea"),
            IsChecked = true,
            FontSize = Estilo.TMenor,
            MinHeight = 26,
        };

        var juntas = new RadioButton
        {
            Content = Textos.T("Todo junto en una sola nota"),
            FontSize = Estilo.TMenor,
            MinHeight = 26,
        };

        var limpiar = new CheckBox
        {
            Content = Textos.T("Quitar numeración y viñetas"),
            IsChecked = true,
            FontSize = Estilo.TMenor,
            MinHeight = 26,
        };

        var cuenta = new TextBlock
        {
            Text = Textos.T("%d notas", 0),
            FontSize = Estilo.TMenor,
            Foreground = Estilo.Pincel(Estilo.Actual.Tenue),
            VerticalAlignment = VerticalAlignment.Center,
        };

        List<string> Trocear()
        {
            string bruto = caja.Text;
            if (bruto.Trim().Length == 0) return [];

            if (juntas.IsChecked == true) return [bruto.Trim()];

            var salida = new List<string>();

            // Las lineas las parte el nucleo: lo que devuelve el TextBox
            // viene separado por \r a secas y partirlo por \n dejaba las
            // sesenta lineas convertidas en una sola nota.
            foreach (var linea in Modelo.LineasDe(bruto))
            {
                string l = limpiar.IsChecked == true ? SinVineta(linea) : linea;
                if (l.Length > 0) salida.Add(l);
            }

            return salida;
        }

        void Recontar()
        {
            int n = Trocear().Count;
            cuenta.Text = Textos.T(n == 1 ? "%d nota" : "%d notas", n);
        }

        caja.TextChanged += (_, _) => Recontar();
        porLinea.Checked += (_, _) => Recontar();
        juntas.Checked += (_, _) => Recontar();
        limpiar.Checked += (_, _) => Recontar();
        limpiar.Unchecked += (_, _) => Recontar();

        var cancelar = Boton(Textos.T("Cancelar"), "normal");
        var agregar = Boton(Textos.T("Agregar"), "acento", 86);

        var cuerpo = CuerpoConHueco(
            [Titulo(Textos.T("Agregar a %s", carpeta))],
            caja,
            [
                new Border { Height = Estilo.E3 },
                porLinea,
                juntas,
                limpiar,
                cuenta,
                Pie(cancelar, agregar),
            ]);

        var dialogo = Caja(cuerpo);

        List<string>? salida = null;

        cancelar.Click += (_, _) => dialogo.Hide();

        agregar.Click += (_, _) =>
        {
            var trozos = Trocear();
            if (trozos.Count == 0) return;

            salida = trozos;
            dialogo.Hide();
        };

        dialogo.Opened += (_, _) => caja.Focus(FocusState.Programmatic);

        await dialogo.ShowAsync();
        return salida;
    }

    /// <summary>Quita "1. ", "- ", "• " y demas del principio.</summary>
    static string SinVineta(string linea)
    {
        int i = 0;

        while (i < linea.Length && char.IsDigit(linea[i])) i++;

        if (i > 0 && i < linea.Length && (linea[i] == '.' || linea[i] == ')'))
            return linea[(i + 1)..].TrimStart();

        if (linea.Length > 1 && (linea[0] is '-' or '*' or '•' or '·'))
            return linea[1..].TrimStart();

        return linea;
    }

    // ------------------------------------------------------- carpetas

    /// <summary>
    /// Lo que el usuario decidio sobre una carpeta: como se llama ahora
    /// y si se va. Nombre es como se llamaba al abrir el dialogo, que es
    /// por donde el almacen la encuentra.
    /// </summary>
    public sealed record CambioCarpeta(string Nombre, string Nuevo, bool Quitada);

    /// <summary>Un boton de solo icono, para las acciones de una fila.</summary>
    static Button IconoFila(string glifo, string rotulo, string color)
    {
        var b = new Button
        {
            Content = new TextBlock
            {
                Text = glifo,
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 14,
                Foreground = Estilo.Pincel(color),
            },
            Width = 32,
            Height = 32,
            MinWidth = 32,
            MinHeight = 32,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(Estilo.RControl),
            Background = Estilo.Pincel(Estilo.Actual.Tarjeta),
            BorderBrush = Estilo.Pincel(Estilo.Actual.Borde),
            // Igual que el boton secundario: en claro la tarjeta es del
            // mismo blanco que el dialogo y sin borde no se ve.
            BorderThickness = new Thickness(Estilo.EsClaro ? 1 : 0),
        };

        ToolTipService.SetToolTip(b, rotulo);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, rotulo);

        return b;
    }

    /// <summary>
    /// Editar las carpetas: renombrarlas y quitar las que sobran, todas
    /// en la misma pantalla.
    ///
    /// Existe porque no habia forma de llegar a esto. Renombrar y
    /// eliminar estaban en el desplegable de carpetas, pero solo de la
    /// carpeta que estuviera puesta: con "Todas las carpetas" —que es lo
    /// que hay al abrir— no salia ninguna de las dos, y desde que se
    /// elige una hay que volver a abrir el desplegable para verlas. El
    /// usuario lo conto como que las carpetas no tienen boton de editar.
    ///
    /// Nada se pierde hasta pulsar Guardar: quitar marca la fila y se
    /// puede deshacer. Es lo que hacia la version anterior, y un clic de
    /// mas no cuesta nada.
    /// </summary>
    public static async Task<List<CambioCarpeta>?> Carpetas(
        XamlRoot raiz, IReadOnlyList<(string Nombre, int Cuantos)> carpetas)
    {
        var campos = new List<(string Nombre, TextBox Campo)>();
        var quitadas = new HashSet<string>();

        var lista = new StackPanel { Spacing = Estilo.E1 };

        foreach (var (nombre, cuantos) in carpetas)
        {
            var campo = Campo(nombre, alto: 32);
            campos.Add((nombre, campo));

            var cuenta = new TextBlock
            {
                Text = Textos.T(cuantos == 1 ? "%d texto" : "%d textos", cuantos),
                FontSize = Estilo.TMini,
                Foreground = Estilo.Pincel(Estilo.Actual.Tenue),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(Estilo.E2, 0, Estilo.E2, 0),
            };

            var quitar = IconoFila(
                Estilo.Iconos.Papelera, Textos.T("Quitar"), Estilo.Rojo);

            var fila = new Grid();
            fila.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
            });
            fila.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fila.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(cuenta, 1);
            Grid.SetColumn(quitar, 2);

            fila.Children.Add(campo);
            fila.Children.Add(cuenta);
            fila.Children.Add(quitar);

            string cual = nombre;

            quitar.Click += (_, _) =>
            {
                bool fuera = !quitadas.Remove(cual);
                if (fuera) quitadas.Add(cual);

                campo.IsEnabled = !fuera;
                fila.Opacity = fuera ? 0.45 : 1.0;

                if (quitar.Content is TextBlock icono)
                {
                    icono.Text = fuera
                        ? Estilo.Iconos.Deshacer
                        : Estilo.Iconos.Papelera;

                    icono.Foreground = Estilo.Pincel(
                        fuera ? Estilo.Actual.Medio : Estilo.Rojo);
                }

                ToolTipService.SetToolTip(
                    quitar, Textos.T(fuera ? "Recuperar" : "Quitar"));
            };

            lista.Children.Add(fila);
        }

        if (carpetas.Count == 0)
            lista.Children.Add(Nota(Textos.T("Todavía no hay carpetas.")));

        var cancelar = Boton(Textos.T("Cancelar"), "normal");
        var guardar = Boton(Textos.T("Guardar"), "acento", 94);

        // La lista va dentro del hueco que sobra: con veinte carpetas se
        // desplaza por dentro y el pie sigue donde estaba. La barra, en
        // Hidden como en el resto de los dialogos; medido, la rueda y el
        // teclado siguen desplazando.
        var rodillo = new ScrollViewer
        {
            Content = lista,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        };

        var cuerpo = CuerpoConHueco(
            [Titulo(Textos.T("Carpetas"))],
            rodillo,
            [
                new Border { Height = Estilo.E3 },
                Nota(Textos.T("Al guardar se eliminan las carpetas quitadas "
                            + "y los textos que tengan dentro.")),
                Pie(cancelar, guardar),
            ]);

        var dialogo = Caja(cuerpo);

        List<CambioCarpeta>? salida = null;

        cancelar.Click += (_, _) => dialogo.Hide();

        guardar.Click += (_, _) =>
        {
            var cambios = new List<CambioCarpeta>();

            foreach (var (nombre, campo) in campos)
            {
                bool fuera = quitadas.Contains(nombre);
                string nuevo = campo.Text.Trim();

                // Un nombre en blanco no borra la carpeta: eso se pide
                // con la papelera, que si avisa de lo que se lleva por
                // delante.
                if (nuevo.Length == 0) nuevo = nombre;

                if (!fuera && nuevo == nombre) continue;

                cambios.Add(new CambioCarpeta(nombre, nuevo, fuera));
            }

            salida = cambios;
            dialogo.Hide();
        };

        await dialogo.ShowAsync();
        return salida;
    }

    /// <summary>
    /// La carpeta entera en una sola caja, una nota por linea, cargada
    /// con lo que ya hay. Devuelve el texto que el usuario deja, o null
    /// si se cancelo.
    ///
    /// Sustituye a la lista con un lapiz por nota de la 4.0.1, que era lo
    /// que se habia entendido mal: con 3000 notas, quitar cien de una en
    /// una son trescientos clics. Aqui es el mismo gesto que "Agregar a
    /// esta carpeta" —la caja que el usuario ya conoce— pero precargada.
    ///
    /// **Sin las opciones de "Agregar".** Ahi se elige entre una nota por
    /// linea y todo junto en una sola; aqui "todo junto" convertiria 3000
    /// notas en una y no hay forma de deshacerlo. Y quitar numeracion y
    /// vinetas sirve para material recien pegado de fuera, no para lo que
    /// el propio programa guardo.
    ///
    /// La confirmacion va en bucle y no anidada: el editor se cierra,
    /// pregunta, y si el usuario se echa atras vuelve a abrirse **con lo
    /// que habia escrito**. Perder cien ediciones por haber dicho que no seria el
    /// mismo fallo que se venia a arreglar.
    /// </summary>
    public static async Task<string?> EditarCarpeta(
        XamlRoot raiz, string carpeta, Modelo.CarpetaEnLineas antes)
    {
        string valor = antes.Texto;

        while (true)
        {
            var (texto, seVan) = await PasadaCarpeta(raiz, carpeta, antes, valor);

            if (texto is null) return null;
            if (seVan == 0) return texto;

            string aviso = Textos.T(
                seVan == 1
                    ? "¿Guardar? Se eliminará %d nota de %s. Esto no se puede deshacer."
                    : "¿Guardar? Se eliminarán %d notas de %s. Esto no se puede deshacer.",
                seVan, carpeta);

            if (await Confirmar(raiz, aviso)) return texto;

            valor = texto;
        }
    }

    /// <summary>
    /// Una apertura del editor de carpeta. Devuelve lo escrito y cuantas
    /// notas desapareceran, o null si se cancelo.
    /// </summary>
    static async Task<(string? Texto, int SeVan)> PasadaCarpeta(
        XamlRoot raiz, string carpeta, Modelo.CarpetaEnLineas antes, string valor)
    {
        var caja = Campo(valor, lineas: 10, alto: 200);

        var cuenta = new TextBlock
        {
            FontSize = Estilo.TMenor,
            Foreground = Estilo.Pincel(Estilo.Actual.Tenue),
        };

        // El numero de bajas va aparte y en rojo. Es el dato por el que
        // este dialogo puede hacer daño: guardar aqui borra de golpe todo
        // lo que ya no este escrito, y eso tiene que verse antes de
        // pulsar, no despues.
        var bajas = new TextBlock
        {
            FontSize = Estilo.TMenor,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = Estilo.Pincel(Estilo.Rojo),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };

        var cancelar = Boton(Textos.T("Cancelar"), "normal");
        var guardar = Boton(Textos.T("Guardar"), "acento", 94);

        int seVan = 0;

        void Recontar()
        {
            var f = Modelo.FusionarCarpeta(antes, caja.Text, carpeta);

            seVan = f.Quitadas.Count;

            cuenta.Text = Textos.T(
                f.Resultado.Count == 1 ? "%d nota" : "%d notas", f.Resultado.Count);

            bajas.Visibility = seVan == 0 ? Visibility.Collapsed : Visibility.Visible;

            if (seVan > 0)
            {
                bajas.Text = Textos.T(
                    seVan == 1
                        ? "Se eliminará %d nota al guardar"
                        : "Se eliminarán %d notas al guardar",
                    seVan);
            }

            // Y el boton se vuelve rojo cuando guardar borra: es la misma
            // señal que ya lleva "Sí, borrar", sin depender de leer.
            guardar.Background = Estilo.Pincel(
                seVan > 0 ? Estilo.Peligro : Estilo.ColorAcento.Color);

            guardar.Foreground = seVan > 0
                ? new SolidColorBrush(Microsoft.UI.Colors.White)
                : Estilo.Pincel(Estilo.ColorAcento.Sobre);
        }

        Recontar();
        caja.TextChanged += (_, _) => Recontar();

        var abajo = new List<UIElement>
        {
            new Border { Height = Estilo.E3 },
            Nota(Textos.T("Una nota por línea. Al guardar, la carpeta "
                        + "queda como lo que dejes aquí.")),
        };

        // Solo cuando las hay: una nota al pie que casi siempre dice
        // "cero" es ruido que se deja de leer.
        if (antes.DeVariasLineas.Count > 0)
        {
            abajo.Add(Nota(Textos.T(
                "Las notas de varias líneas (%d) se quedan como están.",
                antes.DeVariasLineas.Count)));
        }

        abajo.Add(cuenta);
        abajo.Add(bajas);
        abajo.Add(Pie(cancelar, guardar));

        var cuerpo = CuerpoConHueco(
            [Titulo(Textos.T("Contenido de %s", carpeta))],
            caja,
            abajo);

        var dialogo = Caja(cuerpo);

        string? salida = null;

        cancelar.Click += (_, _) => dialogo.Hide();

        guardar.Click += (_, _) =>
        {
            salida = caja.Text;
            dialogo.Hide();
        };

        dialogo.Opened += (_, _) => caja.Focus(FocusState.Programmatic);

        await dialogo.ShowAsync();

        return (salida, seVan);
    }
}
