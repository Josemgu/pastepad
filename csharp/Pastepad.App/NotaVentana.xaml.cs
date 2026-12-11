using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Pastepad.App.Sistema;
using Pastepad.Nucleo;
using WinRT.Interop;

namespace Pastepad.App;

/// <summary>
/// Una nota en su propia ventana, como las Notas rapidas de Windows: se
/// mueve, cambia de tamaño y se queda en el escritorio aunque el panel se
/// esconda.
///
/// Sustituye a la pizarra que habia dentro del panel hasta la 4.15.0. El
/// usuario pidio notas que se comporten «como un programa mas de
/// Windows», y una nota que desaparece en cuanto haces clic en otra
/// ventana —porque el panel se esconde al perder el foco— no lo hace.
///
/// Una ventana por nota y nunca dos: las lleva <see cref="App"/>.
/// </summary>
public sealed partial class NotaVentana : Window
{
    public Nota Nota { get; }

    /// <summary>
    /// Lo que se espera desde la ultima tecla antes de guardar.
    ///
    /// La pizarra guardaba en CADA tecla, reescribiendo notas.json entero:
    /// en un equipo con antivirus, cada escritura se escanea, y escribir
    /// una frase eran decenas de archivos escaneados. Aqui se guarda al
    /// parar de escribir y al cerrar, que es cuando importa.
    /// </summary>
    static readonly TimeSpan Espera = TimeSpan.FromMilliseconds(800);

    readonly DispatcherQueueTimer _espera;
    readonly nint _hwnd;

    /// <summary>Rellenando las cajas: lo que cambie ahora no es del usuario.</summary>
    bool _cargando;

    bool _sucio;

    /// <summary>
    /// Ya se guardo y se solto. Close() y el evento Closed pueden llegar
    /// los dos: guardar dos veces una nota recien borrada la haria
    /// reaparecer.
    /// </summary>
    bool _terminada;

    public NotaVentana(Nota nota)
    {
        InitializeComponent();

        Nota = nota;
        _hwnd = WindowNative.GetWindowHandle(this);

        var presentador = OverlappedPresenter.Create();

        // Con borde y sin barra de titulo: la cabecera de color es la
        // barra, como en las Notas rapidas. Mismo motivo que en el panel:
        // con (false, false) Windows dejaba una banda de 9 px arriba.
        presentador.SetBorderAndTitleBar(true, false);
        presentador.IsResizable = true;
        presentador.IsMaximizable = false;
        presentador.IsMinimizable = true;

        AppWindow.SetPresenter(presentador);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(ZonaArrastre);

        EsquinasVentana.Redondear(_hwnd);

        // A diferencia del panel, una nota SI sale en la barra de tareas y
        // en Alt+Tab: es un sitio al que se vuelve, no algo que se invoca.
        AppWindow.IsShownInSwitchers = true;

        string icono = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(icono)) AppWindow.SetIcon(icono);

        _espera = DispatcherQueue.CreateTimer();
        _espera.Interval = Espera;
        _espera.IsRepeating = false;
        _espera.Tick += (_, _) => Guardar();

        Rotular(BotonNueva, Textos.T("Apunte nuevo"));
        Rotular(BotonMas, Textos.T("Más opciones"));
        Rotular(BotonCerrar, Textos.T("Cerrar"));

        Nombre.PlaceholderText = Textos.T("Ponle un nombre");

        ArmarBarra();
        ArmarMenu();
        Pintar();
        Cargar();

