using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Pastepad.Nucleo;
using Windows.System;

namespace Pastepad.App;

/// <summary>
/// Los dialogos, crear y editar un texto guardado: carpeta, nombre, tipo,
/// el texto con su barra de formato y el aviso de las plantillas.
/// </summary>
public static partial class Dialogos
{
    // ---------------------------------------------------- texto nuevo

    /// <summary>
    /// La maqueta 04: carpeta, area de texto y la nota de las
    /// plantillas. Devuelve null si se cancelo.
    /// </summary>
    public static async Task<Snippet?> Texto(
        XamlRoot raiz,
        string titulo,
        IReadOnlyList<string> carpetas,
        string carpeta,
        Snippet? original = null)
    {
        var elegirCarpeta = new ComboBox
        {
            MinWidth = 120,
            Height = 28,
            MinHeight = 28,
            CornerRadius = new CornerRadius(Estilo.RControl),
            FontSize = Estilo.TMenor,
            Padding = new Thickness(12, 0, 8, 0),
        };

        foreach (var c in carpetas) elegirCarpeta.Items.Add(c);

        // "Mis textos" no pasa por Textos.T y no es un olvido: es el
        // nombre de la carpeta que se crea, y acaba escrito en
        // snippets.json. Traducirlo partiria los datos en cuatro —cambiar
        // de idioma dejaria los textos en una carpeta que ya no se llama
        // asi—. Es un dato con valor inicial, no un rotulo.
        if (carpetas.Count == 0)
        {
            elegirCarpeta.Items.Add(Config.CarpetaDef);
            carpeta = Config.CarpetaDef;
        }

        elegirCarpeta.SelectedItem = carpetas.Contains(carpeta)
            ? carpeta
            : elegirCarpeta.Items[0];

        var fila = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Estilo.E3,
            Margin = new Thickness(0, 0, 0, Estilo.E3),
        };
        fila.Children.Add(new TextBlock
        {
            Text = Textos.T("Guardar en"),
            FontSize = Estilo.TMini,
            Foreground = Estilo.Pincel(Estilo.Actual.Medio),
            VerticalAlignment = VerticalAlignment.Center,
        });
        fila.Children.Add(elegirCarpeta);

        var caja = CajaRica();

        string texto = original is null ? "" : Modelo.TextoDe(original.Runs);

        // El nombre. Se pide para cualquier guardado, no solo para los
        // enlaces, y dejarlo en blanco se comporta como siempre: el
        // titulo sale de la primera linea. Asi quien guarda dos frases no
        // rellena nada de mas —que era el motivo de esconderlo— y quien
        // monta una biblioteca puede distinguir sus piezas.
        //
        // Lo pidio el usuario con un caso concreto: cinco cuerpos de
        // correo que empiezan todos por "Hi team," son cinco filas
        // identicas recortadas a 80 caracteres. La carpeta dice que son
        // cuerpos; no dice cual es cual.
        var nombre = Campo();
        nombre.PlaceholderText = Textos.T("Cómo quieres llamarlo");

        var etiquetaNombre = Etiqueta(Textos.T("Nombre"));
        etiquetaNombre.VerticalAlignment = VerticalAlignment.Center;
        etiquetaNombre.Margin = new Thickness(0);

