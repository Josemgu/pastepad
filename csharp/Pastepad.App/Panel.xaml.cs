using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Pastepad.App.Sistema;
using Pastepad.Nucleo;
using Windows.System;
using WinRT.Interop;

namespace Pastepad.App;

/// <summary>
/// El panel. Sin marco, siempre encima y fuera de Alt+Tab, como el
/// Win+V al que sustituye.
///
/// No se cierra nunca: se esconde. Cerrarlo mataria el proceso y con el
/// el atajo global.
/// </summary>
public sealed partial class Panel : Window
{
    const string Reciente = "reciente";
    const string Guardados = "guardados";

    /// <summary>
    /// El bloc. Es la unica pestaña donde nada se pega: se escribe, se
    /// lee y se borra.
    /// </summary>
    const string Notas = "notas";

    /// <summary>
    /// Lo que enseña la lista. Una lista nueva en cada refresco, que se le
    /// entrega entera: hasta la 4.17.0 era una ObservableCollection que se
    /// vaciaba y se llenaba tarjeta a tarjeta, y la lista se recolocaba
    /// con cada una —ochenta veces por refresco, y un refresco por cada
    /// tecla del buscador—.
    /// </summary>
    List<ItemLista> _items = [];

    /// <summary>Solo las tarjetas, sin cabeceras: es lo pegable.</summary>
    readonly List<Fila> _filas = [];

    /// <summary>
    /// Lo marcado en seleccion multiple. Por referencia y no por
    /// contenido: dos entradas con el mismo texto son dos entradas.
    /// </summary>
    readonly HashSet<Elemento> _marcados =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Que grupos de Guardados estan abiertos. Se siembra del almacen al
    /// arrancar y se guarda al plegar: el usuario pidio verlos "en una
    /// lista desplegable, no extendida", y una preferencia que se pierde
    /// al cerrar el panel no es una preferencia.
    /// </summary>
    readonly Dictionary<string, bool> _grupos = [];

    readonly nint _hwnd;
    readonly OverlappedPresenter _presentador;

    string _pestana = Reciente;

    /// <summary>
    /// El apunte abierto en la pizarra, o null si se ve la lista.
    /// Sobrevive a esconder el panel a proposito: es lo que hace que
    /// llamar a pastepad con el atajo devuelva la nota donde se dejo, con
    /// lo escrito dentro y el cursor en su sitio.
    /// </summary>
    Nota? _pizarra;

    /// <summary>
    /// Hay algo escrito en la pizarra que todavia no esta en disco.
    /// </summary>
    bool _pizarraSucia;

    /// <summary>
    /// Guarda la pizarra cuando se deja de escribir.
    ///
    /// Hasta la 4.15.0 se guardaba en CADA tecla, reescribiendo notas.json
    /// entero: en un equipo de empresa el antivirus escanea cada escritura,
    /// y escribir una frase eran decenas de archivos escaneados. Ahora se
    /// guarda al parar, al volver a la lista, al esconder el panel y al
    /// cerrar pastepad.
    /// </summary>
    readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _esperaPizarra;

    /// <summary>Rehace la lista cuando se deja de escribir en el buscador.</summary>
    readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _esperaBusqueda;

    /// <summary>null es "todas las carpetas".</summary>
    string? _carpeta;

    /// <summary>
    /// El menu del clic derecho sobre el desplegable de carpetas. Es otro
    /// objeto que el del clic izquierdo porque un MenuFlyout no puede
    /// estar colgado de dos propiedades a la vez.
    /// </summary>
    MenuFlyout? _menuDerecho;

    bool _marcando;
    bool _compacta;

    public bool EstaVisible { get; private set; }

    public Panel()
    {
        InitializeComponent();

        _hwnd = WindowNative.GetWindowHandle(this);

        _presentador = OverlappedPresenter.Create();
        // Con borde y sin barra de titulo. Medido: con (false, false) la
        // ventana conservaba una banda no-cliente de 9 px arriba que
        // pintaba el sistema —la franja clara que se veia cruzando el
        // panel— y el area cliente quedaba 9 px mas corta que el marco.
        // Con (true, false) el contenido llega de borde a borde y las
        // esquinas redondeadas y la sombra las pone Windows.
        _presentador.SetBorderAndTitleBar(true, false);
        _presentador.IsAlwaysOnTop = true;
        _presentador.IsResizable = true;
        _presentador.IsMinimizable = false;
        _presentador.IsMaximizable = false;

        AppWindow.SetPresenter(_presentador);

        PonerTopes();

        // Sin esto WinUI reserva arriba la banda de la barra de titulo y
        // la pinta el sistema: se veia una franja clara cruzando el
        // panel de lado a lado. Con el contenido extendido, la ventana
        // es una sola superficie de borde a borde.
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(ZonaArrastre);

        // El redondeo se pide una sola vez y solo aqui: el panel no
        // dibuja esquinas propias. Dos redondeos distintos dejaban a la
        // vista la franja entre uno y otro.
        EsquinasVentana.Redondear(_hwnd);
        EsquinasVentana.SinTransiciones(_hwnd);

        // Un gestor de portapapeles no es una aplicacion que se visite:
        // se invoca. No pinta nada en Alt+Tab ni en la barra de tareas.
        AppWindow.IsShownInSwitchers = false;

        AppWindow.Hide();

        Lista.ItemsSource = _items;

        Capa.Anfitrion = CapaDialogo;

        _esperaBusqueda = DispatcherQueue.CreateTimer();
        _esperaBusqueda.Interval = TimeSpan.FromMilliseconds(150);
        _esperaBusqueda.IsRepeating = false;
        _esperaBusqueda.Tick += (_, _) => Refrescar();

        _esperaPizarra = DispatcherQueue.CreateTimer();
        _esperaPizarra.Interval = TimeSpan.FromMilliseconds(800);
        _esperaPizarra.IsRepeating = false;
        _esperaPizarra.Tick += (_, _) => GuardarPizarra();

        Formato.LlenarBarra(PizarraBarra, PizarraTexto);

        AplicarEstilo();
        PintarPestanas();
        PintarAcciones();

        // Lo que pintamos desde codigo —todo lo que lleva acento— no lo
        // reevalua nadie al cambiar Windows de claro a oscuro. Los
        // pinceles de la paleta si: van con ThemeResource.
        Marco.ActualThemeChanged += AlCambiarElTema;

        // Perder el foco lo cierra, como hace el propio Win+V.
        Activated += AlActivarse;

        AppWindow.Changed += AlCambiarLaVentana;
    }

    void AlCambiarElTema(FrameworkElement remitente, object args)
    {
        Estilo.Sincronizar(Marco.ActualTheme);
        Repintar();
    }

    Almacen Almacen => App.Actual.Almacen;

    /// <summary>El modo de carpetas: "menu" o "fichas".</summary>
    string ModoCarpetas => Almacen.Pref("carpetas", "menu") ?? "menu";

    // ---------------------------------------------------------- estilo

    /// <summary>
    /// Relee acento y fondo de las preferencias.
    ///
    /// Solo decide que pedirle a WinUI: con "auto" pide
    /// <see cref="ElementTheme.Default"/>, que es seguir a Windows, y a
    /// partir de ahi el cambio de tema en caliente lo hace el framework
    /// con los ThemeDictionaries. Aqui no se sondea el registro ni se
    /// fuerza un tema.
    /// </summary>
    public void AplicarEstilo()
    {
        Estilo.Aplicar(
            Almacen.Pref("acento", Estilo.AcentoDef),
            Almacen.Pref("tema", Estilo.TemaDef));

        Marco.RequestedTheme = Estilo.TemaPedido;

        Estilo.Sincronizar(Marco.ActualTheme);
        Repintar();
    }

    /// <summary>
    /// Repinta lo que se pinta desde codigo. Los pinceles de la paleta
    /// van con ThemeResource y se actualizan solos; el acento y todo lo
    /// que se construye a mano —pestanas, carpetas, pie, filas— no.
    /// </summary>
    void Repintar()
    {
        // Un color liso, sin material detras. Hasta la 4.15.0 aqui iba
        // Mica, y el usuario pidio el panel «mas ligero, con menos efectos
        // visuales»: un fondo translucido que se recalcula con lo que hay
        // detras es justo eso.
        Marco.Background = Estilo.Pincel(Estilo.Actual.Fondo);

        string atajo = Almacen.Pref("atajo", Config.AtajoDef) ?? Config.AtajoDef;

        PintarTeclas(Config.Legible(atajo));

        Traducir();

        PintarPausa();
        PintarPestanas();
        PintarCarpetas();
        PintarAcciones();

        // Las filas leen la paleta al construir sus pinceles, asi que
        // hay que decirles que vuelvan a mirarla.
        foreach (var f in _filas) f.Refrescar();

        // La banda de la novedad tambien va en acento: si no se repinta,
        // se queda con el color de antes al cambiarlo en Apariencia.
        PintarNovedad();
    }

    /// <summary>
    /// Los textos que el XAML declara sueltos. Van por codigo porque el
    /// idioma se elige en caliente y un literal en el marcado no se
    /// vuelve a leer.
    /// </summary>
    void Traducir()
    {
        Buscador.PlaceholderText = Textos.T("Buscar en todo");
        AvisoPausa.Text = "● " + Textos.T("En pausa");

        // Las pestañas son solo iconos: el nombre va en el globo y en lo
        // que lee el lector de pantalla.
        Rotular(TabReciente, Textos.T("Reciente") + " (Ctrl+1)");
        Rotular(TabGuardados, Textos.T("Guardados") + " (Ctrl+2)");
        Rotular(TabNotas, Textos.T("Notas") + " (Ctrl+3)");

        Rotular(BotonApariencia, Textos.T("Apariencia"));
        Rotular(BotonCerrar, Textos.T("Cerrar"));
    }

    /// <summary>
    /// El rotulo de un boton que solo lleva icono: el globo de ayuda y el
    /// nombre que lee un lector de pantalla, sacados del mismo texto.
    ///
    /// Van juntos a proposito. Con un glifo como unico contenido, el
    /// arbol de accesibilidad daba nombre vacio y esos botones no se
    /// podian identificar de oido; y puestos por separado, el dia que uno
    /// cambie el otro se queda atras.
    /// </summary>
    static void Rotular(UIElement control, string texto)
    {
        ToolTipService.SetToolTip(control, texto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(control, texto);
    }

    /// <summary>
    /// El atajo en teclas sueltas, cada una en su recuadro, como los que
    /// enseña Win+V junto a su titulo.
    /// </summary>
    void PintarTeclas(string legible)
    {
        Teclas.Children.Clear();

        foreach (var tecla in legible.Split(" + "))
        {
            Teclas.Children.Add(new Border
            {
                BorderBrush = Estilo.Pincel(Estilo.Actual.Borde),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4, 0, 4, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = tecla,
                    FontSize = 10,
                    Foreground = Estilo.Pincel(Estilo.Actual.Medio),
                },
            });
        }

        Rotular(Teclas, legible);
    }

