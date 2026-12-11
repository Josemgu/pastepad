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
/// El panel, el teclado: Escape, el buscador, las flechas, Enter, Supr,
/// Ctrl+P, Ctrl+1/2/3 y el menu contextual.
/// </summary>
public sealed partial class Panel : Window
{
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
            // La tarjeta elegida, que es la que se ve marcada. No la primera
            // de _filas: esa va en el orden del almacen, y en Guardados la
            // lista va agrupada y con grupos plegados, asi que se pegaba
            // un texto que ni siquiera estaba a la vista.
            case VirtualKey.Enter when TarjetaElegida() is { } elegida:
                args.Handled = true;
                await Usar(elegida);
                break;

            case VirtualKey.Down when _items.Count > 0:
                args.Handled = true;
                Lista.SelectedIndex = PrimeraFila();
                Lista.Focus(FocusState.Programmatic);
                break;
        }
    }

    int PrimeraFila() => ReglasPanel.PrimeraTarjeta(QueEsTarjeta());

    /// <summary>La elegida, o la primera a la vista si no hay ninguna.</summary>
    Fila? TarjetaElegida() =>
        Lista.SelectedItem as Fila ?? _items.OfType<Fila>().FirstOrDefault();

    /// <summary>Que puestos de la lista son tarjetas y cuales cabeceras.</summary>
    List<bool> QueEsTarjeta() => [.. _items.Select(i => i is Fila)];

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

        int indice = ReglasPanel.TrasBorrar(QueEsTarjeta(), donde);
        if (indice < 0) return;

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
}
