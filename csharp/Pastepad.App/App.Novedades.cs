using Microsoft.UI.Xaml;
using Pastepad.App.Sistema;
using Pastepad.Nucleo;

namespace Pastepad.App;

/// <summary>
/// La aplicacion, el aviso de version nueva: una consulta al dia y una
/// banda en el panel, que nunca puede tumbar nada.
/// </summary>
public partial class App : Application
{
    // ------------------------------------------- version nueva

    /// <summary>
    /// Mira si hay version nueva y, si la hay y no se ha avisado ya de
    /// esa, la enseña en la banda del panel.
    ///
    /// Nunca lanza: es lo que se le pide a algo que corre solo, de
    /// fondo, y que el usuario no ha pedido. Un fallo aqui no puede
    /// tumbar la aplicacion ni salir en pantalla; se anota y se
    /// reintenta mañana.
    /// </summary>
    async Task ComprobarNovedades()
    {
        try
        {
            if (!Almacen.Pref(Versiones.ClaveAvisar, Versiones.AvisarDef))
                return;

            var ahora = DateTimeOffset.Now;
            string? ultima = Almacen.Pref<string>(Versiones.ClaveComprobacion);

            if (!Versiones.TocaComprobar(ultima, ahora)) return;

            var publicada = await Actualizacion.Consultar();

            // La fecha se guarda solo si la consulta salio bien. Si
            // fallo, que se vuelva a intentar y no se pierda un dia.
            if (publicada is null) return;

            Almacen.PonerPref(Versiones.ClaveComprobacion, Versiones.Hoy(ahora));

            string? avisada = Almacen.Pref<string>(Versiones.ClaveAvisada);

            if (!Versiones.TocaAvisar(Config.Version, publicada.Version, avisada))
            {
                // Tambien se anota lo que sale bien: el dia que el aviso
                // deje de funcionar, el fallo es que nadie se entera de
                // que nadie se entera.
                Registro.Anotar(
                    $"actualizaciones: instalada {Config.Version}, publicada "
                    + $"{publicada.Version}; nada que avisar");

                return;
            }

            Almacen.PonerPref(Versiones.ClaveAvisada, publicada.Version);

            Registro.Anotar(
                $"actualizaciones: hay {publicada.Version} y se tiene "
                + $"{Config.Version}; se avisa");

            _panel?.AvisarNovedad(publicada.Version, publicada.Pagina);
        }
        catch (Exception e)
        {
            Registro.Fallo("comprobar si hay version nueva", e);
        }
    }
}
