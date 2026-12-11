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
/// El panel, las carpetas de Guardados: el desplegable o las fichas, y
/// crear, renombrar, editar y borrar carpetas.
/// </summary>
public sealed partial class Panel : Window
{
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

        var fallidos = Almacen.CambiarCarpetas(
            cambios.Where(c => c.Quitada).Select(c => c.Nombre),
            cambios.Where(c => !c.Quitada).Select(c => (c.Nombre, c.Nuevo)));

        foreach (var nuevo in fallidos)
            Avisar(Textos.T("No se pudo renombrar: ya hay una carpeta %s.", nuevo));

        // La carpeta que se estaba viendo sigue a su nombre nuevo, o se
        // suelta si se quito.
        if (_carpeta is { } vista)
        {
            var suyo = cambios.FirstOrDefault(c => c.Nombre == vista);

            if (suyo is not null)
            {
                _carpeta = suyo.Quitada ? null
                    : fallidos.Contains(suyo.Nuevo) ? vista
                    : suyo.Nuevo;
            }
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
}
