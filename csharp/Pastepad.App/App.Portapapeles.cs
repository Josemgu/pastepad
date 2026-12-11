using Microsoft.UI.Xaml;
using Pastepad.App.Sistema;
using Pastepad.Nucleo;

namespace Pastepad.App;

/// <summary>
/// La aplicacion, la captura: lo que se copia entra en el historial —el
/// texto tal cual, las imagenes en PNG y sin repetir—, cuando se escribe al
/// disco y cuando se suelta la memoria.
/// </summary>
public partial class App : Application
{
    // -------------------------------------------------- el portapapeles

    /// <summary>Cuantas veces se ha vuelto a intentar leer la copia de ahora.</summary>
    int _reintentosLectura;

    /// <summary>
    /// Para volver a leer una copia que no se pudo leer porque otro
    /// programa tenia el portapapeles abierto.
    /// </summary>
    Microsoft.UI.Dispatching.DispatcherQueueTimer? _reintento;

    void AlPortapapeles()
    {
        uint secuencia = Portapapeles.Secuencia();

        // WM_CLIPBOARDUPDATE no llega una vez por copia sino una por
        // cada sesion que abre quien copia: PowerShell dispara tres.
        // El contador de Windows es lo que distingue una copia de
        // verdad de un aviso repetido.
        if (secuencia == _ultimaSecuencia) return;
        _ultimaSecuencia = secuencia;

        // Una copia tambien despierta al programa: si el usuario copio
        // hace diez segundos, no llevaba diez minutos parado por mucho
        // que no haya tocado el atajo.
        Actividad();

        // Lo que acabamos de poner nosotros para pegarlo no se reanota.
        if (secuencia == _secuenciaPropia) return;

        if (Almacen.Pref("pausado", false)) return;

        var contenido = Portapapeles.Leer();

        if (contenido.Tipo != TipoContenido.Ocupado) _reintentosLectura = 0;

        switch (contenido.Tipo)
        {
            // Otro programa —otro gestor, el escritorio remoto, Office— lo
            // tenia abierto. No va a llegar otro aviso para esta copia, asi
            // que se vuelve a intentar un poco despues, unas pocas veces.
            case TipoContenido.Ocupado when _reintentosLectura < 3:
                _reintentosLectura++;
                _ultimaSecuencia = 0;

                _reintento ??= CrearReintento();
                _reintento.Stop();
                _reintento.Start();
                break;

            case TipoContenido.Ocupado:
                Registro.Anotar("el portapapeles siguio ocupado; esta copia no se guarda");
                _reintentosLectura = 0;
                break;

            case TipoContenido.Privado:
                Registro.Anotar("copia marcada como privada: no se guarda");
                break;

            case TipoContenido.Texto when contenido.Texto is not null:
                if (Almacen.Anotar(new Entrada
                {
                    Tipo = Entrada.Texto_,
                    Texto = contenido.Texto,
                }))
                {
                    ProgramarVolcado();
                    RefrescarLista();
                }
                break;

            case TipoContenido.Imagen when contenido.Imagen is not null:
                _ = GuardarImagen(contenido.Imagen);
                break;
        }
    }

    Microsoft.UI.Dispatching.DispatcherQueueTimer CrearReintento()
    {
        var reloj = Microsoft.UI.Dispatching.DispatcherQueue
            .GetForCurrentThread().CreateTimer();

        reloj.Interval = TimeSpan.FromMilliseconds(250);
        reloj.IsRepeating = false;
        reloj.Tick += (_, _) => AlPortapapeles();

        return reloj;
    }

    /// <summary>
    /// De una en una. Recortes pone la misma captura dos veces en un
    /// segundo, y la segunda solo se reconoce como repetida si la
    /// primera ya esta anotada cuando se compara.
    /// </summary>
    readonly SemaphoreSlim _imagenes = new(1, 1);

