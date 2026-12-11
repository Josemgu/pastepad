using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Pastepad.Nucleo;
using Windows.System;

namespace Pastepad.App;

/// <summary>
/// Los dialogos: crear y editar textos, carpetas, Apariencia, campos y
/// confirmaciones. Desde la 4.18.0 cada uno es una pantalla del panel
/// —ver <see cref="Capa"/>— y no un cuadro flotante encima.
/// </summary>
public static partial class Dialogos
{
    /// <summary>
    /// La pantalla de cualquiera de los dialogos: ocupa el panel entero,
    /// debajo de la cabecera, y se estira con el. Ver <see cref="Capa"/>,
    /// que explica por que ya no es un ContentDialog.
    /// </summary>
    static Capa Caja(UIElement contenido) => new(contenido);

    static TextBlock Titulo(string texto) => new()
    {
        Text = texto,
        FontSize = Estilo.TTitulo,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Foreground = Estilo.Pincel(Estilo.Actual.Texto),
        Margin = new Thickness(0, 0, 0, Estilo.E4),
    };

    static TextBlock Etiqueta(string texto) => new()
    {
        Text = texto,
        FontSize = Estilo.TMini,
        Foreground = Estilo.Pincel(Estilo.Actual.Medio),
        Margin = new Thickness(0, 0, 0, Estilo.E1),
    };

    static TextBlock Nota(string texto) => new()
    {
        Text = texto,
        FontSize = Estilo.TMini,
        Foreground = Estilo.Pincel(Estilo.Actual.Tenue),
        TextWrapping = TextWrapping.Wrap,
    };

    /// <summary>
    /// Un campo de texto con el aspecto de la paleta. Alto explicito:
    /// el minimo que WinUI le pone a un TextBox de una linea es 32 y las
    /// maquetas piden 36 en el de carpeta y 32 en los de campos.
    ///
    /// **El texto se pone al final, y no dentro del inicializador.** Un
    /// TextBox con AcceptsReturn en false se queda con la primera linea
    /// de lo que se le asigne, y en el inicializador Text se asignaba
    /// antes que AcceptsReturn: abrir un guardado de cien lineas en el
    /// editor cargaba una. Medido: 7990 caracteres entraban como 77, y
    /// pulsar Guardar escribia esos 77 encima de los 7990.
    /// </summary>
    static TextBox Campo(string valor = "", int lineas = 1, double alto = 36)
    {
        bool una = lineas <= 1;

        var caja = new TextBox
        {
            AcceptsReturn = !una,
            TextWrapping = una ? TextWrapping.NoWrap : TextWrapping.Wrap,
            FontSize = Estilo.TCuerpo,
            Foreground = Estilo.Pincel(Estilo.Actual.Texto),
            Background = Estilo.Pincel(Estilo.Actual.Tarjeta),
            BorderBrush = Estilo.Pincel(Estilo.Actual.Borde),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Estilo.RControl),
            Padding = new Thickness(14, una ? 0 : 10, 12, 0),
            MinHeight = 0,
            Height = una ? alto : double.NaN,
            VerticalContentAlignment = una
                ? VerticalAlignment.Center
                : VerticalAlignment.Top,
        };

        // El subrayado de foco lo pinta la plantilla del TextBox con el
        // acento de **Windows**, no con el nuestro. Medido sobre la
        // captura del editor de carpeta: 491 px de #F38064 —el naranja
        // del sistema— debajo de la caja, en una aplicacion cuyo acento
        // era el menta #2DD4A7. El buscador del panel ya se enmarca en el
        // nuestro; los campos de los dialogos no.
        caja.Resources["TextControlBorderBrushFocused"] =
            Estilo.Pincel(Estilo.ColorAcento.Color);

        if (!una)
        {
            caja.MinHeight = alto;

            // La caja de varias lineas se desplaza por dentro. Sin esto
            // crecia con el texto hasta salirse de la ventana: se veia
            // el principio del texto y nada mas, y el resto no habia
            // manera de alcanzarlo.
            ScrollViewer.SetVerticalScrollBarVisibility(caja, ScrollBarVisibility.Auto);
        }

        // Ahora si: con AcceptsReturn ya puesto, el texto entra entero.
        caja.Text = valor;

