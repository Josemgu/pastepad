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
/// El panel, la pizarra: el apunte abierto dentro del panel, como se
/// guarda y como vuelve al llamar al panel con el atajo.
/// </summary>
public sealed partial class Panel : Window
{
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
    /// <param name="alSalir">
    /// Falso solo en el guardado automatico de mientras se escribe, que
    /// nunca borra: ver <see cref="ReglasPanel.QueHacerConApunte"/>.
    /// </param>
    public void GuardarPizarra(bool alSalir = true)
    {
        _esperaPizarra.Stop();

        if (_pizarra is null) return;

        var runs = Formato.Leer(PizarraTexto);
        string nombre = PizarraNombre.Text;

        switch (ReglasPanel.QueHacerConApunte(
                    Modelo.TextoDe(runs), nombre, _pizarraSucia, alSalir))
        {
            case ReglasPanel.AlGuardar.Borrar:
                Almacen.BorrarNota(_pizarra);
                _pizarra = null;
                break;

            case ReglasPanel.AlGuardar.Guardar:
                if (!Almacen.CambiarNota(
                        _pizarra, runs, Modelo.Sello(DateTimeOffset.Now), nombre))
                {
                    // Ya no esta en el almacen: se borro por otro camino.
                    // Que quede escrito, porque lo de la caja no se guardo.
                    Registro.Anotar("el apunte de la pizarra ya no existia; no se guardo");
                    _pizarra = null;
                }
                break;
        }

        _pizarraSucia = false;
    }

    /// <summary>
    /// Suelta la pizarra si su apunte ya no esta en el almacen. Se puede
    /// borrar desde la lista mientras esta abierta —buscando, con el menu,
    /// con Supr o marcando varios— y la pizarra seguia escribiendo en una
    /// nota que ya no existia: todo lo que se tecleaba ahi se perdia.
    /// </summary>
    void SoltarPizarraSiYaNoEsta()
    {
        if (_pizarra is null || Almacen.Notas.Contains(_pizarra)) return;

        _esperaPizarra.Stop();
        _pizarraSucia = false;
        _pizarra = null;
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
}