    void PintarPausa()
    {
        bool pausado = Almacen.Pref("pausado", false);

        AvisoPausa.Visibility = pausado ? Visibility.Visible : Visibility.Collapsed;

        BotonPausa.Content = pausado
            ? Estilo.Iconos.Reanudar
            : Estilo.Iconos.Pausa;

        BotonPausa.Foreground = pausado
            ? Estilo.Pincel(Estilo.Rojo)
            : Estilo.Pincel(Estilo.Actual.Medio);

        Rotular(
            BotonPausa,
            Textos.T(pausado ? "Reanudar la captura" : "Pausar la captura"));
    }

    // -------------------------------------------------------- ventana

    void AlActivarse(object remitente, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated
            && EstaVisible)
        {
            // Con un dialogo abierto la ventana pierde la activacion sin
            // que el usuario se haya ido a ningun sitio. Esconderla ahi
            // dejaba el dialogo huerfano en mitad de la pantalla.
            if (HayDialogo()) return;

            Esconder();
        }
    }

    bool HayDialogo() =>
        Capa.Abierta is not null
        || Marco.XamlRoot is { } raiz
        && Microsoft.UI.Xaml.Media.VisualTreeHelper
            .GetOpenPopupsForXamlRoot(raiz).Count > 0;

    /// <summary>
    /// Guarda el tamaño que el usuario deje. Va en logicas, no en
    /// fisicas: si no, al cambiar de monitor el panel crecia o menguaba.
    /// </summary>
    void AlCambiarLaVentana(AppWindow ventana, AppWindowChangedEventArgs args)
    {
        if (!args.DidSizeChange || !EstaVisible) return;

        double escala = Escala();

        // Se guarda lo que se ve, no el rectangulo de ventana: guardar
        // este ultimo hacia que el panel creciera unos pixeles en cada
        // apertura, porque al reabrirlo se le volvia a sumar el marco.
        var holgura = MarcoVentana.Holgura(_hwnd);

        int ancho = (int)Math.Round(
            (ventana.Size.Width - holgura.Ancho) / escala);
        int alto = (int)Math.Round(
            (ventana.Size.Height - holgura.Alto) / escala);

        if (ancho < Config.MinAncho || alto < Config.MinAlto) return;

        // La fila pasa a una linea sola por debajo de 340 de ancho. Se
        // mira el ancho real y no el preajuste: desde que el borde se
        // arrastra, el preajuste ya no dice la verdad.
        if (_compacta != ancho < Estilo.AnchoCompacto)
        {
            _compacta = ancho < Estilo.AnchoCompacto;
            Refrescar();
        }

        if (Almacen.Pref("ancho", 0) == ancho && Almacen.Pref("alto", 0) == alto)
            return;

        Almacen.PonerPref("ancho", ancho);
        Almacen.PonerPref("alto", alto);
    }

    double Escala()
    {
        double escala = Nativo.GetDpiForWindow(_hwnd) / 96.0;
        return escala > 0 ? escala : 1;
    }

    /// <summary>
    /// Los topes del arrastre. Se declaran sobre lo que se ve, que es de
    /// lo que habla la especificacion, pero el presentador los aplica al
    /// rectangulo de ventana — y ese lleva dentro el marco invisible de
    /// arrastre. Sin sumarselo, un maximo de 720 dejaba el panel en 706
    /// de ancho visible, y el minimo de 300 le permitia bajar a 286.
    ///
    /// Se vuelve a poner en cada apertura porque la holgura no se puede
    /// medir hasta que la ventana existe, y puede cambiar al pasar a un
    /// monitor con otra escala.
    /// </summary>
    void PonerTopes()
    {
        var holgura = MarcoVentana.Holgura(_hwnd);

        _presentador.PreferredMinimumWidth = Config.MinAncho + holgura.Ancho;
        _presentador.PreferredMinimumHeight = Config.MinAlto + holgura.Alto;
        _presentador.PreferredMaximumWidth = Config.MaxAncho + holgura.Ancho;
        _presentador.PreferredMaximumHeight = Config.MaxAlto + holgura.Alto;
    }

    /// <summary>Saca el panel junto al puntero.</summary>
    public void Asomar()
    {
        PonerTopes();

        var (ancho, alto) = TamanoGuardado();

        // AppWindow trabaja en pixeles fisicos; las medidas de config son
        // logicas. Sin esta conversion el panel sale pequeño en pantallas
        // escaladas, que es justo lo que WinUI evita en el resto.
        double escala = Escala();

        int anchoFisico = (int)Math.Round(ancho * escala);
        int altoFisico = (int)Math.Round(alto * escala);

        var (x, y) = Pantalla.JuntoAlPuntero(anchoFisico, altoFisico);

        // Al rectangulo de ventana hay que sumarle el marco invisible de
        // arrastre, que se cuenta pero no se ve. Sin esto un panel
        // pedido de 380x560 se veia de 366x553.
        var holgura = MarcoVentana.Holgura(_hwnd);

        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            x, y, anchoFisico + holgura.Ancho, altoFisico + holgura.Alto));

        _compacta = ancho < Estilo.AnchoCompacto;

        // Vaciar el buscador dispara Buscador_TextChanged, que ya llama a
        // Refrescar. Sin callarlo, **toda apertura que venga despues de
        // una busqueda reconstruye la lista dos veces** — hasta 80 filas
        // de mas, en la ruta que tiene que ser instantanea.
        _esperaBusqueda.Stop();

        _callado = true;
        Buscador.Text = "";
        _callado = false;

        Refrescar();

        // Despues de Refrescar, que no las toca. Las dos sobreviven a
        // que se cierre el panel y se vuelven a poner hasta que se miren.
        PintarAviso();
        PintarNovedad();

        AppWindow.Show();
        EstaVisible = true;

        Activate();

        // Activate() no basta: Windows no deja que un proceso en segundo
        // plano se ponga delante, y el panel salia visible pero sin
        // foco, con el buscador sin recibir lo que se escribiera. Se usa
        // el mismo enganche de hilos que para devolver el foco al pegar.
        if (!Foco.TraerAlFrente(_hwnd))
            Registro.Anotar("el panel no consiguio el primer plano");

        // Con un apunte abierto en Notas, el cursor va DENTRO de el y al
        // final de lo escrito: se llama con el atajo y se sigue escribiendo
        // donde se dejo, sin pulsar nada. El buscador queda a un clic.
        if (PizarraALaVista())
        {
            PizarraTexto.Focus(FocusState.Programmatic);
            AlFinal();
        }
        else
        {
            Buscador.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>
    /// Compone el panel una vez, fuera de la pantalla, para que la
    /// primera apertura de verdad no sea tambien el primer fotograma.
    ///
    /// Medido: al instante de aparecer la ventana el contenido esta a
    /// medio pintar —unos 5.500 pixeles de los 36.500 que tiene ya
    /// completa— y termina de componerse en unos 150 ms. Normalmente no
    /// se nota; con la maquina cargada se estira lo suficiente para que
    /// el usuario vea el panel sin cabecera y crea que falta. No es de la
    /// barra de titulo, que era la primera sospecha: falta contenido en
    /// TODA la ventana, no solo en esa fila.
    ///
    /// Va en el arranque y no en Asomar, asi que **no cuesta un solo
    /// milisegundo en abrir el panel**, que es el requisito numero dos.
    /// Lo que cuesta es un fotograma en el arranque.
    ///
    /// Tres detalles que no son casualidad:
    ///
    /// - <c>Show(false)</c>, no <c>Show()</c>: «Shows the window with an
    ///   option to activate it or not». Activarlo robaria el primer plano
    ///   a lo que el usuario estuviera haciendo al iniciar sesion.
    /// - Muy lejos y arriba, en coordenadas negativas grandes, para que
    ///   no caiga dentro de ningun monitor por raro que sea el montaje.
    ///   Un fotograma asomando al arrancar seria peor que el fallo.
    /// - <c>EstaVisible</c> no se toca. Vale false todo el rato, asi que
    ///   el manejador de activacion —que esconde el panel al perder el
    ///   foco— sale por su primera linea y esto le pasa desapercibido.
    /// </summary>
    public void Calentar()
    {
        try
        {
            AppWindow.MoveAndResize(
                new Windows.Graphics.RectInt32(-32000, -32000, 380, 560));

            AppWindow.Show(false);

            AlPrimerFotograma(() =>
            {
                AppWindow.Hide();
                Registro.Anotar("panel compuesto por adelantado");
            });
        }
        catch (Exception e)
        {
            // Que no se componga por adelantado es una molestia; que se
            // caiga el arranque por intentarlo, no.
            Registro.Fallo("calentar el panel", e);
        }
    }

    bool _faltaDiagnostico = true;

    /// <summary>
    /// Lo que hay que saber del PRIMER fotograma, y solo de ese.
    ///
    /// Existe por un fallo del que no se sabe la causa: hay primeras
    /// aperturas en las que la fila de la cabecera sale sin pintar —ni
    /// la etiqueta del atajo ni los tres botones— y la siguiente sale
    /// bien. Es intermitente y asoma con la maquina cargada.
    ///
    /// **Ninguna comprobacion por automatizacion lo ve**: el arbol de
    /// accesibilidad tiene los elementos las dos veces. Solo se ve
    /// mirando pixeles, y para entonces ya paso. Estas cinco cifras son
    /// lo que separa las hipotesis sin tener que estar delante:
    ///
    /// - anchos a 0    -> la fila no llego a disponerse
    /// - anchos buenos -> se dispuso y lo que fallo fue el pintado
    /// - color igual al fondo -> es el tema resolviendose tarde
    ///
    /// Se anota una vez por proceso: es el primer fotograma lo que se
    /// investiga, y pagarlo en cada apertura seria gravar justo la ruta
    /// que tiene que ser instantanea.
    /// </summary>
    public string? Diagnostico()
    {
        if (!_faltaDiagnostico) return null;
        _faltaDiagnostico = false;

        var tinta = (Marco.Background as
            Microsoft.UI.Xaml.Media.SolidColorBrush)?.Color;

        return string.Format(
            "primer fotograma: atajo {0:F0}x{1:F0} ({2} teclas), fondo {3}, "
            + "boton cerrar {4:F0}x{5:F0}, tema {6}, barra extendida {7}",
            Teclas.ActualWidth, Teclas.ActualHeight,
            Teclas.Children.Count,
            tinta is { } c ? $"#{c.R:X2}{c.G:X2}{c.B:X2} alfa {c.A}" : "(no es un color plano)",
            BotonCerrar.ActualWidth, BotonCerrar.ActualHeight,
            Marco.ActualTheme,
            ExtendsContentIntoTitleBar);
    }

    /// <summary>
    /// Avisa una sola vez, cuando el panel se haya dibujado de verdad.
    ///
    /// <see cref="Asomar"/> vuelve en cuanto ha pedido la ventana, no
    /// cuando hay algo en pantalla. Lo que el usuario llama «tardar» es
    /// hasta ver el panel, y ese trozo se quedaba fuera de la medida: el
    /// log decia 25 ms mientras se notaba una espera larga.
    ///
    /// Rendering se dispara en cada fotograma, asi que hay que
    /// desengancharse en el primero. Si no, se paga en cada cuadro de
    /// toda la vida del programa.
    /// </summary>
    Action? _esperandoFotograma;

    public void AlPrimerFotograma(Action aviso)
    {
        // **Solo puede haber uno esperando.** Abriendo y cerrando deprisa
        // se acumulaban varias suscripciones que disparaban todas en el
        // mismo fotograma, cada una midiendo desde su propia marca: en el
        // log del usuario salieron tres lineas separadas 8 ms entre si
        // diciendo 588, 322 y 200 ms de dibujo. Ninguna era cierta, y
        // esas cifras mandan a buscar una lentitud que no existe.
        //
        // Se queda la ultima, que es la apertura que el usuario esta
        // viendo de verdad; las anteriores ya no interesan porque su
        // panel se cerro antes de llegar a pintarse.
        bool primera = _esperandoFotograma is null;
        _esperandoFotograma = aviso;

        if (!primera) return;

        void UnaVez(object? _, object __)
        {
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= UnaVez;

            var pendiente = _esperandoFotograma;
            _esperandoFotograma = null;
            pendiente?.Invoke();
        }

        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += UnaVez;
    }

    public void Esconder()
    {
        if (!EstaVisible) return;

        EstaVisible = false;

        // Antes de esconderse: es el momento en que el usuario deja de
        // mirar, y lo escrito tiene que estar en disco.
        GuardarPizarra();

        AppWindow.Hide();

        // Cerrar el panel da el aviso por leido. La novedad de version no
        // se toca aqui: esa se guarda aparte y vuelve hasta que se mire.
        _avisoPendiente = null;

        Aviso.Visibility = Visibility.Collapsed;
        AvisoAccion.Visibility = Visibility.Collapsed;

        // El modo seleccion no sobrevive al cierre: volver y encontrarse
        // las casillas puestas de la vez anterior desconcierta.
        if (_marcando)
        {
            _marcando = false;
            _marcados.Clear();
        }

        // Las tarjetas se sueltan: al abrirlo se rehacen enteras de todos
        // modos, y mientras tanto solo ocupaban memoria, con las miniaturas
        // de las imagenes dentro.
        _items = [];
        _filas.Clear();
        Lista.ItemsSource = null;

        Escondido?.Invoke();
    }

    /// <summary>
    /// El panel se acaba de esconder. La aplicacion lo usa para limpiar la
    /// memoria si pasa un rato sin que se vuelva a abrir.
    /// </summary>
    public event Action? Escondido;

    /// <summary>
    /// Lo que el usuario dejo al arrastrar los bordes. Por debajo del
    /// minimo se ignora: en el primer arranque no hay nada guardado, y un
    /// config.json editado a mano puede traer cualquier cosa.
    /// </summary>
    (int Ancho, int Alto) TamanoGuardado()
    {
        int ancho = Almacen.Pref("ancho", 0);
        int alto = Almacen.Pref("alto", 0);

        return ancho >= Config.MinAncho && alto >= Config.MinAlto
            ? (ancho, alto)
            : (Config.AnchoDef, Config.AltoDef);
    }

    /// <summary>Donde lleva el boton del aviso, si lo lleva.</summary>
    string? _avisoEnlace;

    /// <summary>
    /// Un problema que el usuario tiene que ver. Nada de fallos mudos:
    /// si el atajo no se pudo registrar, se dice cual es y por que.
    /// </summary>
    /// <summary>
    /// El aviso pendiente de que el usuario lo vea, si lo hay.
    ///
    /// Se guarda igual que la novedad de version, y por el mismo motivo:
    /// hay avisos que se emiten con el panel escondido —el arranque
    /// degradado sale ANTES del primer Asomar— y sin guardarlos se
    /// pintaban sobre una ventana invisible y se perdian.
    ///
    /// Y hace falta guardarlo, y no solo pintarlo: colapsar la banda en
    /// cada apertura arreglaria el aviso rancio pero se llevaria por
    /// delante el del arranque degradado, que es el unico que de verdad
    /// no puede perderse — dice que el historial no se pudo leer.
    /// </summary>
    string? _avisoPendiente;

    public void Avisar(string texto)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _avisoPendiente = texto;
            PintarAviso();
        });
    }

    void PintarAviso()
    {
        if (_avisoPendiente is not { } texto) return;

        _avisoEnlace = null;

        Aviso.Text = texto;
        Aviso.Foreground = Estilo.Pincel(Estilo.Rojo);
        Aviso.Visibility = Visibility.Visible;

        AvisoAccion.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// La version nueva pendiente de que el usuario la vea, si la hay.
    ///
    /// Se guarda y se vuelve a pintar en cada apertura en vez de
    /// enseñarse una vez y ya: la comprobacion cae cuando cae —puede ser
    /// con el panel cerrado— y esconder el panel limpia la banda. Sin
    /// esto, el aviso se lo puede quedar nadie.
    /// </summary>
    (string Version, string Pagina)? _novedad;

    /// <summary>
    /// Hay una version nueva. En acento y no en rojo: no es un fallo, es
    /// una noticia. Y con un boton que abre la pagina de la release — no
    /// descarga nada, eso es de la version siguiente.
    /// </summary>
    public void AvisarNovedad(string version, string pagina)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _novedad = (version, pagina);
            PintarNovedad();
        });
    }

    void PintarNovedad()
    {
        if (_novedad is not { } novedad) return;

        _avisoEnlace = novedad.Pagina;

        Aviso.Text = Textos.T("Hay una versión nueva: %s", novedad.Version);
        Aviso.Foreground = Estilo.Pincel(Estilo.ColorAcento.Color);
        Aviso.Visibility = Visibility.Visible;

        AvisoAccion.Content = Textos.T("Ver la novedad");
        AvisoAccion.Visibility = Visibility.Visible;
    }

    void AvisoAccion_Click(object remitente, RoutedEventArgs args)
    {
        if (_avisoEnlace is not { Length: > 0 } pagina) return;

        // Ya la ha visto y ha ido a por ella: no se le vuelve a poner
        // delante en cada apertura.
        _novedad = null;

        // AbrirEnlace ya esconde el panel antes de lanzar el navegador.
        App.Actual.AbrirEnlace(pagina);
    }

    // ---------------------------------------------------------- lista

    /// <summary>Rehace la lista con lo que haya en el almacen.</summary>
    public void Refrescar()
    {
        string consulta = (Buscador?.Text ?? "").Trim();

        _items = [];
        _filas.Clear();

        string vacio;
        string iconoVacio;

        if (consulta.Length > 0 && _pestana == Notas)
        {
            // Los apuntes se buscan aqui y solo aqui. En el buscador
            // general no salen: ahi todo lo que aparece se pega, y un
            // apunte no.
            foreach (var n in Almacen.BuscarNotas(consulta))
                _filas.Add(new Fila(n, _compacta));

            vacio = Textos.T("Ningún apunte coincide");
            iconoVacio = Estilo.Iconos.Buscar;
        }
        else if (consulta.Length > 0)
        {
            foreach (var r in App.Actual.Indice.Buscar(consulta))
                _filas.Add(new Fila(r.Dato, _compacta));

            vacio = Textos.T("Nada coincide con esa búsqueda");
            iconoVacio = Estilo.Iconos.Buscar;
        }
        else if (_pestana == Guardados)
        {
            foreach (var s in Almacen.Snippets)
            {
                if (_carpeta is null || s.Categoria == _carpeta)
                    _filas.Add(new Fila(s, _compacta));
            }

            vacio = Textos.T("Vacío. Usa Nuevo para guardar un texto");
            iconoVacio = Estilo.Iconos.CarpetaAbierta;
        }
        else if (_pestana == Notas)
        {
            // Ya vienen ordenados del almacen, lo ultimo tocado primero.
            foreach (var n in Almacen.Notas)
                _filas.Add(new Fila(n, _compacta));

            vacio = Textos.T("Vacío. Usa Nuevo para escribir un apunte");
            iconoVacio = Estilo.Iconos.Nota;
        }
        else
        {
            foreach (var e in Almacen.HistOrdenado())
                _filas.Add(new Fila(e, _compacta));

            vacio = Textos.T("Copia algo y aparecerá aquí");
            iconoVacio = Estilo.Iconos.Portapapeles;
        }

        foreach (var f in _filas)
        {
            f.Marcando = _marcando;
            f.Marcada = _marcados.Contains(f.Dato);
        }

        if (_filas.Count == 0)
        {
            TextoVacio.Text = vacio;
            IconoVacio.Glyph = iconoVacio;
            Vacio.Visibility = Visibility.Visible;
        }
        else
        {
            Vacio.Visibility = Visibility.Collapsed;

            if (_pestana == Guardados && consulta.Length == 0)
                Agrupar();
            else
                _items.AddRange(_filas);
        }

        Lista.ItemsSource = _items;

        TituloSeccion.Text = consulta.Length > 0
            ? Textos.T("Resultados")
            : Textos.T(_pestana switch
            {
                Guardados => "Guardados",
                Notas => "Notas",
                _ => "Reciente",
            });

        PintarPestanas();
        PintarCarpetas();
        PintarAcciones();
        PintarPizarra();

        // La primera fila queda elegida, como en la maqueta 01. Sin
        // esto, Enter no tendria sobre que actuar y la barra blanca de
        // foco no se veria hasta tocar el raton.
        if (!_marcando) Lista.SelectedIndex = PrimeraFila();
    }

    /// <summary>
    /// Guardados en cinco grupos plegables: marcadores, plantillas,
    /// correos, prompts de IA y notas.
    ///
    /// Ninguno es otro tipo de dato: son guardados que se separan porque
    /// no se usan igual. El grupo lo elige el usuario al guardar, y
    /// mientras no elija se propone leyendo el texto —una direccion, unos
    /// [[campos]], o ni una cosa ni otra—, que es lo que se hacia antes
    /// de que se pudiera elegir.
    ///
    /// Los dos que no se deducen, correos y prompts, son justo los que
    /// hacian falta: los dos son texto corriente y no hay nada dentro que
    /// los distinga de una nota. Sin poder elegir, cinco cuerpos de
    /// correo eran cinco notas mas, y una biblioteca de prompts se
    /// perdia entera entre ellas.
    ///
    /// La carpeta sigue siendo otra cosa: el grupo dice QUE es, la
    /// carpeta dice DONDE esta.
    /// </summary>
    void Agrupar()
    {
        var porTipo = Tipos.Todos.ToDictionary(
            t => t,
            t => _filas.Where(f => f.Tipo == t).ToList());

        // Con un solo grupo la cabecera sobra: no hay nada que separar,
        // y plegarlo dejaria la pestana en blanco.
        bool conCabecera = porTipo.Values.Count(g => g.Count > 0) > 1;

        Volcar("marcadores", Textos.T("Marcadores"), porTipo[Tipos.Marcador],
               Estilo.Iconos.Enlace, conCabecera);

        Volcar("plantillas", Textos.T("Plantillas"), porTipo[Tipos.Plantilla],
               Estilo.Iconos.Plantilla, conCabecera);

        Volcar("correos", Textos.T("Correos"), porTipo[Tipos.Correo],
               Estilo.Iconos.Correo, conCabecera);

        Volcar("prompts", Textos.T("Prompts IA"), porTipo[Tipos.Prompt],
               Estilo.Iconos.Prompt, conCabecera);

        // «Textos» y no «Notas» desde la 4.11.0. El tipo se sigue
        // llamando nota por dentro y en el archivo —cambiar eso obligaria
        // a reescribir snippets.json de todo el mundo— pero en pantalla
        // ya no puede llamarse igual que la pestaña del bloc, que es otra
        // cosa y no se pega. La clave del grupo tampoco cambia: es la que
        // recuerda si estaba abierto o cerrado.
        Volcar("notas", Textos.T("Textos"), porTipo[Tipos.Nota],
               Estilo.Iconos.Nota, conCabecera);
    }

    /// <summary>
    /// Si un grupo esta abierto. De fabrica cerrado: con las tres
    /// cabeceras a la vista se ve de un vistazo que hay de cada cosa y
    /// se abre lo que se busca, que es como lo pidio el usuario.
    /// </summary>
    bool GrupoAbierto(string clave)
    {
        if (_grupos.TryGetValue(clave, out bool abierto)) return abierto;

        abierto = Almacen.Pref("grupo." + clave, false);
        _grupos[clave] = abierto;

        return abierto;
    }

    void Volcar(string clave, string etiqueta, List<Fila> grupo,
                string icono, bool conCabecera)
    {
        if (grupo.Count == 0) return;

        bool abierto = GrupoAbierto(clave);

        if (conCabecera)
        {
            _items.Add(new Grupo(clave, etiqueta, grupo.Count, abierto, icono));

            if (!abierto) return;
        }

        foreach (var f in grupo) _items.Add(f);
    }

    // ------------------------------------------------------- pestanas

    void PintarPestanas()
    {
        // Buscando no se resalta ninguna: la busqueda cruza las dos, y
        // dejar una encendida hacia creer que solo miraba ahi.
        bool buscando = (Buscador?.Text ?? "").Trim().Length > 0;

        Pintar(IconoReciente, RayaReciente, _pestana == Reciente && !buscando);
        Pintar(IconoGuardados, RayaGuardados, _pestana == Guardados && !buscando);
        Pintar(IconoNotas, RayaNotas, _pestana == Notas && !buscando);
    }

    /// <summary>
    /// La pestaña activa se dice con la raya de acento debajo y el icono
    /// en el color del texto, como en Win+V. Sin rellenar el boton: una
    /// capsula de color era lo primero que saltaba a la vista del panel.
    /// </summary>
    static void Pintar(FontIcon icono, Microsoft.UI.Xaml.Shapes.Rectangle raya, bool activa)
    {
        icono.Foreground = Estilo.Pincel(activa ? Estilo.Actual.Texto : Estilo.Actual.Medio);
        raya.Visibility = activa ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Pinta un boton con un color nuestro, estados incluidos.
    ///
    /// Poner solo Background no basta: la plantilla de Button cambia ese
    /// pincel al pasar el raton y al pulsar, y una pestana de acento se
    /// volvia gris del sistema mientras el puntero estaba encima. Los
    /// pinceles de estado viven en el diccionario del propio boton, que
    /// es donde la plantilla los busca antes de subir al de la
    /// aplicacion.
    /// </summary>
    static void Vestir(Button boton, string fondo, string letra)
    {
        var relleno = Estilo.Desde(fondo);
        var tinta = Estilo.Desde(letra);

        // Sobre el color propio, el hover y el pulsado se hacen con la
        // misma tinta a poca opacidad: es como los hace WinUI, pero sin
        // perder nuestro color.
        boton.Resources["ButtonBackground"] = new SolidColorBrush(relleno);
        boton.Resources["ButtonBackgroundPointerOver"] =
            Mezcla(relleno, tinta, 0.10);
        boton.Resources["ButtonBackgroundPressed"] =
            Mezcla(relleno, tinta, 0.18);

        boton.Resources["ButtonForeground"] = new SolidColorBrush(tinta);
        boton.Resources["ButtonForegroundPointerOver"] = new SolidColorBrush(tinta);
        boton.Resources["ButtonForegroundPressed"] = new SolidColorBrush(tinta);

        boton.Resources["ButtonBorderBrush"] =
            new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        boton.Resources["ButtonBorderBrushPointerOver"] =
            new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        boton.Resources["ButtonBorderBrushPressed"] =
            new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        boton.Background = new SolidColorBrush(relleno);
        boton.Foreground = new SolidColorBrush(tinta);
    }

    static SolidColorBrush Mezcla(
        Windows.UI.Color uno, Windows.UI.Color otro, double parte)
    {
        byte Mitad(byte a, byte b) =>
            (byte)Math.Round(a + ((b - a) * parte));

        return new SolidColorBrush(Windows.UI.Color.FromArgb(
            255,
            Mitad(uno.R, otro.R),
            Mitad(uno.G, otro.G),
            Mitad(uno.B, otro.B)));
    }

    void Tab_Reciente(object remitente, RoutedEventArgs args) => Cambiar(Reciente);

    void Tab_Guardados(object remitente, RoutedEventArgs args) => Cambiar(Guardados);

    void Tab_Notas(object remitente, RoutedEventArgs args) => Cambiar(Notas);

    void Cambiar(string cual)
    {
        // La nota se queda abierta para cuando se vuelva a Notas, pero lo
        // escrito se guarda ya: irse a otra pestaña es dejar de escribir.
        if (_pestana == Notas && cual != Notas) GuardarPizarra();

        _pestana = cual;

        if (_marcando)
        {
            _marcando = false;
            _marcados.Clear();
        }

        Refrescar();
    }

    // ------------------------------------------------------- carpetas

    void PintarCarpetas()
    {
        if (_pestana != Guardados)
        {
            BarraCarpetas.Visibility = Visibility.Collapsed;
            return;
        }

        BarraCarpetas.Visibility = Visibility.Visible;

        bool fichas = ModoCarpetas == "fichas";

        BotonCarpeta.Visibility = fichas ? Visibility.Collapsed : Visibility.Visible;
        FichasCarpetas.Visibility = fichas ? Visibility.Visible : Visibility.Collapsed;

        if (fichas) PintarFichas();
        else PintarBotonCarpeta();
    }

    void PintarBotonCarpeta()
    {
        bool puesta = _carpeta is not null;

        NombreCarpeta.Text = _carpeta ?? Textos.T("Todas las carpetas");

        // Una carpeta elegida se dice con el texto y el icono en el color
        // del texto; sin ninguna, apagados. Sin rellenar el boton de
        // acento: en un panel plano era la mancha de color mas grande.
        var letra = Estilo.Pincel(puesta ? Estilo.Actual.Texto : Estilo.Actual.Medio);

        NombreCarpeta.Foreground = letra;
        ChevronCarpeta.Foreground = letra;
        IconoCarpeta.Foreground = letra;
        IconoCarpeta.Glyph = puesta
            ? Estilo.Iconos.Carpeta
            : Estilo.Iconos.CarpetaAbierta;

        LlenarMenuCarpetas(MenuCarpetas);

        // El mismo menu con el boton derecho. El usuario lo busca ahi
        // —"deberia ser con clic derecho sobre la carpeta"— y hasta ahora
        // el desplegable solo respondia al izquierdo. Va en un MenuFlyout
        // aparte a proposito: un mismo flyout no puede estar colgado de
        // Flyout y de ContextFlyout a la vez.
        _menuDerecho ??= new MenuFlyout
        {
            Placement = FlyoutPlacementMode.Bottom,
            AreOpenCloseAnimationsEnabled = false,
        };

        LlenarMenuCarpetas(_menuDerecho);
        BotonCarpeta.ContextFlyout = _menuDerecho;
    }

    void LlenarMenuCarpetas(MenuFlyout menu)
    {
        menu.Items.Clear();

        var todas = new MenuFlyoutItem
        {
            Text = Textos.T("Todas las carpetas"),
            FontWeight = _carpeta is null
                ? Microsoft.UI.Text.FontWeights.SemiBold
                : Microsoft.UI.Text.FontWeights.Normal,
        };
        todas.Click += (_, _) => ElegirCarpeta(null);
        menu.Items.Add(todas);

        if (Almacen.Carpetas.Count > 0)
            menu.Items.Add(new MenuFlyoutSeparator());

        // Elementos normales y no con casilla. Con un ToggleMenuFlyoutItem,
        // Windows reserva a la izquierda de TODOS los elementos el hueco de
        // la marca, y el texto se veia corrido hacia el centro. La carpeta
        // elegida se dice con la negrita.
        foreach (var nombre in Almacen.Carpetas)
        {
            var item = new MenuFlyoutItem
            {
                Text = nombre,
                FontWeight = nombre == _carpeta
                    ? Microsoft.UI.Text.FontWeights.SemiBold
                    : Microsoft.UI.Text.FontWeights.Normal,
            };

            string cual = nombre;
            item.Click += (_, _) => ElegirCarpeta(cual);

            menu.Items.Add(item);
        }

        menu.Items.Add(new MenuFlyoutSeparator());

        var nueva = new MenuFlyoutItem { Text = Textos.T("Nueva carpeta...") };
        nueva.Click += async (_, _) => await NuevaCarpeta();
        menu.Items.Add(nueva);

        // Editar no depende de que haya una carpeta puesta: con "Todas
        // las carpetas" —que es lo que hay al abrir— no salia ninguna
        // forma de renombrar ni de borrar, y el usuario lo conto como
        // que las carpetas no tienen boton de editar.
        if (Almacen.Carpetas.Count > 0)
        {
            var editar = new MenuFlyoutItem { Text = Textos.T("Editar carpetas...") };
            editar.Click += async (_, _) => await EditarCarpetas();
            menu.Items.Add(editar);
        }

        if (_carpeta is { } puesta) AccionesDeCarpeta(menu, puesta);
    }

    /// <summary>
    /// Las tres cosas que se hacen sobre una carpeta concreta. Las mismas
    /// en el desplegable y en el clic derecho de la ficha: dos menus con
    /// contenidos distintos para lo mismo era la razon de que "editar el
    /// contenido" no se encontrara en el modo de fichas.
    /// </summary>
    void AccionesDeCarpeta(MenuFlyout menu, string carpeta)
    {
        var contenido = new MenuFlyoutItem
        {
            Text = Textos.T("Editar el contenido de %s...", carpeta),
        };
        contenido.Click += async (_, _) =>
        {
            ElegirCarpeta(carpeta);
            await EditarContenido(carpeta);
        };
        menu.Items.Add(contenido);

        var renombrar = new MenuFlyoutItem { Text = Textos.T("Renombrar %s", carpeta) };
        renombrar.Click += async (_, _) =>
        {
            ElegirCarpeta(carpeta);
            await RenombrarCarpeta();
        };
        menu.Items.Add(renombrar);

        var borrar = new MenuFlyoutItem
        {
            Text = Textos.T("Eliminar %s y su contenido", carpeta),
            Foreground = Estilo.Pincel(Estilo.Rojo),
        };
        borrar.Click += async (_, _) =>
        {
            ElegirCarpeta(carpeta);
            await BorrarCarpeta();
        };
        menu.Items.Add(borrar);
    }

    /// <summary>
    /// El otro modo: una capsula por carpeta en fila horizontal. Con
    /// muchas carpetas no caben en el ancho del panel, y por eso el
    /// desplegable es el modo de fabrica.
    /// </summary>
    void PintarFichas()
    {
        ListaFichas.Children.Clear();

        ListaFichas.Children.Add(Ficha(Textos.T("Todos"), null));

        foreach (var nombre in Almacen.Carpetas)
            ListaFichas.Children.Add(Ficha(nombre, nombre));

        var mas = new Button
        {
            Content = Estilo.Iconos.CarpetaNueva,
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"),
            FontSize = 14,
            Height = Estilo.AltoFicha,
            MinHeight = Estilo.AltoFicha,
            MinWidth = 0,
            Width = 34,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(Estilo.RCapsula),
            BorderThickness = new Thickness(1),
            BorderBrush = Estilo.Pincel(Estilo.Actual.Borde),
            Background = Estilo.Pincel(Estilo.Actual.Tarjeta),
            Foreground = Estilo.Pincel(Estilo.Actual.Medio),
        };

        Rotular(mas, Textos.T("Nueva carpeta"));
        mas.Click += async (_, _) => await NuevaCarpeta();

        ListaFichas.Children.Add(mas);

        if (Almacen.Carpetas.Count == 0) return;

        // El lapiz al lado del mas: en este modo el clic derecho de la
        // ficha es lo unico que habia para renombrar, y un menu que solo
        // aparece con el boton derecho no lo encuentra nadie.
        var editar = new Button
        {
            Content = Estilo.Iconos.Editar,
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"),
            FontSize = 14,
            Height = Estilo.AltoFicha,
            MinHeight = Estilo.AltoFicha,
            MinWidth = 0,
            Width = 34,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(Estilo.RCapsula),
            BorderThickness = new Thickness(1),
            BorderBrush = Estilo.Pincel(Estilo.Actual.Borde),
            Background = Estilo.Pincel(Estilo.Actual.Tarjeta),
            Foreground = Estilo.Pincel(Estilo.Actual.Medio),
        };

        Rotular(editar, Textos.T("Editar carpetas"));
        editar.Click += async (_, _) => await EditarCarpetas();

        ListaFichas.Children.Add(editar);
    }

    Button Ficha(string etiqueta, string? carpeta)
    {
        bool activa = _carpeta == carpeta;

        var ficha = new Button
        {
            Content = etiqueta,
            Height = Estilo.AltoFicha,
            MinHeight = Estilo.AltoFicha,
            MinWidth = 0,
            Padding = new Thickness(Estilo.E3, 0, Estilo.E3, 0),
            CornerRadius = new CornerRadius(Estilo.RCapsula),
            BorderThickness = new Thickness(activa ? 0 : 1),
            BorderBrush = Estilo.Pincel(Estilo.Actual.Borde),
            FontSize = Estilo.TMenor,
            FontWeight = activa
                ? Microsoft.UI.Text.FontWeights.SemiBold
                : Microsoft.UI.Text.FontWeights.Normal,
        };

        Vestir(
            ficha,
            activa ? Estilo.ColorAcento.Color : Estilo.Actual.Tarjeta,
            activa ? Estilo.ColorAcento.Sobre : Estilo.Actual.Medio);

        ficha.Click += (_, _) => ElegirCarpeta(carpeta);

        // Editar el contenido, renombrar y borrar viven en el clic
        // derecho de la ficha: en este modo no hay desplegable donde
        // ponerlos, y es donde el usuario los busca.
        if (carpeta is not null)
        {
            var menu = new MenuFlyout { AreOpenCloseAnimationsEnabled = false };
            AccionesDeCarpeta(menu, carpeta);
            ficha.ContextFlyout = menu;
        }

        return ficha;
    }

    void ElegirCarpeta(string? nombre)
    {
        _carpeta = nombre;
        Refrescar();
    }

    async Task NuevaCarpeta()
    {
        string? nombre = await Dialogos.UnaLinea(
            Marco.XamlRoot, Textos.T("Nueva carpeta"), Textos.T("Nombre de la carpeta"));

        if (nombre is null) return;

        if (!Almacen.CrearCarpeta(nombre))
        {
            Avisar(Textos.T("Ya hay una carpeta llamada %s.", nombre));
            return;
        }

        _carpeta = nombre;
        _pestana = Guardados;

        App.Actual.RefrescarLista();
    }

    /// <summary>
    /// Renombrar y quitar carpetas, todas de una vez y sin depender de
    /// cual este puesta.
    /// </summary>
    async Task EditarCarpetas()
    {
        var antes = Almacen.Carpetas
            .Select(c => (c, Almacen.ContenidoDe(c).Count))
            .ToList();

        var cambios = await Dialogos.Carpetas(Marco.XamlRoot, antes);
        if (cambios is null || cambios.Count == 0) return;

        foreach (var cambio in cambios)
        {
            if (cambio.Quitada)
            {
                Almacen.BorrarCarpeta(cambio.Nombre);
                if (_carpeta == cambio.Nombre) _carpeta = null;
                continue;
            }

            if (!Almacen.RenombrarCarpeta(cambio.Nombre, cambio.Nuevo))
            {
                Avisar(Textos.T(
                    "No se pudo renombrar: ya hay una carpeta %s.", cambio.Nuevo));
                continue;
            }

            if (_carpeta == cambio.Nombre) _carpeta = cambio.Nuevo;
        }

        App.Actual.RefrescarLista();
    }

    /// <summary>
    /// La carpeta entera en una caja, una nota por linea.
    ///
    /// Lo que sobrevive lo decide el nucleo: las lineas que no cambiaron
    /// reutilizan su misma nota, con su nombre de marcador y su formato.
    /// Aqui solo se escribe el resultado, y de una sola vez.
    /// </summary>
    async Task EditarContenido(string carpeta)
    {
        var antes = Modelo.PartirCarpeta(Almacen.ContenidoDe(carpeta));

        string? texto = await Dialogos.EditarCarpeta(Marco.XamlRoot, carpeta, antes);
        if (texto is null) return;

        var fusion = Modelo.FusionarCarpeta(antes, texto, carpeta);

        // Guardar sin haber cambiado nada no escribe. Sin esto, abrir el
        // editor y pulsar Guardar reordenaba snippets.json —las notas de
        // varias lineas se van al final— sin que el usuario tocara nada.
        var ahora = Almacen.ContenidoDe(carpeta);

        bool igual = fusion.Resultado.Count == ahora.Count
            && !fusion.Resultado.Where((s, i) => !ReferenceEquals(s, ahora[i])).Any();

        if (igual) return;

        Almacen.ReemplazarContenido(carpeta, fusion.Resultado);

        _pestana = Guardados;
        _carpeta = carpeta;

        App.Actual.RefrescarLista();
    }

    async Task RenombrarCarpeta()
    {
        if (_carpeta is not { } viejo) return;

        string? nuevo = await Dialogos.UnaLinea(
            Marco.XamlRoot, Textos.T("Renombrar carpeta"), Textos.T("Nuevo nombre"), viejo);

        if (nuevo is null || nuevo == viejo) return;

        if (!Almacen.RenombrarCarpeta(viejo, nuevo))
        {
            Avisar(Textos.T("No se pudo renombrar: ya hay una carpeta %s.", nuevo));
            return;
        }

        _carpeta = nuevo;
        App.Actual.RefrescarLista();
    }

    async Task BorrarCarpeta()
    {
        if (_carpeta is not { } nombre) return;

        int cuantos = Almacen.ContenidoDe(nombre).Count;

        string aviso = cuantos switch
        {
            0 => Textos.T("¿Eliminar la carpeta %s?", nombre),

            1 => Textos.T(
                "¿Eliminar la carpeta %s y su texto? Esto no se puede deshacer.",
                nombre),

            _ => Textos.T(
                "¿Eliminar la carpeta %s y sus %d textos? "
                + "Esto no se puede deshacer.",
                nombre, cuantos),
        };

        if (!await Dialogos.Confirmar(Marco.XamlRoot, aviso)) return;

        Almacen.BorrarCarpeta(nombre);
        _carpeta = null;

        App.Actual.RefrescarLista();
    }

    // ------------------------------------------------------- acciones

    /// <summary>
    /// Lo que se puede hacer con lo que se ve, a la derecha del titulo de
    /// la seccion: como el «Clear all» de Win+V.
    ///
    /// Hasta la 4.15.0 esto era una barra de botones en el pie, con
    /// iconos de colores y un boton de acento. Era la parte mas cargada
    /// del panel y lo que el usuario llamaba «efectos»: aqui son texto en
    /// acento, sin caja, y lo que no cabe va en los tres puntos.
    /// </summary>
    void PintarAcciones()
    {
        Acciones.Children.Clear();

        if (_marcando)
        {
            Acciones.Children.Add(Enlace(Textos.T("Todos"), MarcarTodos));

            Acciones.Children.Add(Enlace(
                Textos.T("Borrar (%d)", _marcados.Count),
                async () => await BorrarMarcados(),
                Estilo.Rojo));

            Acciones.Children.Add(Enlace(Textos.T("Cancelar"), AlternarMarcado));
            return;
        }

        if (_pestana == Guardados)
        {
            Acciones.Children.Add(Enlace(
                "+ " + Textos.T("Nuevo"), async () => await Nuevo()));

            var mas = new MenuFlyout
            {
                Placement = FlyoutPlacementMode.BottomEdgeAlignedRight,
                AreOpenCloseAnimationsEnabled = false,
            };

            Opcion(mas, Textos.T("Nueva carpeta..."), async () => await NuevaCarpeta());
            Opcion(mas, Textos.T("Agregar una lista"), async () => await AgregarLista());
            mas.Items.Add(new MenuFlyoutSeparator());
            Opcion(mas, Textos.T("Seleccionar"), AlternarMarcado);

            Acciones.Children.Add(TresPuntos(mas));
            return;
        }

        if (_pestana == Notas)
        {
            Acciones.Children.Add(Enlace(Textos.T("Seleccionar"), AlternarMarcado));
            Acciones.Children.Add(Enlace(
                "+ " + Textos.T("Apunte nuevo"), async () => await Nuevo()));
            return;
        }

        Acciones.Children.Add(Enlace(Textos.T("Seleccionar"), AlternarMarcado));
        Acciones.Children.Add(Enlace(Textos.T("Borrar todo"), async () => await Vaciar()));
    }

    /// <summary>
    /// Un boton de texto en acento, sin caja. El color va por los recursos
    /// del propio boton porque la plantilla de Button cambia el de la
    /// letra al pasar el raton, y se volvia gris del sistema.
    /// </summary>
    static Button Enlace(string texto, Action alPulsar, string? color = null)
    {
        var tinta = Estilo.Pincel(color ?? Estilo.ColorAcento.Color);

        var b = new Button
        {
            Content = texto,
            Style = (Style)Application.Current.Resources["PpEnlace"],
            Foreground = tinta,
        };

        b.Resources["ButtonForeground"] = tinta;
        b.Resources["ButtonForegroundPointerOver"] = tinta;
        b.Resources["ButtonForegroundPressed"] = tinta;
        b.Resources["ButtonBackgroundPointerOver"] = Estilo.Pincel(Estilo.Actual.Hover);
        b.Resources["ButtonBackgroundPressed"] = Estilo.Pincel(Estilo.Actual.Borde);

        b.Click += (_, _) => alPulsar();
        return b;
    }

    static Button TresPuntos(MenuFlyout menu)
    {
        var b = new Button
        {
            Content = Estilo.Iconos.TresPuntos,
            Style = (Style)Application.Current.Resources["PpIconoCabecera"],
            Width = 28,
            MinWidth = 28,
            Height = 26,
            MinHeight = 26,
            Flyout = menu,
        };

        Rotular(b, Textos.T("Más opciones"));
        return b;
    }

    static void Opcion(MenuFlyout menu, string texto, Action alPulsar)
    {
        var item = new MenuFlyoutItem { Text = texto };
        item.Click += (_, _) => alPulsar();
        menu.Items.Add(item);
    }

    // -------------------------------------------- seleccion multiple

    void AlternarMarcado()
    {
        _marcando = !_marcando;
        _marcados.Clear();
        Refrescar();
    }

    void MarcarTodos()
    {
        if (_marcados.Count == _filas.Count) _marcados.Clear();
        else foreach (var f in _filas) _marcados.Add(f.Dato);

        foreach (var f in _filas) f.Marcada = _marcados.Contains(f.Dato);

        PintarAcciones();
    }

    async Task BorrarMarcados()
    {
        if (_marcados.Count == 0) return;

        string aviso = Textos.T(
            _marcados.Count == 1
                ? "¿Borrar %d elemento? Esto no se puede deshacer."
                : "¿Borrar %d elementos? Esto no se puede deshacer.",
            _marcados.Count);

        if (!await Dialogos.Confirmar(Marco.XamlRoot, aviso)) return;

        Almacen.BorrarVarios([.. _marcados]);

        _marcados.Clear();
        _marcando = false;

        App.Actual.RefrescarLista();
    }

    // -------------------------------------------------------- pizarra

    /// <summary>
    /// La pizarra se ve con un apunte abierto, en la pestaña Notas y sin
    /// buscar. Buscar la tapa sin cerrarla y cambiar de pestaña tambien:
    /// al volver, el apunte sigue donde estaba.
    /// </summary>
    bool PizarraALaVista() =>
        _pizarra is not null
        && _pestana == Notas
        && (Buscador?.Text ?? "").Trim().Length == 0;

    void PintarPizarra()
    {
        bool verla = PizarraALaVista();

        Pizarra.Visibility = verla ? Visibility.Visible : Visibility.Collapsed;
        Lista.Visibility = verla ? Visibility.Collapsed : Visibility.Visible;

        // Ni el hueco de «no hay nada» ni las acciones de la lista pueden
        // asomar mientras se escribe un apunte.
        if (verla) Vacio.Visibility = Visibility.Collapsed;
        Acciones.Visibility = verla ? Visibility.Collapsed : Visibility.Visible;
    }

    void AbrirPizarra(Nota apunte)
    {
        // La que hubiera abierta antes se guarda: cambiar de nota no puede
        // perder lo ultimo que se escribio en la otra.
        GuardarPizarra();

        _pizarra = apunte;
        _pizarraSucia = false;
        _pestana = Notas;

        // Callado: rellenar las cajas dispara TextChanged, y eso marcaria
        // el apunte como editado y lo subiria al principio de la lista sin
        // que nadie haya escrito nada.
        _callado = true;
        PizarraNombre.Text = apunte.Titulo;
        Formato.Cargar(PizarraTexto, apunte.Runs);
        _callado = false;

        PizarraNombre.PlaceholderText = Textos.T("Ponle un nombre");
        Rotular(PizarraVolver, Textos.T("Volver"));
        Rotular(PizarraMas, Textos.T("Más opciones"));
        Rotular(PizarraHecho, Textos.T("Hecho"));

        PintarHoja();
        ArmarMenuPizarra();

        Refrescar();

        PizarraTexto.Focus(FocusState.Programmatic);
        AlFinal();
    }

    /// <summary>
    /// Deja el cursor al final de lo escrito. En un RichEditBox no vale
    /// SelectionStart: se pide por el documento.
    /// </summary>
    void AlFinal()
    {
        PizarraTexto.Document.GetText(Microsoft.UI.Text.TextGetOptions.None, out string todo);
        PizarraTexto.Document.Selection.SetRange(todo.Length, todo.Length);
    }

    /// <summary>Vuelve a la lista. Lo escrito se guarda antes de soltarlo.</summary>
    void CerrarPizarra()
    {
        GuardarPizarra();
        _pizarra = null;
        Refrescar();
    }

    /// <summary>
    /// Escribe lo pendiente, si lo hay. Lo llaman la espera al dejar de
    /// escribir, volver a la lista, cambiar de pestaña, esconder el panel
    /// y cerrar pastepad.
    ///
    /// Un apunte sin nada dentro se borra, como en las notas rapidas de
    /// Windows: abrir uno nuevo y no escribir no deja una tarjeta vacia.
    /// </summary>
    public void GuardarPizarra()
    {
        _esperaPizarra.Stop();

        if (_pizarra is null) return;

        var runs = Formato.Leer(PizarraTexto);
        string nombre = PizarraNombre.Text;

        if (Modelo.TextoDe(runs).Trim().Length == 0 && nombre.Trim().Length == 0)
        {
            Almacen.BorrarNota(_pizarra);
            _pizarra = null;
            _pizarraSucia = false;
            return;
        }

        if (!_pizarraSucia) return;
        _pizarraSucia = false;

        Almacen.CambiarNota(_pizarra, runs, Modelo.Sello(DateTimeOffset.Now), nombre);
    }

    /// <summary>
    /// Dos manejadores para lo mismo porque los dos controles no
    /// declaran el mismo evento: TextBox.TextChanged lleva
    /// TextChangedEventHandler y RichEditBox.TextChanged lleva
    /// RoutedEventHandler. No hay una firma que valga para los dos.
    /// </summary>
    void Pizarra_Cambio(object remitente, TextChangedEventArgs args) => PizarraCambio();

    void Pizarra_Cambio(object remitente, RoutedEventArgs args) => PizarraCambio();

    void PizarraCambio()
    {
        if (_callado || _pizarra is null) return;

        _pizarraSucia = true;

        // Se reinicia en cada tecla: guarda cuando se deja de escribir.
        _esperaPizarra.Stop();
        _esperaPizarra.Start();
    }

    void Pizarra_Volver(object remitente, RoutedEventArgs args) => CerrarPizarra();

    /// <summary>El fondo de la hoja, del color de la nota.</summary>
    void PintarHoja()
    {
        if (_pizarra is null) return;

        Hoja.Background = Estilo.Pincel(
            Estilo.ColorNota(ColoresNota.De(_pizarra)).Cuerpo);
    }

    /// <summary>Los colores de la nota y borrarla.</summary>
    void ArmarMenuPizarra()
    {
        MenuPizarra.Items.Clear();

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
                if (_pizarra is null) return;

                Almacen.CambiarColor(_pizarra, cual);
                PintarHoja();
            };

            MenuPizarra.Items.Add(item);
        }

        MenuPizarra.Items.Add(new MenuFlyoutSeparator());

        var borrar = new MenuFlyoutItem
        {
            Text = Textos.T("Borrar"),
            Foreground = Estilo.Pincel(Estilo.Rojo),
        };

        borrar.Click += async (_, _) => await BorrarPizarra();
        MenuPizarra.Items.Add(borrar);
    }

    async Task BorrarPizarra()
    {
        if (_pizarra is null) return;

        // Sin preguntar cuando no hay nada que perder.
        if (Formato.TextoPlano(PizarraTexto).Trim().Length > 0
            && !await Dialogos.Confirmar(
                Marco.XamlRoot,
                Textos.T("¿Borrar este apunte? Esto no se puede deshacer.")))
        {
            return;
        }

        _esperaPizarra.Stop();
        _pizarraSucia = false;

        Almacen.BorrarNota(_pizarra);
        _pizarra = null;

        Refrescar();
    }

    // ------------------------------------------------------- acciones

    async Task Nuevo()
    {
        if (_pestana == Notas)
        {
            // Nace vacia y se abre para escribir dentro. Si se deja sin
            // nada, GuardarPizarra la borra: no hay que preguntar ni deja
            // tarjetas vacias.
            var apunte = Modelo.CrearNota("", DateTimeOffset.Now);
            Almacen.AnadirNota(apunte);

            AbrirPizarra(apunte);
            return;
        }

        var snippet = await Dialogos.Texto(
            Marco.XamlRoot,
            Textos.T("Nuevo texto"),
            Almacen.Carpetas,
            _carpeta ?? Almacen.Carpetas.FirstOrDefault() ?? Config.CarpetaDef);

        if (snippet is null) return;

        Almacen.AnadirSnippet(snippet);

        _pestana = Guardados;
        App.Actual.RefrescarLista();
    }

    async Task AgregarLista()
    {
        string carpeta = _carpeta
            ?? Almacen.Carpetas.FirstOrDefault()
            ?? Config.CarpetaDef;

        var lineas = await Dialogos.Lista(Marco.XamlRoot, carpeta);
        if (lineas is null) return;

        foreach (var linea in lineas)
        {
            Almacen.AnadirSnippet(Modelo.CrearSnippet(linea, carpeta));
        }

        _pestana = Guardados;
        _carpeta = carpeta;

        App.Actual.RefrescarLista();
    }

    async Task Vaciar()
    {
        if (!await Dialogos.Confirmar(
                Marco.XamlRoot,
                Textos.T("¿Vaciar el historial? Los fijados se quedan.")))
        {
            return;
        }

        Almacen.VaciarHistorial();
        App.Actual.RefrescarLista();
    }

    async Task Editar(Fila fila)
    {
        if (fila.Dato is Nota apunte)
        {
            // Editar un apunte es abrirlo en la pizarra, igual que
            // pulsarlo. Dos formas de llegar al mismo sitio; lo que no
            // puede haber son dos editores distintos para lo mismo.
            AbrirPizarra(apunte);
            return;
        }

        if (fila.Dato is Snippet viejo)
        {
            var nuevo = await Dialogos.Texto(
                Marco.XamlRoot, Textos.T("Editar texto"), Almacen.Carpetas,
                viejo.Categoria, viejo);

            if (nuevo is null) return;

            Almacen.ReemplazarSnippet(viejo, nuevo);
            App.Actual.RefrescarLista();
            return;
        }

        // Una entrada del historial se edita guardandola: es lo que
        // hacia la version anterior con "Editar y guardar...".
        var guardado = await Dialogos.Texto(
            Marco.XamlRoot,
            Textos.T("Editar y guardar..."),
            Almacen.Carpetas,
            _carpeta ?? Almacen.Carpetas.FirstOrDefault() ?? Config.CarpetaDef,
            new Snippet { Runs = [Modelo.CrearFragmento(fila.Texto)] });

        if (guardado is null) return;

        Almacen.AnadirSnippet(guardado);

        _pestana = Guardados;
        App.Actual.RefrescarLista();
    }

    /// <summary>
    /// Pega la fila. Si es una plantilla con [[campos]], primero
    /// pregunta.
    ///
    /// Un enlace se pega como cualquier otra cosa. Hasta la 4.3.0 se
    /// abria en el navegador, y por aqui pasan los cuatro caminos que
    /// llevan a pegar —el clic, el Enter del buscador, y «Pegar» y
    /// «Pegar sin formato» del menu—, asi que un enlace no se podia
    /// pegar en ningun sitio: el elemento que dice «Pegar» abria Chrome.
    /// Copiar una direccion y no poder soltarla en ningun campo fue lo
    /// que lo destapo.
    ///
    /// Abrir sigue estando, pero donde no puede confundirse con pegar:
    /// «Abrir en el navegador», arriba del menu de la fila.
    /// </summary>
    /// <param name="abrirMarcador">
    /// Falso cuando la orden es pegar y nada mas. **Es lo que evita
    /// repetir el fallo de la 4.3.0**: por aqui pasan tambien «Pegar» y
    /// «Pegar sin formato» del menu, y si un marcador abriera el
    /// navegador tambien desde ahi, el elemento que dice «Pegar» no
    /// pegaria — que es exactamente lo que se arreglo en la 4.4.0.
    /// </param>
    async Task Usar(Fila fila, bool sinFormato = false, bool abrirMarcador = true)
    {
        // Un apunte no se pega nunca. Va lo primero y aqui dentro —y no
        // en el clic— para que valga tambien para el Enter del buscador
        // y para cualquier camino que llegue a usar una fila.
        if (fila.Dato is Nota apunte)
        {
            // En la pizarra, dentro del panel: se esconde con el y vuelve
            // abierta donde se dejo al llamarlo con el atajo.
            AbrirPizarra(apunte);
            return;
        }

        // El historial siempre pega, aunque lo copiado sea una direccion.
        // Copiar un enlace y no poder soltarlo en ningun campo fue el
        // fallo que arreglo la 4.4.0 y no se vuelve atras.
        if (fila.Dato is Entrada entrada)
        {
            App.Actual.Pegar(entrada);
            return;
        }

        if (fila.Dato is not Snippet snippet) return;

        // **Un marcador guardado si se abre.** Guardar una direccion como
        // marcador es decir «esto lo quiero visitar», no «esto lo quiero
        // escribir»; lo dijo el usuario con esas palabras. Copiarla sigue
        // estando, en el menu de tres puntos.
        //
        // Los dos casos son distintos y por eso conviven: lo que manda
        // aqui es el TIPO del guardado, no que el texto parezca un
        // enlace. Una direccion en el historial se pega, y un guardado
        // que el usuario cambie a Nota tambien — el tipo lo elige el.
        if (abrirMarcador && fila.Tipo == Tipos.Marcador)
        {
            App.Actual.AbrirEnlace(fila.Texto);
            return;
        }

        var campos = Modelo.CamposDe(fila.Texto);

        var runs = snippet.Runs;

        if (campos.Count > 0)
        {
            var valores = await Dialogos.Campos(Marco.XamlRoot, campos);
            if (valores is null) return;

            runs = Modelo.Rellenar(snippet.Runs, valores);
        }

        App.Actual.PegarFragmentos(runs, sinFormato);
    }

    // ------------------------------------------------------- teclado

    void Escape_Invoked(
        KeyboardAccelerator remitente, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;

        // Con una pantalla abierta, Escape la cierra, como hacia el cuadro
        // de dialogo: cerrar sin aceptar es cancelar.
        if (Capa.Abierta is { } capa)
        {
            capa.Hide();
            return;
        }

        if (_marcando)
        {
            AlternarMarcado();
            return;
        }

        Esconder();
    }

    /// <summary>
    /// Mientras esta puesto, cambiar el texto del buscador no refresca.
    /// Lo usa <see cref="Asomar"/> para vaciarlo sin pagar una
    /// reconstruccion de la lista que va a hacer ella misma acto seguido.
    /// </summary>
    bool _callado;

    void Buscador_TextChanged(object remitente, TextChangedEventArgs args)
    {
        if (_callado) return;

        // Se espera a que se deje de escribir: buscar «factura» eran siete
        // listas enteras rehechas, una por letra, y solo se miraba la
        // ultima.
        _esperaBusqueda.Stop();
        _esperaBusqueda.Start();
    }

    /// <summary>
    /// Si quedaba una busqueda por hacer, se hace ya. Lo usan las teclas
    /// que actuan sobre los resultados —Enter, bajar a la lista—: pulsadas
    /// antes de que venza la espera, actuarian sobre la lista de antes.
    /// </summary>
    void BuscarYa()
    {
        if (!_esperaBusqueda.IsRunning) return;

        _esperaBusqueda.Stop();
        Refrescar();
    }

    /// <summary>
    /// El buscador enmarcado en acento cuando tiene el foco. La caja es un
    /// Border aparte porque el TextBox va sin borde propio.
    /// </summary>
    void Buscador_Foco(object remitente, RoutedEventArgs args)
    {
        bool tiene = Buscador.FocusState != FocusState.Unfocused;

        MarcoBuscador.BorderBrush = tiene
            ? Estilo.Pincel(Estilo.ColorAcento.Color)
            : Estilo.Pincel(Estilo.Actual.Borde);
    }

    /// <summary>
    /// Escribir y pulsar Enter usa el primer resultado: es el camino
    /// rapido, y evita tener que soltar el teclado para el raton.
    /// </summary>
    async void Buscador_KeyDown(object remitente, KeyRoutedEventArgs args)
    {
        if (args.Key is VirtualKey.Enter or VirtualKey.Down) BuscarYa();

        switch (args.Key)
        {
            case VirtualKey.Enter when _filas.Count > 0:
                args.Handled = true;
                await Usar(_filas[0]);
                break;

            case VirtualKey.Down when _items.Count > 0:
                args.Handled = true;
                Lista.SelectedIndex = PrimeraFila();
                Lista.Focus(FocusState.Programmatic);
                break;
        }
    }

    int PrimeraFila()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i] is Fila) return i;
        }

        return -1;
    }

    /// <summary>
    /// El teclado de Win+V: Enter pega, Supr borra, y subir desde la
    /// primera tarjeta vuelve al buscador. Ctrl+P fija, que es la letra
    /// que usan para fijar casi todos los programas de Windows.
    /// </summary>
    async void Lista_KeyDown(object remitente, KeyRoutedEventArgs args)
    {
        if (Lista.SelectedItem is not Fila fila) return;

        bool ctrl = Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        switch (args.Key)
        {
            case VirtualKey.Enter:
                args.Handled = true;

                if (_marcando)
                {
                    if (!_marcados.Remove(fila.Dato)) _marcados.Add(fila.Dato);
                    fila.Marcada = _marcados.Contains(fila.Dato);
                    PintarAcciones();
                    return;
                }

                await Usar(fila);
                break;

            case VirtualKey.Delete when !_marcando:
                args.Handled = true;
                BorrarYSeguir(fila);
                break;

            case VirtualKey.P when ctrl && fila.Dato is Entrada entrada:
                args.Handled = true;
                Fijar(entrada);
                break;

            case VirtualKey.Up when Lista.SelectedIndex == PrimeraFila():
                args.Handled = true;
                Buscador.Focus(FocusState.Keyboard);
                break;
        }
    }

    /// <summary>
    /// Borra la tarjeta y deja elegida la que ocupa su sitio. Sin esto,
    /// borrar con Supr devolvia la seleccion a la primera tarjeta y habia
    /// que volver a bajar para seguir limpiando.
    /// </summary>
    void BorrarYSeguir(Fila fila)
    {
        int donde = Lista.SelectedIndex;

        Almacen.Borrar(fila.Dato);
        App.Actual.RefrescarLista();

        if (_items.Count == 0) return;

        int indice = Math.Min(donde, _items.Count - 1);

        // Si en ese sitio queda una cabecera de grupo, la de debajo.
        while (indice < _items.Count && _items[indice] is not Fila) indice++;
        if (indice >= _items.Count) indice = PrimeraFila();

        Lista.SelectedIndex = indice;
        Lista.Focus(FocusState.Keyboard);
    }

    /// <summary>
    /// Escribir con una tarjeta elegida lleva lo escrito al buscador, como
    /// en el menu Inicio. Hasta la 4.15.0, con el foco en la lista, las
    /// letras no hacian nada y habia que volver al buscador con el raton.
    /// </summary>
    void Lista_Caracter(UIElement remitente, CharacterReceivedRoutedEventArgs args)
    {
        if (_marcando || char.IsControl(args.Character)) return;

        args.Handled = true;

        // El foco antes de colocar el cursor: al recibirlo, la caja puede
        // dejar el texto seleccionado, y la tecla siguiente lo borraria.
        Buscador.Text += args.Character;
        Buscador.Focus(FocusState.Keyboard);
        Buscador.Select(Buscador.Text.Length, 0);
    }

    /// <summary>
    /// El clic derecho sobre una tarjeta, o la tecla de menu y Mayus+F10,
    /// abren el mismo menu que los tres puntos. Es lo que se espera de
    /// cualquier lista de Windows.
    ///
    /// Se busca el boton de tres puntos de esa tarjeta y se abre su menu,
    /// en vez de declarar un segundo menu igual: dos menus con lo mismo
    /// acaban siendo distintos el dia que se cambie uno.
    /// </summary>
    void Lista_Contexto(UIElement remitente, ContextRequestedEventArgs args)
    {
        var fila = (args.OriginalSource as FrameworkElement)?.DataContext as Fila
                   ?? Lista.SelectedItem as Fila;

        if (fila is null || _marcando) return;

        if (Lista.ContainerFromItem(fila) is not ListViewItem contenedor
            || contenedor.ContentTemplateRoot is not FrameworkElement raiz
            || raiz.FindName("BotonMenu") is not Button boton
            || boton.Flyout is not { } menu)
        {
            return;
        }

        args.Handled = true;

        Lista.SelectedItem = fila;
        menu.ShowAt(boton);
    }

    void Pestana_Invoked(
        KeyboardAccelerator remitente, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;

        // Con una pantalla abierta, cambiar de pestaña por debajo dejaria
        // la lista distinta de la que se dejo al volver.
        if (Capa.Abierta is not null) return;

        Cambiar(remitente.Key switch
        {
            VirtualKey.Number2 => Guardados,
            VirtualKey.Number3 => Notas,
            _ => Reciente,
        });
    }

    // --------------------------------------------------------- raton

    void Lista_SelectionChanged(object remitente, SelectionChangedEventArgs args)
    {
        foreach (var quitada in args.RemovedItems)
        {
            if (quitada is Fila f) f.Activa = false;
        }

        // Una cabecera de grupo no se selecciona: no hay nada que pegar.
        if (Lista.SelectedItem is Grupo)
        {
            Lista.SelectedItem = null;
            return;
        }

        if (Lista.SelectedItem is Fila fila) fila.Activa = true;
    }

    async void Lista_ItemClick(object remitente, ItemClickEventArgs args)
    {
        switch (args.ClickedItem)
        {
            // El unico sitio donde se pliega un grupo. La cabecera no
            // engancha ademas su propio Tapped: con los dos, el segundo
            // llegaba cuando el Refrescar del primero ya habia reciclado
            // el contenedor, leia el DataContext del grupo siguiente y
            // plegaba ese. Medido: un clic en "Marcadores" cerraba los
            // dos grupos y uno en "Notas" no hacia nada.
            case Grupo grupo:
                bool abierto = !GrupoAbierto(grupo.Clave);

                _grupos[grupo.Clave] = abierto;
                Almacen.PonerPref("grupo." + grupo.Clave, abierto);

                Refrescar();
                break;

            case Fila fila when _marcando:
                if (!_marcados.Remove(fila.Dato)) _marcados.Add(fila.Dato);
                fila.Marcada = _marcados.Contains(fila.Dato);
                PintarAcciones();
                break;

            case Fila fila:
                await Usar(fila);
                break;
        }
    }

    void Fila_Entra(object remitente, PointerRoutedEventArgs args)
    {
        if (remitente is FrameworkElement { DataContext: Fila fila })
            fila.Encima = true;
    }

    void Fila_Sale(object remitente, PointerRoutedEventArgs args)
    {
        if (remitente is FrameworkElement { DataContext: Fila fila })
            fila.Encima = false;
    }

    // ------------------------------------------- menu de tres puntos

    static Fila? DeMenu(object remitente) =>
        (remitente as FrameworkElement)?.DataContext as Fila;

    void Menu_Abrir(object remitente, RoutedEventArgs args)
    {
        if (DeMenu(remitente) is { } fila) App.Actual.AbrirEnlace(fila.Texto);
    }

    async void Menu_Pegar(object remitente, RoutedEventArgs args)
    {
        if (DeMenu(remitente) is { } fila)
            await Usar(fila, abrirMarcador: false);
    }

    async void Menu_PegarPlano(object remitente, RoutedEventArgs args)
    {
        if (DeMenu(remitente) is { } fila)
            await Usar(fila, sinFormato: true, abrirMarcador: false);
    }

    void Menu_Copiar(object remitente, RoutedEventArgs args)
    {
        if (DeMenu(remitente) is { } fila) App.Actual.CopiarSolo(fila.Dato);
    }

    void Menu_Fijar(object remitente, RoutedEventArgs args)
    {
        if (DeMenu(remitente) is { Dato: Entrada entrada }) Fijar(entrada);
    }

    /// <summary>La chincheta de la tarjeta.</summary>
    void Fila_Fijar(object remitente, RoutedEventArgs args)
    {
        if (DeMenu(remitente) is { Dato: Entrada entrada }) Fijar(entrada);
    }

    /// <summary>
    /// Fija o suelta, y deja elegida la misma entrada aunque haya cambiado
    /// de sitio: al fijarla sube arriba del todo, y perderla de vista
    /// justo despues de tocarla desorienta.
    /// </summary>
    void Fijar(Entrada entrada)
    {
        // Fijar es algo que el usuario hace a proposito, asi que se
        // escribe al disco en el acto y no con el volcado diferido.
        Almacen.Fijar(entrada);
        App.Actual.RefrescarLista();

        var misma = _filas.FirstOrDefault(f => ReferenceEquals(f.Dato, entrada));
        if (misma is not null) Lista.SelectedItem = misma;
    }

    async void Menu_Editar(object remitente, RoutedEventArgs args)
    {
        if (DeMenu(remitente) is { } fila) await Editar(fila);
    }

    void Menu_Borrar(object remitente, RoutedEventArgs args)
    {
        if (DeMenu(remitente) is not { } fila) return;

        Almacen.Borrar(fila.Dato);
        App.Actual.RefrescarLista();
    }

    // ------------------------------------------------------ cabecera

    void Pausa_Click(object remitente, RoutedEventArgs args)
    {
        Almacen.PonerPref("pausado", !Almacen.Pref("pausado", false));
        PintarPausa();
    }

    void Cerrar_Click(object remitente, RoutedEventArgs args) => Esconder();

    async void Apariencia_Click(object remitente, RoutedEventArgs args)
    {
        var antes = new Dialogos.Preferencias(
            Almacen.Pref("acento", Estilo.AcentoDef) ?? Estilo.AcentoDef,
            Almacen.Pref("tema", Estilo.TemaDef) ?? Estilo.TemaDef,
            Almacen.Pref("atajo", Config.AtajoDef) ?? Config.AtajoDef,
            ModoCarpetas,
            Almacen.Pref("idioma", Textos.IdiomaDef) ?? Textos.IdiomaDef,
            Almacen.Pref(Versiones.ClaveAvisar, Versiones.AvisarDef));

        var elegido = await Dialogos.Apariencia(Marco.XamlRoot, antes);
        if (elegido is null) return;

        Almacen.PonerPref("acento", elegido.Acento);
        Almacen.PonerPref("tema", elegido.Tema);
        Almacen.PonerPref("carpetas", elegido.Carpetas);
        Almacen.PonerPref("idioma", elegido.Idioma);
        Almacen.PonerPref(Versiones.ClaveAvisar, elegido.AvisarNovedades);

        Textos.Idioma = elegido.Idioma;

        if (elegido.Atajo != antes.Atajo)
        {
            Almacen.PonerPref("atajo", elegido.Atajo);

            if (!App.Actual.PonerAtajo(elegido.Atajo))
            {
                Avisar(Textos.T(
                    "%s ya lo usa otro programa. Se dejó el anterior.",
                    Config.Atajos.GetValueOrDefault(elegido.Atajo, elegido.Atajo)));

                Almacen.PonerPref("atajo", antes.Atajo);
                App.Actual.PonerAtajo(antes.Atajo);
            }
        }

        AplicarEstilo();
        Refrescar();
    }
}