        // De que es esto. Se propone leyendo el texto —lo que pastepad
        // hacia solo y sin poder discutirse— y el usuario lo cambia si no
        // acierta. El caso que lo pedia: un cuerpo de correo es texto
        // corriente, no hay nada dentro que lo separe de una nota, y sin
        // poder decirlo cinco correos eran cinco notas mas.
        var elegirTipo = new ComboBox
        {
            MinWidth = 112,
            Height = 28,
            MinHeight = 28,
            CornerRadius = new CornerRadius(Estilo.RControl),
            FontSize = Estilo.TMenor,
            Padding = new Thickness(12, 0, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        foreach (var t in Tipos.Todos) elegirTipo.Items.Add(RotuloTipo(t));

        // Comparte linea con la etiqueta del nombre, asi que no tiene un
        // rotulo propio que leer. Sin esto, un lector de pantalla anuncia
        // un desplegable sin decir de que — y con «Marcador» dentro, lo
        // razonable es pensar que es el nombre. La carpeta de al lado si
        // tiene su «Guardar en» delante.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            elegirTipo, Textos.T("Tipo"));

        // El tipo va en la MISMA linea que la etiqueta del nombre, y no
        // en una fila propia como la carpeta. Una fila entera cuesta unos
        // 40 px de alto y aqui no sobran: la 4.3.0 tuvo que recortar la
        // caja de escribir de 180 a 140 para que el boton Guardar no se
        // quedara medio debajo del pliegue. Compartir la linea de la
        // etiqueta cuesta la diferencia entre un rotulo y un desplegable,
        // que son unos 13.
        var cabeceraNombre = new Grid();
        cabeceraNombre.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cabeceraNombre.ColumnDefinitions.Add(
            new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(elegirTipo, 1);
        cabeceraNombre.Children.Add(etiquetaNombre);
        cabeceraNombre.Children.Add(elegirTipo);

        var bloqueNombre = new StackPanel
        {
            Margin = new Thickness(0, 0, 0, Estilo.E3),
            Spacing = Estilo.E1,
        };
        bloqueNombre.Children.Add(cabeceraNombre);
        bloqueNombre.Children.Add(nombre);

        // Un titulo que es la primera linea del propio texto no es un
        // nombre: lo puso el programa por no haber otro. Se ofrece en
        // blanco para que un guardado que ya existe pueda estrenarlo, y
        // relleno cuando de verdad le pusieron uno.
        if (original is not null
            && original.Titulo != Modelo.PrimeraLinea(texto))
        {
            nombre.Text = original.Titulo;
        }

        // Mientras el usuario no toque el desplegable, el tipo sigue a lo
        // que se escribe: pegar una direccion lo pone en Marcador,
        // escribir [[campos]] en Plantilla. En cuanto lo toca, deja de
        // moverse — una propuesta que se corrige sola no es una eleccion.
        bool loEligioElUsuario = Tipos.Vale(original?.Tipo);
        bool poniendoloNosotros = false;

        void PonerTipo(string tipo)
        {
            poniendoloNosotros = true;
            elegirTipo.SelectedIndex = Math.Max(0, Array.IndexOf(Tipos.Todos, tipo));
            poniendoloNosotros = false;
        }

        elegirTipo.SelectionChanged += (_, _) =>
        {
            if (!poniendoloNosotros) loEligioElUsuario = true;
        };

        string TipoElegido() =>
            Tipos.Todos[Math.Max(0, elegirTipo.SelectedIndex)];

        // En un enlace el nombre no es opcional en la practica: la
        // primera linea ES la direccion, y una lista de direcciones no se
        // busca por nombre. La etiqueta lo dice cuando toca.
        void AjustarEtiqueta()
        {
            string plano = Formato.TextoPlano(caja).Trim();

            etiquetaNombre.Text = Modelo.EsEnlace(plano)
                ? Textos.T("Nombre del marcador")
                : Textos.T("Nombre");

            if (!loEligioElUsuario) PonerTipo(Tipos.Deducir(plano));
        }

        PonerTipo(original is not null
            ? Tipos.De(original)
            : Tipos.Deducir(texto));

        AjustarEtiqueta();
        caja.TextChanged += (_, _) => AjustarEtiqueta();

        var cancelar = Boton(Textos.T("Cancelar"), "normal");
        var guardar = Boton(Textos.T("Guardar"), "acento", 94);

        // La rejilla toma su alto natural SIEMPRE, y de recortar se
        // encarga el ScrollViewer de abajo. Antes esto solo pasaba por
        // debajo de 520 px de hueco, y por encima se le daba el alto
        // disponible para que la rejilla lo repartiera.
        //
        // Repartir no funcionaba. La caja tiene 180 de minimo, asi que su
        // fila no podia ceder ni un pixel, y lo que cedia era el PIE.
        // Medido sobre la 4.2.0 ya publicada, con el panel de fabrica y
        // un enlace escrito —que es cuando asomaba el campo del nombre—:
        // Cancelar y Guardar en 19 px de alto en vez de 32. Con el campo
        // visible siempre, eso pasaria de ser un caso raro a ser el caso
        // normal.
        //
        // Y lo que se perdia repartiendo no era nada: medido a 560 y a
        // 900 de panel, la caja daba 180 en los dos. Nunca crecio con la
        // ventana, aunque este comentario dijera que si.
        var cuerpo = CuerpoConHueco(
            [Titulo(titulo), fila, bloqueNombre, BarraSimple(caja)],
            caja,
            [
                new Border { Height = Estilo.E3, Background = null },
                Nota(Textos.T(
                    "Escribe [[algo]] y el programa te lo preguntará antes de pegar")),
                Pie(cancelar, guardar),
            ]);

        var dialogo = Caja(new ScrollViewer
        {
            Content = cuerpo,
            // Hidden y no Auto, como en Apariencia: la barra se quedaria
            // puesta siempre y la rueda y el teclado siguen desplazando.
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        });

        Snippet? salida = null;

        cancelar.Click += (_, _) => dialogo.Hide();

        guardar.Click += (_, _) =>
        {
            var runs = Formato.Leer(caja);

            string valor = Modelo.TextoDe(runs).Trim();
            if (valor.Length == 0) return;

            // Lo arma el nucleo porque acaba en snippets.json. Antes se
            // miraba si el campo estaba visible, porque se escondia al
            // dejar de ser un enlace y lo escrito seguia ahi. Ya no se
            // esconde nunca, asi que lo escrito es siempre lo que quiso
            // el usuario.
            string comoSeLlama = nombre.Text;

            // Guardar sin haber tocado el texto no puede cambiar el
            // titulo. Sin esto, abrir un guardado con nombre propio y
            // pulsar Guardar se lo llevaba por delante y lo dejaba en la
            // primera linea del texto.
            if (comoSeLlama.Trim().Length == 0
                && original is not null
                && Modelo.NormalizarSaltos(valor)
                   == Modelo.NormalizarSaltos(texto).Trim())
            {
                comoSeLlama = original.Titulo;
            }

            salida = Modelo.CrearSnippet(
                runs,
                elegirCarpeta.SelectedItem as string ?? Config.CarpetaDef,
                comoSeLlama,
                TipoElegido());

            dialogo.Hide();
        };

        // El texto se carga **con el dialogo ya abierto**, no al
        // construir la caja. Medido: cargado antes, el guardado salia con
        // sus negritas pero sin sus colores —una linea guardada en
        // #C00000 se abria en negro y se guardaba en negro—, porque el
        // RichEditBox reparte su propio Foreground por el documento
        // cuando entra en el arbol visual, y eso pasa despues. Es el
        // mismo tipo de trampa que el TextBox con AcceptsReturn.
        dialogo.Opened += (_, _) =>
        {
            Formato.Cargar(caja, original?.Runs ?? [], tinta: Estilo.Actual.Texto);
            AjustarEtiqueta();
            caja.Focus(FocusState.Programmatic);
        };

        await dialogo.ShowAsync();
        return salida;
    }

    /// <summary>
    /// Como se llama cada tipo en pantalla. La constante que va al
    /// archivo no se traduce nunca —cambiar de idioma dejaria los
    /// guardados clasificados con una palabra que ya no se reconoce—,
    /// igual que pasa con el nombre de la carpeta de fabrica.
    /// </summary>
    static string RotuloTipo(string tipo) => tipo switch
    {
        Tipos.Marcador => Textos.T("Marcador"),
        Tipos.Plantilla => Textos.T("Plantilla"),
        Tipos.Correo => Textos.T("Correo"),
        Tipos.Prompt => Textos.T("Prompt IA"),
        _ => Textos.T("Nota"),
    };
}