        return caja;
    }

    /// <summary>
    /// La caja de texto con formato, del color del panel y con una linea
    /// fina alrededor.
    ///
    /// Hasta la 4.17.0 era papel blanco en todos los temas, porque los
    /// colores de un guardado son absolutos —el de fabrica es negro— y
    /// sobre fondo oscuro no se leian. El usuario lo veia como un recuadro
    /// blanco dentro del panel. Ahora el negro de fabrica se enseña con el
    /// color del texto del tema y se guarda otra vez como negro: ver
    /// <see cref="Formato"/>, la tinta de pantalla.
    /// </summary>
    static RichEditBox CajaRica()
    {
        var fondo = Estilo.Pincel(Estilo.Actual.Fondo);

        var caja = new RichEditBox
        {
            // Sin FontSize. Medido: con FontSize=13 el documento arrancaba
            // en 10, porque el tamaño del control va en pixeles y el del
            // documento en puntos —13 px son 9,75 pt— y el segundo se
            // quedaba con el primero. Quien manda es el formato de
            // caracter por defecto, que es Calibri 11 pt, que es lo que
            // luego viaja a Outlook.
            FontFamily = new FontFamily(Config.FuenteDef),
            Background = fondo,
            BorderBrush = Estilo.Pincel(Estilo.Actual.Borde),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Estilo.RControl),
            Padding = new Thickness(10, 8, 10, 8),

            // El minimo para que se pueda escribir algo con el panel en su
            // alto minimo. Por encima, la caja se queda con todo el alto
            // que sobra: crece al estirar el panel.
            MinHeight = 100,
            IsSpellCheckEnabled = false,
            TextWrapping = TextWrapping.Wrap,
            RequestedTheme = Estilo.TemaPedido,
        };

        // La plantilla trae sus propios fondos por estado y cambiaba el
        // color de la caja al pasar el raton por encima.
        foreach (var clave in (string[])[
            "TextControlBackground",
            "TextControlBackgroundPointerOver",
            "TextControlBackgroundFocused"])
        {
            caja.Resources[clave] = fondo;
        }

        caja.Resources["TextControlBorderBrushFocused"] =
            Estilo.Pincel(Estilo.ColorAcento.Color);

        ScrollViewer.SetVerticalScrollBarVisibility(caja, ScrollBarVisibility.Auto);

        return caja;
    }

    /// <summary>
    /// La barra de un guardado: negrita, cursiva, subrayado, viñetas,
    /// numeracion y quitar el formato. La misma que la de los apuntes.
    /// Desde la 4.18.0 sin fuente, tamaño, color ni sangria: el usuario la
    /// queria mas simple.
    /// </summary>
    static StackPanel BarraSimple(RichEditBox caja)
    {
        var barra = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(0, 0, 0, Estilo.E1),
        };

        Formato.LlenarBarra(barra, caja);
        return barra;
    }

    static Button Boton(string texto, string estilo, double ancho = 90)
    {
        var b = new Button
        {
            Content = texto,
            Height = 32,
            MinHeight = 32,
            MinWidth = 0,
            Width = ancho,
            CornerRadius = new CornerRadius(Estilo.RControl),
            BorderThickness = new Thickness(0),
            FontSize = Estilo.TMenor,
            Padding = new Thickness(Estilo.E4, 0, Estilo.E4, 0),
        };

        switch (estilo)
        {
            case "acento":
                b.Background = Estilo.Pincel(Estilo.ColorAcento.Color);
                b.Foreground = Estilo.Pincel(Estilo.ColorAcento.Sobre);
                b.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                break;

            case "peligro":
                b.Background = Estilo.Pincel(Estilo.Peligro);
                b.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
                b.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                break;

            default:
                b.Background = Estilo.Pincel(Estilo.Actual.Tarjeta);
                b.Foreground = Estilo.Pincel(Estilo.Actual.Texto);

                // En las paletas claras la tarjeta y el fondo elevado del
                // dialogo son el mismo blanco —"#FFFFFF" los dos en la
                // paleta Clara—, asi que Cancelar se quedaba sin
                // superficie y se leia como texto suelto al lado de un
                // Guardar relleno. El borde es lo que ya usan las
                // tarjetas de ajustes y las filas por este mismo motivo.
                b.BorderBrush = Estilo.Pincel(Estilo.Actual.Borde);
                b.BorderThickness = new Thickness(Estilo.EsClaro ? 1 : 0);
                break;
        }

        return b;
    }

    /// <summary>Cancelar a la izquierda, la accion a la derecha.</summary>
    static Grid Pie(Button cancelar, Button aceptar)
    {
        var pie = new Grid { Margin = new Thickness(0, Estilo.E4 + Estilo.E2, 0, 0) };
        pie.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pie.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pie.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(cancelar, 0);
        Grid.SetColumn(aceptar, 2);

        pie.Children.Add(cancelar);
        pie.Children.Add(aceptar);
        return pie;
    }

    /// <summary>
    /// Los mismos margenes que la lista del panel: la pantalla se lee
    /// como parte del programa y no como algo puesto encima.
    /// </summary>
    static readonly Thickness Margenes = new(14, 12, 14, 14);

    static StackPanel Cuerpo() => new()
    {
        Spacing = 0,
        Padding = Margenes,
    };

    /// <summary>
    /// El cuerpo de los dialogos que llevan algo grande dentro —una caja
    /// de texto, una lista de carpetas—. Va en rejilla y no apilado a
    /// proposito.
    ///
    /// **Apilado, el pie se iba de la ventana.** La caja crecia con el
    /// contenido y empujaba hacia abajo todo lo que venia detras: pegar
    /// treinta lineas dejaba Cancelar y Agregar fuera de la pantalla, y
    /// sin ningun sitio por donde desplazarse hasta ellos —estos
    /// dialogos no llevaban ScrollViewer—. La unica salida era borrar
    /// texto o pulsar Escape y perder lo pegado. Medido con 60 lineas:
    /// la caja ocupaba 447 px de los 567 del panel y los dos botones no
    /// llegaban a dibujarse.
    ///
    /// Aqui lo de arriba y lo de abajo ocupan lo suyo y el hueco que
    /// sobra es del elemento del medio, que se desplaza por dentro. El
    /// pie no se mueve nunca, tenga el texto una linea o cien.
    /// </summary>
    static Grid CuerpoConHueco(
        IReadOnlyList<UIElement> arriba,
        FrameworkElement medio,
        IReadOnlyList<UIElement> abajo)
    {
        var rejilla = new Grid { Padding = Margenes };

        void Poner(UIElement hijo, GridLength suyo)
        {
            rejilla.RowDefinitions.Add(new RowDefinition { Height = suyo });
            Grid.SetRow((FrameworkElement)hijo, rejilla.RowDefinitions.Count - 1);
            rejilla.Children.Add(hijo);
        }

        foreach (var hijo in arriba) Poner(hijo, GridLength.Auto);

        // El minimo del elemento se respeta —una caja de una linea no
        // sirve para pegar— pero la fila de estrella lo recorta cuando
        // no cabe. Medido con el panel en su alto minimo, 340: la caja
        // se queda en lo que sobra y el pie sigue dibujandose.
        medio.VerticalAlignment = VerticalAlignment.Stretch;
        Poner(medio, new GridLength(1, GridUnitType.Star));

        foreach (var hijo in abajo) Poner(hijo, GridLength.Auto);

        return rejilla;
    }

    // ------------------------------------------------------ una linea

    /// <summary>
    /// El dialogo de la maqueta 05: titulo, etiqueta, un campo, y
    /// Cancelar / Aceptar. Devuelve null si se cancelo.
    /// </summary>
    public static async Task<string?> UnaLinea(
        XamlRoot raiz, string titulo, string etiqueta, string valor = "")
    {
        var campo = Campo(valor);
        campo.SelectAll();

        var cuerpo = Cuerpo();
        cuerpo.Children.Add(Titulo(titulo));
        cuerpo.Children.Add(Etiqueta(etiqueta));
        cuerpo.Children.Add(campo);

        var cancelar = Boton(Textos.T("Cancelar"), "normal");
        var aceptar = Boton(Textos.T("Aceptar"), "acento");
        cuerpo.Children.Add(Pie(cancelar, aceptar));

        var dialogo = Caja(cuerpo);

        string? salida = null;

        cancelar.Click += (_, _) => dialogo.Hide();
        aceptar.Click += (_, _) => { salida = campo.Text.Trim(); dialogo.Hide(); };

        // Enter acepta: escribir el nombre y pulsar Enter es el gesto
        // natural en un dialogo de una sola linea.
        campo.KeyDown += (_, a) =>
        {
            if (a.Key != VirtualKey.Enter) return;
            a.Handled = true;
            salida = campo.Text.Trim();
            dialogo.Hide();
        };

        dialogo.Opened += (_, _) => campo.Focus(FocusState.Programmatic);

        await dialogo.ShowAsync();

        return string.IsNullOrEmpty(salida) ? null : salida;
    }

    // ------------------------------------------------------- confirmar

    /// <summary>La maqueta 09: aviso, Cancelar y Si, borrar en rojo.</summary>
    public static async Task<bool> Confirmar(XamlRoot raiz, string mensaje)
    {
        var cuerpo = Cuerpo();
        cuerpo.Children.Add(Titulo(Textos.T("Confirmar")));
        cuerpo.Children.Add(new TextBlock
        {
            Text = mensaje,
            FontSize = Estilo.TMenor,
            Foreground = Estilo.Pincel(Estilo.Actual.Texto),
            TextWrapping = TextWrapping.Wrap,
        });

        var cancelar = Boton(Textos.T("Cancelar"), "normal");
        var borrar = Boton(Textos.T("Sí, borrar"), "peligro", 100);
        cuerpo.Children.Add(Pie(cancelar, borrar));

        var dialogo = Caja(cuerpo);

        bool si = false;

        cancelar.Click += (_, _) => dialogo.Hide();
        borrar.Click += (_, _) => { si = true; dialogo.Hide(); };

        await dialogo.ShowAsync();
        return si;
    }
}
