using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Pastepad.Nucleo;
using Windows.System;

namespace Pastepad.App;

/// <summary>
/// Los dialogos, Apariencia: tema, acento, atajo, carpetas, idioma y el
/// aviso de version nueva.
/// </summary>
public static partial class Dialogos
{
    // ----------------------------------------------------- apariencia

    public sealed record Preferencias(
        string Acento, string Tema, string Atajo, string Carpetas, string Idioma,
        bool AvisarNovedades);

    /// <summary>
    /// Una fila de ajuste al estilo de la Configuracion de Windows 11:
    /// rotulo arriba, control debajo, sobre una tarjeta. Es el lenguaje
    /// al que se parece el resto del panel, y deja leer el dialogo de
    /// arriba abajo sin buscar donde esta cada cosa.
    ///
    /// **Siempre apilado, tambien con el panel ancho.** Hubo un intento
    /// de ponerlo en dos columnas cuando cabia, y se retiro despues de
    /// medirlo: la fila de dos columnas no entra sin romper algo hasta
    /// un panel de unos 455, muy por encima de los 380 de fabrica.
    /// Por debajo de eso, o el rotulo se parte en dos y tres lineas, o
    /// el ComboBox recorta su valor **por la izquierda** —"l + Shift +
    /// V" en vez de "Ctrl + Shift + V"—, que es perder el dato sin
    /// avisar. Una sola disposicion en todo el rango 300-720 es ademas
    /// una clase entera de fallos que no hay que volver a comprobar a
    /// siete anchos distintos.
    /// </summary>
    static Border Ajuste(string rotulo, string? detalle, FrameworkElement control)
    {
        var texto = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        // El rotulo se parte en varias lineas antes que cortarse: con el
        // panel en su ancho minimo, 300, la columna de la etiqueta se
        // queda en unos 70 px y "Atajo para abrir" no cabe de una pieza.
        // Una etiqueta en dos lineas se lee; una cortada, no.
        texto.Children.Add(new TextBlock
        {
            Text = rotulo,
            FontSize = Estilo.TCuerpo,
            Foreground = Estilo.Pincel(Estilo.Actual.Texto),
            TextWrapping = TextWrapping.WrapWholeWords,
        });

        if (detalle is not null)
        {
            texto.Children.Add(new TextBlock
            {
                Text = detalle,
                FontSize = Estilo.TMini,
                Foreground = Estilo.Pincel(Estilo.Actual.Medio),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        // El control se estira a todo el ancho de la tarjeta, asi que
        // pierde el ancho fijo con el que viene.
        control.Width = double.NaN;
        control.HorizontalAlignment = HorizontalAlignment.Stretch;

        texto.Margin = new Thickness(0, 0, 0, Estilo.E2);

        var dentro = new StackPanel();
        dentro.Children.Add(texto);
        dentro.Children.Add(control);

        return new Border
        {
            Background = Estilo.Pincel(Estilo.Actual.Tarjeta),
            BorderBrush = Estilo.Pincel(Estilo.Actual.Borde),
            BorderThickness = new Thickness(Estilo.EsClaro ? 1 : 0),
            CornerRadius = new CornerRadius(Estilo.RControl),
            Padding = new Thickness(Estilo.E4, Estilo.E3, Estilo.E4, Estilo.E3),
            Margin = new Thickness(0, 0, 0, Estilo.E1),
            MinHeight = 52,
            Child = dentro,
        };
    }

    /// <summary>El rotulo de un grupo de ajustes.</summary>
    static TextBlock Seccion(string texto, bool primera = false) => new()
    {
        Text = texto,
        FontSize = Estilo.TMenor,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Foreground = Estilo.Pincel(Estilo.Actual.Medio),
        Margin = new Thickness(0, primera ? 0 : Estilo.E4 + Estilo.E1, 0, Estilo.E2),
    };

    /// <summary>
    /// 190 es lo que pide el valor mas largo que puede salir dentro,
    /// "Ctrl + Shift + Espacio", con su flecha y su relleno.
    /// </summary>
    static ComboBox Desplegable(int ancho = 190) => new()
    {
        Width = ancho,
        Height = 32,
        MinHeight = 32,
        CornerRadius = new CornerRadius(Estilo.RControl),
        FontSize = Estilo.TMenor,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>
    /// La maqueta 08, reorganizada. Tres grupos, en el orden en que se
    /// tocan: lo que se ve, como se ordenan las carpetas, y lo que
    /// depende del sistema.
    ///
    /// Ya no hay selector de tamano: el panel se estira arrastrando sus
    /// bordes y se acuerda solo, asi que unos preajustes fijos al lado
    /// de algo que ya se adapta sobran y confunden.
    /// </summary>
    public static async Task<Preferencias?> Apariencia(
        XamlRoot raiz, Preferencias actual)
    {
        var elegido = actual;

        var cuerpo = Cuerpo();

        cuerpo.Children.Add(Titulo(Textos.T("Apariencia")));

        // ------------------------------------------------------ colores
        cuerpo.Children.Add(Seccion(Textos.T("Color de acento"), primera: true));

        var bolitas = new VariableSizedWrapGrid
        {
            Orientation = Orientation.Horizontal,
            MaximumRowsOrColumns = 9,
            Margin = new Thickness(0, 0, 0, Estilo.E1),
        };

        var marcas = new Dictionary<string, TextBlock>();

        foreach (var (nombre, par) in Estilo.Acentos)
        {
            var marca = new TextBlock
            {
                Text = Estilo.Iconos.Marca,
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 13,
                Foreground = Estilo.Pincel(par.Sobre),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = nombre == actual.Acento
                    ? Visibility.Visible
                    : Visibility.Collapsed,
            };

            marcas[nombre] = marca;

            var bolita = new Button
            {
                Width = 34,
                Height = 34,
                MinWidth = 34,
                MinHeight = 34,
                Margin = new Thickness(0, 0, Estilo.E2, Estilo.E2),
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(17),
                BorderThickness = new Thickness(0),
                Background = Estilo.Pincel(par.Color),
                Content = marca,
                Tag = nombre,
            };

            // El globo y el nombre accesible, del mismo texto: una bolita
            // de color sin rotulo no se puede elegir de oido.
            ToolTipService.SetToolTip(bolita, nombre);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bolita, nombre);

            bolita.Click += (r, _) =>
            {
                if (r is not Button b || b.Tag is not string cual) return;

                foreach (var m in marcas) m.Value.Visibility = Visibility.Collapsed;
                marcas[cual].Visibility = Visibility.Visible;

                elegido = elegido with { Acento = cual };
            };

            bolitas.Children.Add(bolita);
        }

        cuerpo.Children.Add(bolitas);

        var fondos = Desplegable();

        foreach (var clave in Estilo.Temas.Keys)
            fondos.Items.Add(Textos.T(Estilo.NombreTema(clave)));

        fondos.SelectedItem = Textos.T(Estilo.NombreTema(actual.Tema));

        fondos.SelectionChanged += (_, _) =>
        {
            foreach (var clave in Estilo.Temas.Keys)
            {
                if (Textos.T(Estilo.NombreTema(clave))
                    == fondos.SelectedItem as string)
                {
                    elegido = elegido with { Tema = clave };
                    return;
                }
            }
        };

        cuerpo.Children.Add(Ajuste(
            Textos.T("Fondo"),
            null,
            fondos));

        // ------------------------------------------------------ carpetas
        cuerpo.Children.Add(Seccion(Textos.T("Carpetas")));

        var modos = Desplegable();
        modos.Items.Add(Textos.T("Lista desplegable"));
        modos.Items.Add(Textos.T("Fichas en fila"));
        modos.SelectedIndex = actual.Carpetas == "fichas" ? 1 : 0;

        modos.SelectionChanged += (_, _) =>
            elegido = elegido with
            {
                Carpetas = modos.SelectedIndex == 1 ? "fichas" : "menu",
            };

        cuerpo.Children.Add(Ajuste(
            Textos.T("Cómo se enseñan"),
            null,
            modos));

        // ------------------------------------------------------- sistema
        cuerpo.Children.Add(Seccion(Textos.T("Sistema")));

        var atajos = Desplegable();

        foreach (var par in Config.Atajos) atajos.Items.Add(par.Value);

        atajos.SelectedItem = Config.Atajos.TryGetValue(actual.Atajo, out var legible)
            ? legible
            : Config.Atajos[Config.AtajoDef];

        atajos.SelectionChanged += (_, _) =>
        {
            foreach (var par in Config.Atajos)
            {
                if (par.Value == atajos.SelectedItem as string)
                {
                    elegido = elegido with { Atajo = par.Key };
                    return;
                }
            }
        };

        cuerpo.Children.Add(
            Ajuste(Textos.T("Atajo para abrir"), null, atajos));

        var lenguas = Desplegable();

        foreach (var nombre in Textos.Nombres.Values) lenguas.Items.Add(nombre);

        lenguas.SelectedItem =
            Textos.Nombres.TryGetValue(actual.Idioma, out var comoSeLlama)
                ? comoSeLlama
                : Textos.Nombres[Textos.IdiomaDef];

        lenguas.SelectionChanged += (_, _) =>
        {
            foreach (var (codigo, nombre) in Textos.Nombres)
            {
                if (nombre == lenguas.SelectedItem as string)
                {
                    elegido = elegido with { Idioma = codigo };
                    return;
                }
            }
        };

        cuerpo.Children.Add(Ajuste(Textos.T("Idioma"), null, lenguas));

        // El interruptor del aviso de versiones, visible desde el primer
        // dia que existe el aviso. Un programa que llama a casa sin que
        // se pueda decir que no es un programa que no respeta a quien lo
        // usa, y el detalle dice a donde llama.
        var novedades = new ToggleSwitch
        {
            IsOn = actual.AvisarNovedades,
            OnContent = null,
            OffContent = null,
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Center,
        };

        novedades.Toggled += (_, _) =>
            elegido = elegido with { AvisarNovedades = novedades.IsOn };

        cuerpo.Children.Add(Ajuste(
            Textos.T("Avisar de versiones nuevas"),
            Textos.T("Comprueba una vez al día en GitHub"),
            novedades));

        var cancelar = Boton(Textos.T("Cancelar"), "normal");
        var aplicar = Boton(Textos.T("Aplicar"), "acento", 94);
        cuerpo.Children.Add(Pie(cancelar, aplicar));

        // Hidden y no Auto: con Auto la barra se queda puesta mientras
        // el contenido no quepa, que es siempre en este dialogo. Medido:
        // seguia ahi 5,5 s despues de abrir, sin tocar nada. Probado
        // tambien con ScrollView, el control nuevo, y es peor: ademas de
        // quedarse, su barra ocupa ancho real y estrechaba el contenido.
        //
        // Con Hidden **el desplazamiento se conserva** —rueda, teclado y
        // tactil siguen funcionando, lo dice la tabla de visibilidad de
        // la documentacion— y lo unico que desaparece es la barra.
        //
        // El alto se ata al del panel y no a un numero fijo: el dialogo
        // vive dentro de la ventana y no puede ser mas alto que ella.
        var dialogo = Caja(new ScrollViewer
        {
            Content = cuerpo,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        });

        Preferencias? salida = null;

        cancelar.Click += (_, _) => dialogo.Hide();
        aplicar.Click += (_, _) => { salida = elegido; dialogo.Hide(); };

        await dialogo.ShowAsync();
        return salida;
    }
}