        Closed += AlCerrar;
    }

    Almacen Almacen => App.Actual.Almacen;

    static void Rotular(UIElement control, string texto)
    {
        ToolTipService.SetToolTip(control, texto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(control, texto);
    }

    // --------------------------------------------------------- abrir

    void Cargar()
    {
        _cargando = true;

        Nombre.Text = Nota.Titulo;
        Formato.Cargar(Texto, Nota.Runs);

        _cargando = false;

        Titular();
    }

    /// <summary>
    /// Lo que se lee en la barra de tareas y en Alt+Tab: el nombre de la
    /// nota o su primera linea, para distinguirlas cuando hay varias.
    /// </summary>
    void Titular()
    {
        string nombre = Modelo.NombreDe(Nota);
        AppWindow.Title = nombre.Length > 0 ? nombre : "pastepad";
    }

    /// <summary>
    /// La coloca donde estaba si eso sigue cayendo en algun monitor; si
    /// no —primera vez, o el monitor ya no esta—, junto al puntero.
    /// </summary>
    public void Colocar(NotaVentana? cerca)
    {
        double escala = Nativo.GetDpiForWindow(_hwnd) / 96.0;
        if (escala <= 0) escala = 1;

        if (Nota.Ventana is { Ancho: > 0, Alto: > 0 } g)
        {
            var guardado = new Windows.Graphics.RectInt32(g.X, g.Y, g.Ancho, g.Alto);

            // Un monitor que se desconecto deja la nota fuera de la vista
            // para siempre si se le hace caso a ciegas.
            if (DisplayArea.GetFromRect(guardado, DisplayAreaFallback.None) is not null)
            {
                AppWindow.MoveAndResize(guardado);
                return;
            }
        }

        int ancho = (int)Math.Round(320 * escala);
        int alto = (int)Math.Round(320 * escala);

        if (cerca is not null)
        {
            // Una nota nueva desde otra nota sale un poco desplazada, como
            // en las Notas rapidas: encima exacta parece que no paso nada.
            var p = cerca.AppWindow.Position;
            int paso = (int)Math.Round(32 * escala);

            AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
                p.X + paso, p.Y + paso, ancho, alto));
            return;
        }

        var (x, y) = Pantalla.JuntoAlPuntero(ancho, alto);
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, ancho, alto));
    }

    /// <summary>
    /// Al frente y con el cursor al final de lo escrito, listo para seguir.
    /// </summary>
    public void Traer()
    {
        Activate();
        Foco.TraerAlFrente(_hwnd);

        Texto.Focus(FocusState.Programmatic);

        var doc = Texto.Document;
        doc.GetText(Microsoft.UI.Text.TextGetOptions.None, out string todo);
        doc.Selection.SetRange(todo.Length, todo.Length);
    }

    // ------------------------------------------------------- guardar

    void Nombre_Cambio(object remitente, TextChangedEventArgs args) => Cambio();

    void Texto_Cambio(object remitente, RoutedEventArgs args) => Cambio();

    void Cambio()
    {
        if (_cargando || _terminada) return;

        _sucio = true;

        // Se reinicia en cada tecla: guarda cuando se deja de escribir.
        _espera.Stop();
        _espera.Start();
    }

    /// <summary>
    /// Escribe lo pendiente, si lo hay. Una nota que ya no esta en el
    /// almacen —se borro desde el panel— no se escribe: hacerlo la
    /// devolveria al archivo.
    /// </summary>
    void Guardar()
    {
        _espera.Stop();

        if (!_sucio) return;
        _sucio = false;

        if (!Almacen.CambiarNota(
                Nota, Formato.Leer(Texto), Modelo.Sello(DateTimeOffset.Now), Nombre.Text))
        {
            return;
        }

        Titular();
        App.Actual.RefrescarLista();
    }

    /// <summary>Vacia del todo: sin nombre y sin texto.</summary>
    bool EstaVacia() =>
        Nombre.Text.Trim().Length == 0
        && Formato.TextoPlano(Texto).Trim().Length == 0;

    Geometria Donde(bool abierta) => new()
    {
        X = AppWindow.Position.X,
        Y = AppWindow.Position.Y,
        Ancho = AppWindow.Size.Width,
        Alto = AppWindow.Size.Height,
        Abierta = abierta,
    };

    /// <summary>
    /// Guarda lo escrito y donde esta, sin cerrarla. Lo pide Windows al
    /// apagarse, que puede no dar ocasion a nada mas: se apunta como
    /// abierta para que vuelva a salir al arrancar.
    /// </summary>
    public void Volcar()
    {
        if (_terminada) return;

        Guardar();

        if (!EstaVacia()) Almacen.GuardarVentana(Nota, Donde(abierta: true));
    }

    /// <summary>
    /// Cerrar desde fuera. Si es porque pastepad se cierra, la nota se
    /// apunta como abierta y vuelve al arrancar, como las Notas rapidas.
    /// </summary>
    public void Cerrar(bool porSalida)
    {
        Terminar(abierta: porSalida);
        Close();
    }

    /// <summary>
    /// Cerrar sin guardar nada: la nota se borro desde el panel.
    /// </summary>
    public void Descartar()
    {
        _terminada = true;
        _espera.Stop();
        Close();
    }

    void AlCerrar(object remitente, WindowEventArgs args) => Terminar(abierta: false);

    void Terminar(bool abierta)
    {
        if (_terminada) return;

        Guardar();
        _terminada = true;

        // Una nota que se cierra sin nada dentro se borra, como en las
        // Notas rapidas: abrir una nueva y no escribir no deja basura.
        if (EstaVacia())
        {
            Almacen.BorrarNota(Nota);
            App.Actual.RefrescarLista();
        }
        else
        {
            Almacen.GuardarVentana(Nota, Donde(abierta));
        }

        App.Actual.OlvidarNota(this);
    }

    // ------------------------------------------------------ cabecera

    void Nueva_Click(object remitente, RoutedEventArgs args) =>
        App.Actual.NuevaNota(this);

    void Cerrar_Click(object remitente, RoutedEventArgs args) => Cerrar(porSalida: false);

    /// <summary>
    /// Los colores y borrar. Como en las Notas rapidas, el color se elige
    /// desde la propia nota.
    /// </summary>
    void ArmarMenu()
    {
        MenuNota.Items.Clear();

        foreach (var color in ColoresNota.Todos)
        {
            var item = new MenuFlyoutItem
            {
                Text = Estilo.NombreColorNota(color),
                Icon = new FontIcon
                {
                    Glyph = "", // CircleFill
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    Foreground = Estilo.Pincel(Estilo.ColorNota(color).Cabecera),
                },
            };

            string cual = color;
            item.Click += (_, _) =>
            {
                Almacen.CambiarColor(Nota, cual);
                Pintar();
                App.Actual.RefrescarLista();
            };

            MenuNota.Items.Add(item);
        }

        MenuNota.Items.Add(new MenuFlyoutSeparator());

        var borrar = new MenuFlyoutItem
        {
            Text = Textos.T("Borrar"),
            Foreground = Estilo.Pincel(Estilo.Rojo),
        };

        borrar.Click += async (_, _) => await Borrar();
        MenuNota.Items.Add(borrar);
    }

    async Task Borrar()
    {
        // Sin preguntar cuando no hay nada que perder.
        if (!EstaVacia()
            && !await Dialogos.Confirmar(
                Raiz.XamlRoot,
                Textos.T("¿Borrar este apunte? Esto no se puede deshacer.")))
        {
            return;
        }

        _terminada = true;
        _espera.Stop();

        Almacen.BorrarNota(Nota);
        App.Actual.OlvidarNota(this);
        App.Actual.RefrescarLista();

        Close();
    }

    void Pintar()
    {
        var (cabecera, cuerpo) = Estilo.ColorNota(ColoresNota.De(Nota));

        Cabecera.Background = Estilo.Pincel(cabecera);
        Raiz.Background = Estilo.Pincel(cuerpo);
    }

    // ------------------------------------------------ barra de formato

    /// <summary>
    /// Negrita, cursiva, subrayado, viñetas, numeracion y quitar formato.
    /// Botones sin caja, como los de las Notas rapidas: sobre el color de
    /// la nota, una caja por boton era una fila de parches.
    /// </summary>
    void ArmarBarra()
    {
        Barra.Children.Add(BotonFormato(Textos.T("Negrita"), Letra("N", negrita: true),
            () => Formato.Negrita(Texto)));
        Barra.Children.Add(BotonFormato(Textos.T("Cursiva"), Letra("K", cursiva: true),
            () => Formato.Cursiva(Texto)));
        Barra.Children.Add(BotonFormato(Textos.T("Subrayado"), Letra("S", subrayado: true),
            () => Formato.Subrayado(Texto)));
        Barra.Children.Add(BotonFormato(Textos.T("Viñetas"), Letra("•", tam: 16),
            () => Formato.Vinetas(Texto)));
        Barra.Children.Add(BotonFormato(Textos.T("Numeración"), Letra("1.", tam: 12),
            () => Formato.Numeros(Texto)));
        Barra.Children.Add(BotonFormato(Textos.T("Quitar el formato"), new FontIcon
        {
            Glyph = Estilo.Iconos.Escoba,
            FontFamily = new FontFamily("Segoe Fluent Icons"),
            FontSize = 13,
        }, () => Formato.Limpiar(Texto)));
    }

    static TextBlock Letra(string texto, bool negrita = false, bool cursiva = false,
                           bool subrayado = false, int tam = 13)
    {
        var letra = new TextBlock
        {
            Text = texto,
            FontSize = tam,
            FontWeight = negrita
                ? Microsoft.UI.Text.FontWeights.Bold
                : Microsoft.UI.Text.FontWeights.Normal,
            FontStyle = cursiva ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        if (subrayado) letra.TextDecorations = Windows.UI.Text.TextDecorations.Underline;

        return letra;
    }

    Button BotonFormato(string rotulo, UIElement dentro, Action accion)
    {
        var b = new Button
        {
            Content = dentro,
            Style = (Style)Application.Current.Resources["PpIconoCabecera"],
        };

        Rotular(b, rotulo);

        b.Click += (_, _) =>
        {
            accion();

            // El formato se aplica a la seleccion; devolverle el foco a la
            // caja deja seguir escribiendo sin tener que hacer clic.
            Texto.Focus(FocusState.Programmatic);
        };

        return b;
    }
}
