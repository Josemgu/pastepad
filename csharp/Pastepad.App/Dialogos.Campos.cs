using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Pastepad.Nucleo;
using Windows.System;

namespace Pastepad.App;

/// <summary>
/// Los dialogos, rellenar los [[campos]] de una plantilla antes de pegarla.
/// </summary>
public static partial class Dialogos
{
    // --------------------------------------------------------- campos

    /// <summary>
    /// La maqueta 06: un campo por cada [[marcador]] de la plantilla.
    /// Devuelve null si se cancelo.
    /// </summary>
    public static async Task<Dictionary<string, string>?> Campos(
        XamlRoot raiz, IReadOnlyList<string> campos)
    {
        var cuerpo = Cuerpo();
        cuerpo.Children.Add(Titulo(Textos.T("Completar antes de pegar")));

        var cajas = new Dictionary<string, TextBox>();

        foreach (var nombre in campos)
        {
            cuerpo.Children.Add(Etiqueta(nombre));

            var caja = Campo(alto: 32);
            caja.Margin = new Thickness(0, 0, 0, Estilo.E3);

            cajas[nombre] = caja;
            cuerpo.Children.Add(caja);
        }

        var cancelar = Boton(Textos.T("Cancelar"), "normal");
        var pegar = Boton(Textos.T("Pegar"), "acento", 82);
        cuerpo.Children.Add(Pie(cancelar, pegar));

        var dialogo = Caja(cuerpo);

        Dictionary<string, string>? salida = null;

        cancelar.Click += (_, _) => dialogo.Hide();

        pegar.Click += (_, _) =>
        {
            salida = cajas.ToDictionary(p => p.Key, p => p.Value.Text);
            dialogo.Hide();
        };

        dialogo.Opened += (_, _) =>
        {
            if (cajas.Count > 0)
                cajas.Values.First().Focus(FocusState.Programmatic);
        };

        await dialogo.ShowAsync();
        return salida;
    }
}
