using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Pastepad.Nucleo;

namespace Pastepad.App;

/// <summary>
/// El panel, lo que hace el usuario con lo que ve: las acciones junto al
/// titulo de la seccion, la seleccion multiple, y crear, editar, pegar o
/// abrir lo de una tarjeta.
/// </summary>
public sealed partial class Panel : Window
{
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
        bool reciente = !_marcando && _pestana == Reciente;
        bool guardados = !_marcando && _pestana == Guardados;
        bool notas = !_marcando && _pestana == Notas;

        Mostrar(AccionTodos, _marcando);
        Mostrar(AccionBorrarMarcados, _marcando);
        Mostrar(AccionCancelar, _marcando);
        Mostrar(AccionSeleccionar, reciente || notas);
        Mostrar(AccionNuevo, guardados);
        Mostrar(AccionMas, guardados);
        Mostrar(AccionApunte, notas);
        Mostrar(AccionBorrarTodo, reciente);

        if (_marcando)
            AccionBorrarMarcados.Content = Textos.T("Borrar (%d)", _marcados.Count);
    }

    static void Mostrar(UIElement control, bool si) =>
        control.Visibility = si ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Los textos de las acciones, en el idioma elegido. Va aparte de
    /// <see cref="PintarAcciones"/> porque solo cambian al cambiar el
    /// idioma, no al cambiar de pestaña.
    /// </summary>
    void TraducirAcciones()
    {
        AccionTodos.Content = Textos.T("Todos");
        AccionCancelar.Content = Textos.T("Cancelar");
        AccionSeleccionar.Content = Textos.T("Seleccionar");
        AccionNuevo.Content = "+ " + Textos.T("Nuevo");
        AccionApunte.Content = "+ " + Textos.T("Apunte nuevo");
        AccionBorrarTodo.Content = Textos.T("Borrar todo");

        OpcionNuevaCarpeta.Text = Textos.T("Nueva carpeta...");
        OpcionLista.Text = Textos.T("Agregar una lista");
        OpcionSeleccionar.Text = Textos.T("Seleccionar");

        Rotular(AccionMas, Textos.T("Más opciones"));
    }

    /// <summary>
    /// Pone el acento a las acciones de texto. Va por los recursos del
    /// propio boton porque la plantilla de Button cambia el color de la
    /// letra al pasar el raton, y se volvia gris del sistema. Solo hace
    /// falta al arrancar y al cambiar acento o tema, no en cada refresco.
    /// </summary>
    void VestirEnlaces()
    {
        var acento = Estilo.Pincel(Estilo.ColorAcento.Color);
        var rojo = Estilo.Pincel(Estilo.Rojo);
        var encima = Estilo.Pincel(Estilo.Actual.Hover);
        var pulsado = Estilo.Pincel(Estilo.Actual.Borde);

        foreach (var b in new[] { AccionTodos, AccionCancelar, AccionSeleccionar,
                                  AccionNuevo, AccionApunte, AccionBorrarTodo })
            Vestir(b, acento, encima, pulsado);

        Vestir(AccionBorrarMarcados, rojo, encima, pulsado);
    }

    static void Vestir(Button b, Brush tinta, Brush encima, Brush pulsado)
    {
        b.Foreground = tinta;
        b.Resources["ButtonForeground"] = tinta;
        b.Resources["ButtonForegroundPointerOver"] = tinta;
        b.Resources["ButtonForegroundPressed"] = tinta;
        b.Resources["ButtonBackgroundPointerOver"] = encima;
        b.Resources["ButtonBackgroundPressed"] = pulsado;
    }

    void Accion_Todos(object remitente, RoutedEventArgs e) => MarcarTodos();

    async void Accion_BorrarMarcados(object remitente, RoutedEventArgs e) =>
        await BorrarMarcados();

    void Accion_Seleccionar(object remitente, RoutedEventArgs e) => AlternarMarcado();

    async void Accion_Nuevo(object remitente, RoutedEventArgs e) => await Nuevo();

    async void Accion_BorrarTodo(object remitente, RoutedEventArgs e) => await Vaciar();

    async void Opcion_NuevaCarpeta(object remitente, RoutedEventArgs e) =>
        await NuevaCarpeta();

    async void Opcion_Lista(object remitente, RoutedEventArgs e) => await AgregarLista();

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
}