    /// <summary>
    /// Convierte la imagen a PNG y la guarda si no es la misma de hace un
    /// momento. Cada paso deja su linea: hasta la 4.15.0 copiar una
    /// imagen no dejaba ninguna, y dos archivos de 9 MB por captura
    /// pasaron meses sin que el registro lo dijera.
    ///
    /// Nunca lanza: corre suelta, sin nadie esperandola.
    /// </summary>
    async Task GuardarImagen(byte[] dib)
    {
        await _imagenes.WaitAsync();

        try
        {
            long marca = System.Diagnostics.Stopwatch.GetTimestamp();

            ImagenLista imagen;

            try
            {
                imagen = await Conversion.DibAPng(dib);
            }
            catch (Exception e)
            {
                // Mejor el BMP de siempre que perder la copia.
                Registro.Fallo("convertir la imagen a PNG", e);

                if (Almacen.GuardarImagen(Imagenes.DibABmp(dib)))
                {
                    ProgramarVolcado();
                    Registro.Anotar(
                        $"imagen guardada como BMP ({Imagenes.Legible(dib.Length)})");
                    RefrescarLista();
                }

                return;
            }

            if (Almacen.ImagenReciente(imagen.Firma))
            {
                Registro.Anotar(
                    $"imagen {imagen.Ancho}x{imagen.Alto} repetida: no se guarda otra vez");
                return;
            }

            if (!Almacen.GuardarImagen(imagen.Png, "png", imagen.Firma)) return;

            ProgramarVolcado();

            Registro.Anotar(string.Format(
                "imagen {0}x{1} guardada: PNG de {2} (llego como {3}) en {4:F0} ms",
                imagen.Ancho, imagen.Alto,
                Imagenes.Legible(imagen.Png.Length),
                Imagenes.Legible(dib.Length),
                System.Diagnostics.Stopwatch.GetElapsedTime(marca).TotalMilliseconds));

            RefrescarLista();
        }
        catch (Exception e)
        {
            Registro.Fallo("guardar la imagen copiada", e);
        }
        finally
        {
            _imagenes.Release();
        }
    }

    /// <summary>
    /// Pone en el portapapeles una imagen del historial. El archivo se
    /// lee y se decodifica antes de abrir el portapapeles, que mientras
    /// esta abierto no lo puede usar nadie mas.
    /// </summary>
    static async Task<bool> CopiarImagen(string ruta)
    {
        try
        {
            var datos = await Conversion.ParaPegar(ruta);

            return datos is { } d && Portapapeles.CopiarImagen(d.Dib, d.Png);
        }
        catch (Exception e)
        {
            Registro.Fallo($"preparar la imagen {ruta}", e);
            return false;
        }
    }

    /// <summary>
    /// El indice cachea el texto normalizado de cada entrada, asi que
    /// hay que avisarle cuando el almacen cambia.
    /// </summary>
    /// <summary>
    /// Avisa de que el almacen cambio. La lista solo se rehace si el panel
    /// se esta viendo: escondido, cada Ctrl+C reconstruia ochenta tarjetas
    /// que nadie iba a ver, y al abrirlo se rehacen igual.
    /// </summary>
    internal void RefrescarLista()
    {
        Indice.Invalidar();

        if (_panel is { EstaVisible: true } panel) panel.Refrescar();
    }

    bool _volcadoPendiente;

    /// <summary>
    /// Pide que el historial se escriba dentro de un rato. Si ya hay uno
    /// pedido, no se reinicia: copiando sin parar, el disco tiene que
    /// enterarse igual cada pocos segundos.
    /// </summary>
    void ProgramarVolcado()
    {
        if (_volcadoPendiente) return;

        _volcadoPendiente = true;
        _volcado?.Change(Almacen.IntervaloVolcado, Timeout.InfiniteTimeSpan);
    }

    void AlVolcar()
    {
        _volcadoPendiente = false;

        Almacen.Volcar();

        // Si el ultimo volcado fue hace menos del intervalo, Volcar espera:
        // lo pendiente se vuelve a pedir en vez de quedarse sin escribir.
        if (Almacen.HistPendiente) ProgramarVolcado();
    }
}
