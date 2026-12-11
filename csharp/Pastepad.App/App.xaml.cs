using Microsoft.UI.Xaml;
using Pastepad.App.Sistema;
using Pastepad.Nucleo;

namespace Pastepad.App;

/// <summary>
/// Coordina todo: el almacen, el buzon de Windows, la bandeja y el
/// panel. Es el unico sitio donde esas cuatro cosas se conocen.
/// </summary>
public partial class App : Application
{
    internal static App Actual => (App)Current;

    internal Almacen Almacen { get; private set; } = null!;
    internal Indice Indice { get; private set; } = null!;

    Buzon? _buzon;
    Bandeja? _bandeja;
    Cierre? _cierre;
    Panel? _panel;
    Timer? _volcado;
    Timer? _novedades;
    Timer? _limpieza;

    /// <summary>
    /// Cuanto tiene que pasar con el panel escondido para soltar la memoria
    /// que solo sirve mientras se usa. Lo bastante para no pagar la limpieza
    /// entre dos pegados seguidos, lo bastante poco para no tenerla ocupada
    /// toda la tarde.
    /// </summary>
    static readonly TimeSpan SinUsoParaLimpiar = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Cuanto se espera antes de la primera comprobacion de version, y
    /// cada cuanto despues.
    ///
    /// El retraso no es por prudencia: el arranque esta medido en ~420 ms
    /// y no se toca por una consulta a internet que nadie ha pedido y a
    /// nadie le corre prisa.
    /// </summary>
    static readonly TimeSpan PrimeraComprobacion = TimeSpan.FromSeconds(45);

    static readonly TimeSpan CadaDia = TimeSpan.FromHours(24);

    /// <summary>
    /// La ventana que tenia el foco cuando se pulso el atajo. Se guarda
    /// en ese instante y no despues: en cuanto el panel aparece, esta
    /// informacion ya se perdio.
    /// </summary>
    nint _ventanaPrevia;

    /// <summary>
    /// La ultima secuencia del portapapeles que escribimos nosotros. Sin
    /// esto, pegar volveria a meter en el historial lo que se acaba de
    /// pegar.
    /// </summary>
    uint _secuenciaPropia;

    uint _ultimaSecuencia;

