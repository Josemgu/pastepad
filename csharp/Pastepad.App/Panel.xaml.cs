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
    const string Reciente = ReglasPanel.Reciente;
    const string Guardados = ReglasPanel.Guardados;

    /// <summary>
    /// El bloc. Es la unica pestaña donde nada se pega: se escribe, se
    /// lee y se borra.
    /// </summary>
    const string Notas = ReglasPanel.Notas;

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
        _esperaPizarra.Tick += (_, _) => GuardarPizarra(alSalir: false);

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

        // Con una pantalla abierta —Nuevo texto, Apariencia— el foco se
        // queda en ella. Llevarlo al buscador, que esta debajo tapado, hacia
        // que lo que se escribiera fuera a parar ahi sin verse, y un Enter
        // pegaba la primera tarjeta con la pantalla todavia delante.
        if (Capa.Abierta is not null) return;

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

        // Una busqueda a medio esperar no puede rehacer la lista con el
        // panel ya escondido: volveria a cargar las tarjetas y las
        // miniaturas que se sueltan justo debajo.
        _esperaBusqueda.Stop();

        AppWindow.Hide();

        // Cerrar el panel da el aviso por leido. La novedad de version no
        // se toca aqui: esa se guarda aparte y vuelve hasta que se mire.
        _avisoPendiente = null;

        Aviso.Visibility = Visibility.Collapsed;
        AvisoAccion.Visibility = Visibility.Collapsed;

        // El modo seleccion no sobrevive al cierre: volver y encontrarse
        // las casillas puestas de la vez anterior desconcierta. Salvo con
        // una pantalla abierta, que puede ser justo la de «¿Borrar los
        // marcados?»: vaciarlos ahi dejaba ese «Sí» sin nada que borrar.
        if (_marcando && Capa.Abierta is null)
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

    // ------------------------------------------------------ cabecera

    void Pausa_Click(object remitente, RoutedEventArgs args)
    {
        Almacen.PonerPref("pausado", !Almacen.Pref("pausado", false));
        PintarPausa();
    }

    void Cerrar_Click(object remitente, RoutedEventArgs args) => Esconder();

    async void Apariencia_Click(object remitente, RoutedEventArgs args)
    {
        // La cabecera queda a la vista con una pantalla abierta. Abrir
        // Apariencia encima de otra Apariencia dejaba dos con los mismos
        // valores de partida, y aplicar la de debajo deshacia la de arriba.
        if (Capa.Abierta is not null) return;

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
