using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pastepad.App;

/// <summary>
/// Una pantalla del panel que tapa la lista mientras dura: Nuevo texto,
/// Apariencia, las carpetas y las confirmaciones.
///
/// Hasta la 4.17.0 eran ContentDialog, y el usuario lo describio tal
/// cual: «se ve como un cuadro dentro de otro cuadro», y con el abierto el
/// panel «no se puede achicar ni agrandar». Las dos cosas son de como es
/// ContentDialog: se pinta como caja flotante con su sombra encima de la
/// ventana, y su tamaño se fija al abrirse, asi que al estirar el panel el
/// cuadro se quedaba como estaba.
///
/// Esto es una rejilla mas del panel, debajo de la cabecera y de borde a
/// borde: crece y encoge con el, y se lee como una pantalla del programa y
/// no como un aviso encima. Se usa como se usaba el dialogo —ShowAsync y
/// Hide, Opened— para que los diez dialogos no cambien por dentro.
/// </summary>
internal sealed class Capa
{
    /// <summary>
    /// Donde se pintan. Lo pone el panel al construirse: es la unica
    /// ventana de la aplicacion.
    /// </summary>
    public static Grid? Anfitrion { get; set; }

    /// <summary>
    /// Las que estan abiertas, la ultima encima. Un dialogo puede abrir
    /// otro —confirmar algo desde dentro de un editor— y al cerrar el de
    /// arriba tiene que volver el de debajo tal cual estaba.
    /// </summary>
    static readonly List<Capa> _abiertas = [];

    /// <summary>La que se esta viendo, o null si se ve la lista.</summary>
    public static Capa? Abierta => _abiertas.Count > 0 ? _abiertas[^1] : null;

    readonly UIElement _contenido;
    readonly TaskCompletionSource _fin = new();

    /// <summary>Ya esta en pantalla y medida: es cuando se puede dar foco.</summary>
    public event EventHandler? Opened;

    public Capa(UIElement contenido) => _contenido = contenido;

    public Task ShowAsync()
    {
        if (Anfitrion is not { } anfitrion)
        {
            // Sin panel no hay donde enseñarlo. No deberia pasar nunca; si
            // pasa, se cancela en vez de dejar al que espera colgado.
            Registro.Anotar("se pidio una pantalla sin panel donde ponerla");
            _fin.TrySetResult();
            return _fin.Task;
        }

        _abiertas.Add(this);
        Poner(anfitrion, _contenido);

        // Despues de que el contenido entre en el arbol y se mida: el foco
        // y la carga del editor de texto lo necesitan, igual que con el
        // Opened de ContentDialog.
        anfitrion.DispatcherQueue.TryEnqueue(
            Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            () => Opened?.Invoke(this, EventArgs.Empty));

        return _fin.Task;
    }

    /// <summary>
    /// Cierra esta pantalla. Si debajo habia otra, vuelve esa; si no, la
    /// lista. Lo que devuelva el dialogo lo decide el, como antes: cerrar
    /// sin haber aceptado es cancelar.
    /// </summary>
    public void Hide()
    {
        if (!_abiertas.Remove(this)) return;

        if (Anfitrion is { } anfitrion)
        {
            if (Abierta is { } debajo) Poner(anfitrion, debajo._contenido);
            else Quitar(anfitrion);
        }

        _fin.TrySetResult();
    }

    static void Poner(Grid anfitrion, UIElement contenido)
    {
        anfitrion.Children.Clear();
        anfitrion.Children.Add(contenido);
        anfitrion.Visibility = Visibility.Visible;
    }

    static void Quitar(Grid anfitrion)
    {
        anfitrion.Children.Clear();
        anfitrion.Visibility = Visibility.Collapsed;
    }
}