    public App()
    {
        InitializeComponent();

        UnhandledException += (_, a) =>
        {
            Registro.Fallo("Application.UnhandledException", a.Exception);

            // No se marca como manejada: un fallo en el arbol de XAML que
            // no sabemos tratar no debe dejarse pasar en silencio.
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Almacen = new Almacen(
            Program.CarpetaDatos is { } carpeta ? Rutas.EnCarpeta(carpeta) : null,
            Registro.Fallo,
            Registro.Anotar);
        // Antes de que escriba nada. Si los archivos estan acabando en
        // otro sitio, lo que leemos no es lo del usuario y lo que
        // escribieramos tampoco iria donde el cree: mejor una sesion
        // inutil que uno de esos arranques en blanco que parecen «se
        // borro todo».
        if (Paquete.RutaDesviada(Almacen.Rutas.Carpeta) is { } real)
        {
            Registro.Anotar(
                $"ATENCION: se pidio la carpeta {Almacen.Rutas.Carpeta} y "
                + $"Windows la esta sirviendo desde {real}. Los archivos que "
                + "se ven NO son los del usuario. Sesion en solo lectura.");

            Almacen.Congelar(Textos.T(
                "pastepad se ha abierto dentro de otra aplicación y Windows "
              + "está desviando sus archivos, así que no ve tus datos reales. "
              + "Para no dañarlos, esta sesión no guardará nada. Ciérralo y "
              + "ábrelo desde el menú Inicio."));
        }

        Indice = new Indice(Almacen);

        // Antes de crear el panel: sus textos se resuelven al construirlo.
        Textos.Idioma = Almacen.Pref("idioma", Textos.IdiomaDef)
                        ?? Textos.IdiomaDef;

        _panel = new Panel();

        // Si los datos no se pudieron leer, el usuario tiene que
        // enterarse ahora y no cuando descubra que falta medio
        // historial. Se abre el panel a proposito: un aviso que nadie
        // mira no es un aviso.
        if (Almacen.Problema is not null)
        {
            Registro.Anotar("ARRANQUE DEGRADADO: " + Almacen.Problema);
            _panel.Avisar(Almacen.Problema);
            _panel.Asomar();
        }

        // El buzon se crea en el hilo de interfaz, que es donde
        // RegisterHotKey acepta el HWND y donde la bomba de WinUI
        // despacha sus mensajes.
        _buzon = new Buzon();
        _buzon.Atajo += AlAtajo;
        _buzon.Portapapeles += AlPortapapeles;
        _buzon.Mostrarse += () =>
        {
            // Abrir desde la bandeja o desde otra instancia no deja una
            // ventana a la que volver: la de delante es la barra de tareas.
            // Hasta la 4.18.0 se quedaba la del ultimo atajo, y pegar desde
            // aqui soltaba el texto en esa ventana —un chat de hace una
            // hora—. Sin ventana, se copia y se avisa de que se pegue a mano.
            _ventanaPrevia = 0;
            MostrarPanel();
        };
        _buzon.Salir += Cerrar;

        string atajo = Almacen.Pref("atajo", Config.AtajoDef) ?? Config.AtajoDef;

        bool suyo = _buzon.PonerAtajo(atajo);
        bool deFabrica = !suyo && _buzon.PonerAtajo(Config.AtajoDef);

        if (deFabrica)
            Registro.Anotar($"'{atajo}' no se pudo poner; se uso el de fabrica");

        _bandeja = new Bandeja(_buzon.Handle, "pastepad");

        // La escucha del cierre va aparte del buzon porque el buzon no
        // puede oirla: ver el comentario de Cierre.cs. Y el registro para
        // que nos reabran va aqui, no antes, para que la linea del log
        // salga despues de la del arranque.
        _cierre = new Cierre();
        _cierre.Volcar += () =>
        {
            // Lo que haya a medio escribir en la pizarra, antes que nada:
            // apagando, puede no haber otra ocasion.
            _panel?.GuardarPizarra();
            Almacen.Volcar(forzar: true);
        };
        _cierre.Terminar += Cerrar;

        Cierre.PedirQueNosReabran();

        AplicarAutoarranque();

        _ultimaSecuencia = Portapapeles.Secuencia();

        // El historial se vuelca cada pocos segundos en vez de en cada
        // copia: escribir el JSON entero costaba 7,8 ms y mas de un mega
        // por cada Ctrl+C.
        //
        // Y solo cuando hay algo que volcar. Hasta la 4.15.0 el temporizador
        // saltaba cada 3 s para siempre, despertando al programa aunque
        // nadie copiara nada en horas; ahora se arma con cada copia y se
        // queda quieto el resto del tiempo.
        _volcado = new Timer(
            _ => _panel?.DispatcherQueue.TryEnqueue(AlVolcar),
            null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        // Se arma al esconder el panel y se desarma al volver a abrirlo.
        _limpieza = new Timer(
            _ => _panel?.DispatcherQueue.TryEnqueue(Limpiar),
            null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        _panel.Escondido += () =>
            _limpieza?.Change(SinUsoParaLimpiar, Timeout.InfiniteTimeSpan);

        // Si lo que fallo es el ATAJO, el aviso no puede vivir solo en el
        // panel: el panel se abre con el atajo. Quien tiene el problema
        // es exactamente quien no puede llegar al mensaje que se lo
        // explica, y desde fuera eso se ve como «esta arrancado y no
        // hace nada».
        //
        // Paso en una maquina de trabajo, donde otro programa ya tenia
        // cogido el Ctrl+Q: la tecla se le colaba al programa de delante
        // —que es la señal de que pastepad no la registro— y no habia
        // forma de enterarse. El globo de la bandeja si llega, y el
        // propio icono es el camino para abrir el panel y cambiarlo.
        if (_buzon.Problema is not null) _panel.Avisar(_buzon.Problema);

        // **El caso peor no es quedarse sin atajo: es cambiarlo sin
        // decirlo.** Cuando el atajo del usuario esta cogido por otro
        // programa, pastepad cae al de fabrica y hasta ahora se quedaba
        // tan ancho — sin Problema que enseñar, porque el de fabrica si
        // habia entrado—. El usuario sigue pulsando el suyo para siempre,
        // no pasa nada, y encima la tecla se le cuela al programa que
        // tenga delante, que es la señal de que pastepad no la recibio.
        //
        // Pasa en maquinas de trabajo, donde hay mas programas peleando
        // por las combinaciones. Y no se puede avisar solo en el panel:
        // el panel se abre con el atajo.
        if (deFabrica)
        {
            _bandeja?.Avisar(
                Textos.T("Tu atajo estaba ocupado"),
                Textos.T("Otro programa ya usa %s, así que pastepad está "
                       + "usando %s. Haz clic en este icono para abrir el "
                       + "panel y elegir otro.",
                    Config.Legible(atajo), Config.Legible(Config.AtajoDef)));
        }
        else if (!suyo)
        {
            _bandeja?.Avisar(
                Textos.T("pastepad se ha quedado sin atajo"),
                Textos.T("Ninguna de las combinaciones se pudo registrar. "
                       + "Haz clic en este icono para abrir el panel y "
                       + "elegir otra."));
        }

        // Todo lo que toca el almacen va por el hilo de interfaz, que es
        // desde donde se toca en todos los demas sitios. Lo unico que
        // sale de ahi es la peticion, que se espera con await.
        _novedades = new Timer(
            _ => _panel?.DispatcherQueue.TryEnqueue(async () =>
                await ComprobarNovedades()),
            null, PrimeraComprobacion, CadaDia);

        // Lo ultimo del arranque, y solo si no hemos tenido que enseñar
        // el panel ya: si el almacen venia roto esta abierto delante del
        // usuario, y moverlo a -32000 seria hacerlo desaparecer.
        if (!_panel.EstaVisible) _panel.Calentar();

        // Cuanto tarda en estar listo, desde la primera linea de Main.
        // En caliente sale una cosa y en frio otra muy distinta: el
        // arranque en frio de verdad son 476 archivos que nadie ha
        // tocado todavia, y solo se mide reiniciando la maquina y
        // leyendo esta linea.
        Registro.Anotar(string.Format(
            "listo en {0:F0} ms",
            System.Diagnostics.Stopwatch
                .GetElapsedTime(Program.Arranque).TotalMilliseconds));
    }

    /// <summary>
    /// Arrancar con Windows, segun la preferencia del usuario. La decide
    /// la aplicacion en cada arranque y nadie mas: el instalador ya no
    /// escribe en HKCU\...\Run.
    ///
    /// Se reescribe siempre, exista ya o no. Esa es la forma de corregir
    /// una ruta vieja, y con instalador de por medio pasa de verdad:
    /// quien tuviera la version anterior en %LOCALAPPDATA%\pastepad y
    /// ponga la nueva en \Programs\pastepad se queda con la entrada
    /// apuntando a un ejecutable que ya no esta. La version anterior
    /// tenia el mismo problema y se resolvia a mano — "si mueves la
    /// carpeta, abrelo una vez desde el sitio nuevo".
    /// </summary>
    void AplicarAutoarranque()
    {
        // --datos existe para probar sin tocar lo del usuario, y hasta la
        // 4.2.0 no lo cumplia: aislaba los datos pero reescribia igual la
        // entrada del registro, dejando el autoarranque apuntando a una
        // compilacion de pruebas que manana ya no esta. Paso dos veces en
        // una misma sesion.
        //
        // El registro es de la instalacion de verdad. Una sesion con
        // --datos no tiene nada que decir ahi.
        if (Program.CarpetaDatos is not null)
        {
            Registro.Anotar("sesion con --datos: no se toca el autoarranque");
            return;
        }

        string preferencia =
            Almacen.Pref(Autoarranque.Clave, Autoarranque.PorDefecto)
            ?? Autoarranque.PorDefecto;

        bool quiere = Autoarranque.Quiere(preferencia);

        // La tarea programada, en un hilo de fondo y sin esperarla: lanza
        // schtasks, que cuesta mas que todo el arranque junto. Nada de lo
        // que viene detras depende de ella.
        _ = Task.Run(() => Arranque.AsegurarTarea(quiere));

        // El valor que habia, para poder decir de que a que. Se lee y se
        // vuelve a leer despues de escribir en vez de componer la ruta a
        // mano: asi los dos lados se comparan en el mismo formato, con
        // las comillas que Windows guarda.
        string? antes = Arranque.ValorActual();

        if (quiere)
        {
            Arranque.Poner(true);

            string ahora = Arranque.ValorActual()
                           ?? Environment.ProcessPath
                           ?? "(ruta desconocida)";

            // Reescribir la entrada de otro programa no puede pasar sin
            // dejar rastro: quien lo mire despues tiene derecho a saber
            // que habia antes y cuando cambio.
            Registro.Anotar(
                antes is null
                    ? $"arranque con Windows: registrado en {ahora}"
                    : antes == ahora
                        ? $"arranque con Windows: ya estaba puesto en {ahora}"
                        : $"arranque con Windows: se ha reescrito de {antes} a {ahora}");

            return;
        }

        if (antes is not null)
        {
            Arranque.Poner(false);

            // Con el valor que tenia: si el usuario cambia de idea, ahi
            // esta lo que habia que devolver.
            Registro.Anotar(
                $"arranque con Windows: quitado ({Autoarranque.Clave}"
                + $"='{preferencia}'); apuntaba a {antes}");

            return;
        }

        Registro.Anotar(
            $"arranque con Windows: no se registra ({Autoarranque.Clave}"
            + $"='{preferencia}')");
    }

    // ------------------------------------------------------- el atajo

    void AlAtajo()
    {
        // Lo primero de todo, antes de tocar ninguna ventana.
        _ventanaPrevia = Foco.VentanaActiva();

        if (_panel is null) return;

        if (_panel.EstaVisible)
        {
            _panel.Esconder();
            return;
        }

        // El camino entero, en tres trozos, porque hasta ahora solo se
        // medía el de en medio —«panel en 25 ms»— y el usuario decía que
        // tardaba. Los dos que faltaban son justo donde puede estar:
        //
        //   cola     lo que la pulsacion espero a que la recogieramos.
        //            Si el proceso lleva diez minutos parado y Windows lo
        //            ha echado de la memoria o lo ha frenado por estar en
        //            segundo plano, el retraso aparece aqui y en ningun
        //            otro sitio.
        //   asomar   lo de siempre: pedir la ventana y darle el foco.
        //   dibujo   desde que Asomar vuelve hasta que hay pixeles. Show()
        //            no espera al primer fotograma.
        //
        // Y al lado, cuanto llevaba el programa sin hacer nada. Sin ese
        // dato las cifras no se pueden agrupar en «recien usado» y «diez
        // minutos parado», que es la comparacion que hace falta.
        int cola = _buzon?.EsperaDelAtajo ?? 0;
        var parado = System.Diagnostics.Stopwatch.GetElapsedTime(_ultimaActividad);
        var sinAbrir = System.Diagnostics.Stopwatch.GetElapsedTime(_ultimaApertura);

        long marca = System.Diagnostics.Stopwatch.GetTimestamp();

        MostrarPanel();

        double asomar = System.Diagnostics.Stopwatch
            .GetElapsedTime(marca).TotalMilliseconds;

        _panel.AlPrimerFotograma(() =>
        {
            Registro.Anotar(string.Format(
                "panel: cola {0} ms + asomar {1:F1} ms + dibujo {2:F1} ms "
                + "= {3:F1} ms ({4:F1} min sin abrirlo, {5:F1} min sin nada)",
                cola,
                asomar,
                System.Diagnostics.Stopwatch.GetElapsedTime(marca).TotalMilliseconds
                    - asomar,
                cola + System.Diagnostics.Stopwatch
                    .GetElapsedTime(marca).TotalMilliseconds,

                // El primero es el que predice si va a tardar; el segundo
                // se queda porque distingue «frio» de «ademas dormido».
                sinAbrir.TotalMinutes,
                parado.TotalMinutes));

            // Solo en la primera apertura del proceso, que es la unica
            // en la que se ha visto la cabecera sin pintar.
            if (_panel?.Diagnostico() is { } detalle) Registro.Anotar(detalle);
        });

        Actividad();
        _ultimaApertura = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    /// <summary>
    /// Cuando el programa hizo algo por ultima vez. Lo mueven el atajo y
    /// cada copia: son las dos cosas que lo despiertan.
    /// </summary>
    long _ultimaActividad = System.Diagnostics.Stopwatch.GetTimestamp();

    /// <summary>
    /// Cuando se abrio el panel por ultima vez, que **no es lo mismo** y
    /// es lo que de verdad predice si va a tardar.
    ///
    /// Se separo al leer el log de la maquina del usuario: una apertura
    /// decia «llevaba 0,5 min parado» y entre ella y la anterior habia
    /// ocho minutos de reloj. Habia estado copiando mientras trabajaba, y
    /// cada copia reiniciaba el contador — pero capturar una copia es
    /// barato y no mantiene caliente nada de lo que dibuja el panel. La
    /// cifra decia «recien usado» de algo que llevaba ocho minutos frio,
    /// y con ella la lentitud que el usuario nota era invisible.
    /// </summary>
    long _ultimaApertura = System.Diagnostics.Stopwatch.GetTimestamp();

    void Actividad() =>
        _ultimaActividad = System.Diagnostics.Stopwatch.GetTimestamp();

    void MostrarPanel()
    {
        // Se va a usar: la limpieza pendiente ya no toca.
        _limpieza?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        _panel?.Asomar();
    }

    /// <summary>
    /// Suelta lo que solo sirve mientras se usa el panel y le devuelve a
    /// Windows la memoria que sobra.
    ///
    /// Lo que se suelta es cache, no datos: el indice del buscador —una
    /// copia normalizada de cada texto— se rehace en la siguiente busqueda,
    /// y las tarjetas ya se soltaron al esconder el panel. Despues, una
    /// recogida que compacta y devuelve la memoria libre: sin ella, lo que
    /// queda de convertir una captura grande a PNG —hasta 33 MB de pixeles—
    /// seguia reservado por el proceso aunque ya no lo usara nadie.
    ///
    /// No se recorta el conjunto de trabajo a la fuerza: eso obligaria a
    /// Windows a volver a cargar de disco el codigo del panel en la
    /// siguiente pulsacion del atajo, y abrirlo tiene que ser inmediato.
    /// </summary>
    void Limpiar()
    {
        if (_panel is { EstaVisible: true }) return;

        long antes = GC.GetTotalMemory(forceFullCollection: false);

        Indice.Vaciar();

        System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
            System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive,
                   blocking: true, compacting: true);

        long despues = GC.GetTotalMemory(forceFullCollection: false);

        Registro.Anotar(string.Format(
            "limpieza tras {0:F0} min sin usar el panel: memoria de .NET de {1} a {2}",
            SinUsoParaLimpiar.TotalMinutes,
            Imagenes.Legible(antes),
            Imagenes.Legible(despues)));
    }

    // -------------------------------------------------------- el cierre

    bool _cerrando;

    void Cerrar()
    {
        // Ya no lo pide solo la bandeja: tambien el Restart Manager, y
        // ese puede mandar WM_ENDSESSION y despues WM_CLOSE. Entrar dos
        // veces desecharia dos veces y volcaria sobre un almacen a medio
        // soltar.
        if (_cerrando) return;
        _cerrando = true;

        Registro.Anotar("cerrando");

        _panel?.GuardarPizarra();

        Almacen.Volcar(forzar: true);

        _volcado?.Dispose();
        _novedades?.Dispose();
        _limpieza?.Dispose();
        _bandeja?.Dispose();
        _cierre?.Dispose();
        _buzon?.Dispose();

        Exit();
    }
}
