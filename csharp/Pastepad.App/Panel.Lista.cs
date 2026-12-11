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
/// El panel, la lista: como se rehace con lo que hay en el almacen, los
/// grupos de Guardados, las pestañas, el raton sobre las tarjetas y el menu
/// de tres puntos de cada una.
/// </summary>
public sealed partial class Panel : Window
{
    // ---------------------------------------------------------- lista

    /// <summary>Rehace la lista con lo que haya en el almacen.</summary>
    public void Refrescar()
    {
        string consulta = (Buscador?.Text ?? "").Trim();

        // Cualquier borrado acaba en un refresco: es el sitio donde enterarse
        // de que el apunte abierto se fue.
        SoltarPizarraSiYaNoEsta();

        // Que se ve y en que orden lo deciden las reglas del nucleo, que
        // tienen sus pruebas; aqui solo se convierte en tarjetas.
        var vista = ReglasPanel.QueVista(_pestana, consulta);

        _items = [];
        _filas.Clear();

        foreach (var dato in ReglasPanel.Contenido(
                     Almacen, App.Actual.Indice, vista, consulta, _carpeta))
        {
            _filas.Add(new Fila(dato, _compacta));
        }

        var (vacio, iconoVacio) = vista switch
        {
            ReglasPanel.Vista.BuscarApuntes =>
                (Textos.T("Ningún apunte coincide"), Estilo.Iconos.Buscar),
            ReglasPanel.Vista.BuscarTodo =>
                (Textos.T("Nada coincide con esa búsqueda"), Estilo.Iconos.Buscar),
            ReglasPanel.Vista.Guardados =>
                (Textos.T("Vacío. Usa Nuevo para guardar un texto"), Estilo.Iconos.CarpetaAbierta),
            ReglasPanel.Vista.Apuntes =>
                (Textos.T("Vacío. Usa Nuevo para escribir un apunte"), Estilo.Iconos.Nota),
            _ =>
                (Textos.T("Copia algo y aparecerá aquí"), Estilo.Iconos.Portapapeles),
        };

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

            if (vista == ReglasPanel.Vista.Guardados)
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
        foreach (var grupo in ReglasPanel.Agrupar(_filas, f => f.Tipo, GrupoAbierto))
        {
            if (grupo.ConCabecera)
            {
                _items.Add(new Grupo(
                    grupo.Clave, EtiquetaGrupo(grupo.Tipo), grupo.Cuantos,
                    grupo.Abierto, Fila.IconoDe(grupo.Tipo, Estilo.Iconos.Nota)));
            }

            _items.AddRange(grupo.Visibles);
        }
    }

    /// <summary>
    /// «Textos» y no «Notas» desde la 4.11.0. El tipo se sigue llamando
    /// nota por dentro y en el archivo —cambiar eso obligaria a reescribir
    /// snippets.json de todo el mundo— pero en pantalla ya no puede
    /// llamarse igual que la pestaña de los apuntes, que es otra cosa y no
    /// se pega.
    /// </summary>
    static string EtiquetaGrupo(string tipo) => Textos.T(tipo switch
    {
        Tipos.Marcador => "Marcadores",
        Tipos.Plantilla => "Plantillas",
        Tipos.Correo => "Correos",
        Tipos.Prompt => "Prompts IA",
        _ => "Textos",
    });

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
}
