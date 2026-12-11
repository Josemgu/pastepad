using Microsoft.UI.Xaml;
using Pastepad.App.Sistema;
using Pastepad.Nucleo;

namespace Pastepad.App;

/// <summary>
/// La aplicacion, el pegado: poner algo en el portapapeles, devolver el
/// foco a la ventana de antes y soltar Ctrl+V alli.
/// </summary>
public partial class App : Application
{
    // ------------------------------------------------------- el pegado

    /// <summary>
    /// Copia la entrada, devuelve el foco a donde estaba y pega alli.
    /// </summary>
    internal async void Pegar(Entrada entrada)
    {
        try
        {
            bool copiado = entrada.EsImagen
                ? entrada.Ruta is not null && await CopiarImagen(entrada.Ruta)
                : Portapapeles.Copiar(
                    [Modelo.CrearFragmento(entrada.Texto ?? "")], sinFormato: true);

            await TrasCopiar(copiado);
        }
        catch (Exception e)
        {
            Registro.Fallo("Pegar", e);
        }
    }

    /// <summary>
    /// Pega un texto con formato: es lo que distingue un guardado de una
    /// entrada del historial, que siempre va plana.
    /// </summary>
    internal async void PegarFragmentos(
        IReadOnlyList<Fragmento> fragmentos, bool sinFormato)
    {
        try
        {
            await TrasCopiar(Portapapeles.Copiar(fragmentos, sinFormato));
        }
        catch (Exception e)
        {
            Registro.Fallo("PegarFragmentos", e);
        }
    }

    /// <summary>
    /// Devuelve el foco a donde estaba y pega alli. Es la parte
    /// delicada del ciclo y por eso vive en un solo sitio: guardar el
    /// hwnd anterior, engancharle el hilo y soltar Ctrl+V.
    /// </summary>
    async Task TrasCopiar(bool copiado)
    {
        if (!copiado)
        {
            _panel?.Avisar(Textos.T("No se pudo copiar al portapapeles."));
            return;
        }

        _secuenciaPropia = Portapapeles.Secuencia();
        _ultimaSecuencia = _secuenciaPropia;

        _panel?.Esconder();

        if (!Foco.Devolver(_ventanaPrevia))
        {
            // Queda copiado: el usuario puede pegar a mano. Es peor no
            // decirselo que decirlo.
            //
            // Y va por la bandeja, no por el panel. El panel se acaba de
            // esconder tres lineas mas arriba, asi que pintar el aviso
            // ahi era escribirlo en una ventana invisible: el usuario se
            // quedaba con el texto copiado, sin pegar y sin saber por
            // que. Ademas el aviso sobrevivia escondido y reaparecia en
            // la apertura siguiente, ya sin nada que ver con lo que
            // estuviera haciendo entonces.
            _bandeja?.Avisar(
                Textos.T("Copiado, pero no pegado"),
                Textos.T("No pude volver a la ventana anterior. "
                       + "Está en el portapapeles: pega con Ctrl+V."));

            return;
        }

        // Windows necesita un instante para asentar el primer plano antes
        // de aceptar las teclas, pero **cuanto no se sabe de antemano**.
        // Antes se esperaban 60 ms fijos: de sobra en una maquina
        // desahogada —y se pagaban siempre— y posiblemente cortos en una
        // cargada, donde el Ctrl+V salia antes de que el destino pudiera
        // recibirlo. Ahora se espera a que la ventana este delante de
        // verdad, que es lo que se queria saber.
        long antes = System.Diagnostics.Stopwatch.GetTimestamp();

        int espera = await Task.Run(() => Foco.EsperarAlFrente(_ventanaPrevia));

        Foco.PegarConTeclado();

        Registro.Anotar(string.Format(
            "pegado: foco en {0} ms + total {1:F1} ms",
            espera,
            System.Diagnostics.Stopwatch.GetElapsedTime(antes).TotalMilliseconds));
    }

    /// <summary>Deja el contenido en el portapapeles sin pegarlo.</summary>
    internal async void CopiarSolo(Elemento elemento)
    {
        try
        {
            bool copiado = elemento switch
            {
                Entrada { EsImagen: true, Ruta: { } ruta } =>
                    await CopiarImagen(ruta),

                Entrada entrada => Portapapeles.Copiar(
                    [Modelo.CrearFragmento(entrada.Texto ?? "")], sinFormato: true),

                Snippet snippet => Portapapeles.Copiar(snippet.Runs),

                _ => false,
            };

            if (!copiado)
            {
                _panel?.Avisar(Textos.T("No se pudo copiar al portapapeles."));
                return;
            }

            _secuenciaPropia = Portapapeles.Secuencia();
            _ultimaSecuencia = _secuenciaPropia;

            _panel?.Esconder();
        }
        catch (Exception e)
        {
            Registro.Fallo("CopiarSolo", e);
        }
    }

    /// <summary>
    /// Abre el enlace en el navegador. Se ofrece solo cuando el texto
    /// entero es la direccion: un parrafo que la menciona de pasada no
    /// cuenta.
    ///
    /// Es una accion mas del menu de la fila, no lo que hace el clic.
    /// Cuando lo era, un enlace no se podia pegar en ningun sitio.
    /// </summary>
    internal void AbrirEnlace(string texto)
    {
        _panel?.Esconder();

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = Modelo.UrlDe(texto),
                UseShellExecute = true,
            });
        }
        catch (Exception e)
        {
            Registro.Fallo("AbrirEnlace", e);

            // Por la bandeja por lo mismo que el aviso de pegar: el panel
            // se esconde arriba del todo de este metodo, asi que aqui ya
            // no hay ventana donde escribir.
            _bandeja?.Avisar(
                Textos.T("No se pudo abrir el enlace"),
                Textos.T("Windows no encontró con qué abrirlo."));
        }
    }

    /// <summary>
    /// Cambia el atajo global en caliente. False si Windows no lo da
    /// —normalmente porque otro programa se lo quedo—, y entonces la
    /// interfaz tiene que decirlo en vez de callarse.
    /// </summary>
    internal bool PonerAtajo(string atajo) => _buzon?.PonerAtajo(atajo) ?? false;
}
