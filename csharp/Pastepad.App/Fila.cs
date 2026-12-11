using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Pastepad.Nucleo;

namespace Pastepad.App;

/// <summary>Lo que puede aparecer en la lista: una fila o una cabecera.</summary>
public abstract class ItemLista
{
}

/// <summary>
/// La cabecera que abre y cierra un grupo dentro de Guardados.
///
/// Los marcadores y las notas viven en la misma pestana pero no se usan
/// igual: un marcador se abre en el navegador y una nota se pega.
/// Separarlos deja encontrar cada cosa sin leerlas todas.
/// </summary>
public sealed class Grupo(string clave, string etiqueta, int cuantos,
                          bool abierto, string icono) : ItemLista
{
    public string Clave { get; } = clave;
    public string Etiqueta { get; } = etiqueta;
    public string Cuantos { get; } = cuantos.ToString();
    public bool Abierto { get; } = abierto;
    public string Icono { get; } = icono;

    public string Chevron =>
        Abierto ? Estilo.Iconos.AbajoV : Estilo.Iconos.DerechaV;

}

/// <summary>
/// Una fila de la lista, ya resuelta a texto y color. No guarda
/// referencias a controles: la lista se reconstruye entera al
/// refrescar, y lo que cambia sin reconstruirla (activa, hover,
/// marcada) avisa por PropertyChanged.
/// </summary>
public sealed class Fila : ItemLista, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Elemento Dato { get; }

    /// <summary>True si viene del historial; false si es un guardado.</summary>
    public bool EsHist { get; }

    public string Titulo { get; }
    public string Detalle { get; }

    /// <summary>El texto plano, para pegar, copiar o abrir.</summary>
    public string Texto { get; }

    /// <summary>
    /// El texto entero es una direccion. Es un hecho sobre lo que hay
    /// escrito, no una preferencia: por eso sigue mandando sobre si se
    /// ofrece «Abrir en el navegador» y sobre si debajo del titulo va el
    /// dominio. Un correo que el usuario haya archivado como tal se
    /// puede abrir igual si resulta que es una url.
    /// </summary>
    public bool EsEnlace { get; }

    /// <summary>
    /// Lleva [[campos]] dentro, o sea que al usarla pregunta antes de
    /// pegar. Se ve en la fila porque hasta ahora no habia forma de
    /// saber cual iba a preguntar y cual no hasta pulsarla.
    ///
    /// Tampoco depende del tipo elegido: quien archive una plantilla
    /// como correo sigue teniendo que rellenar sus campos.
    /// </summary>
    public bool EsPlantilla { get; }

    /// <summary>
    /// De que es esto: lo que eligio el usuario, o lo que se deduce del
    /// texto mientras no elija. Decide el grupo, el icono, y —solo en un
    /// guardado— si el clic abre o pega: un marcador guardado se abre en
    /// el navegador, todo lo demas se pega. El historial siempre pega,
    /// aunque lo copiado sea una direccion.
    /// </summary>
    public string Tipo { get; }

    public bool EsImagen { get; }
    public bool Fijada { get; }

    /// <summary>
    /// Es un apunte del bloc. No se pega nunca: pulsarlo lo abre para
    /// editarlo, y el menu no ofrece pegar.
    ///
    /// Lo pidio el usuario asi —«no debe tener la opcion de pegar porque
    /// son notas»— y ademas evita el problema que tendria ofrecerlo:
    /// pegar deja el panel y devuelve el foco a otra ventana, que es
    /// justo lo contrario de lo que se quiere al escribir un apunte.
    /// </summary>
    public bool EsApunte { get; }

    /// <summary>Vacio cuando la fila no lleva icono, que es lo normal.</summary>
    public string Icono { get; }

    public bool Compacta { get; }

    public Fila(Elemento dato, bool compacta)
    {
        Dato = dato;
        Compacta = compacta;

        switch (dato)
        {
            case Entrada entrada:
                EsHist = true;
                Fijada = entrada.Pin;
                EsImagen = entrada.EsImagen;

                if (entrada.EsImagen)
                {
                    Titulo = Textos.T("Imagen copiada");
                    Detalle = Textos.T("captura");
                    Texto = "";
                    Tipo = Tipos.Nota;
                    Icono = "";
                    _rutaImagen = entrada.Ruta;
                    break;
                }

                Texto = entrada.Texto ?? "";
                EsEnlace = Modelo.EsEnlace(Texto);
                EsPlantilla = !EsEnlace && Modelo.CamposDe(Texto).Count > 0;

                // Lo que pasa por el portapapeles no lo archiva nadie, asi
                // que aqui el tipo solo puede deducirse. Y se deduce de lo
                // que ya se acaba de calcular: Tipos.Deducir(Texto) volveria
                // a recorrer el texto entero buscando lo mismo dos veces.
                Tipo = Tipos.DeducirDe(EsEnlace, EsPlantilla);

                Titulo = Modelo.UnaLinea(Texto, 80);
                if (Titulo.Length == 0) Titulo = "—";

                // Lo que se ve es el texto mismo, en dos lineas, como en
                // Win+V. Sin «N caracteres» debajo: era un dato que nadie
                // usaba para elegir que pegar.
                Vista = Modelo.Vistazo(Texto, 2, 200);
                if (Vista.Length == 0) Vista = "—";

                Detalle = EsEnlace ? Modelo.DominioDe(Texto) : "";

                Icono = IconoDe(Tipo);
                break;

            case Snippet snippet:
                Texto = Modelo.TextoDe(snippet.Runs);
                EsEnlace = Modelo.EsEnlace(Texto);
                EsPlantilla = !EsEnlace && Modelo.CamposDe(Texto).Count > 0;
                // Tipos.De(snippet) volveria a unir todos los fragmentos
                // con TextoDe —el texto ya esta arriba— y a repetir las dos
                // busquedas. Aqui se aprovecha todo lo hecho.
                Tipo = Tipos.Vale(snippet.Tipo)
                    ? snippet.Tipo!
                    : Tipos.DeducirDe(EsEnlace, EsPlantilla);

                // El titulo se guarda entero y se acorta aqui, igual que
                // ya se hacia con el historial: el recorte es de pantalla
                // y no tiene por que quedarse escrito en el archivo.
                Titulo = Modelo.UnaLinea(snippet.Titulo, 80);
                if (Titulo.Length == 0) Titulo = "—";

                Detalle = EsEnlace ? Modelo.DominioDe(Texto) : snippet.Categoria;

                // El nombre arriba y, debajo, el principio de lo que se va
                // a pegar: con solo el nombre habia que abrirlo para saber
                // que llevaba dentro.
                Vista = Modelo.Vistazo(Texto, 2, 200);
                Icono = IconoDe(Tipo);
                break;

            case Nota apunte:
                EsApunte = true;
                Texto = Modelo.TextoDe(apunte.Runs);
                Vista = Modelo.Vistazo(Texto);

                // El nombre que le puso el usuario, si lo tiene. Sin
                // nombre no se pone nada: la tarjeta ya enseña las
                // primeras lineas, y repetir la primera como si fuera un
                // titulo gastaria un renglon en decir dos veces lo mismo.
                Nombre = apunte.Titulo;

                Titulo = Modelo.UnaLinea(Texto, 80);
                if (Titulo.Length == 0) Titulo = "—";

                // Ni el dominio ni la carpeta: un apunte no tiene
                // ninguna de las dos. Lo util debajo del titulo es
                // cuando se toco, como en las notas rapidas de Windows.
                Detalle = Fechas.Legible(apunte.Editada, DateTimeOffset.Now);

                Tipo = Tipos.Nota;

                // Sin icono, por la misma regla que las notas guardadas:
                // en esta pestaña TODAS las filas son apuntes, asi que un
                // icono en cada una seria una columna de ruido que no
                // distingue nada.
                Icono = "";
                break;

            default:
                Titulo = "";
                Detalle = "";
                Texto = "";
                Tipo = Tipos.Nota;
                Icono = "";
                break;
        }
    }

    /// <summary>
    /// Los cuatro tipos con nombre llevan icono; la nota, ninguno. Una
    /// fila con icono en todas seria una columna de ruido, y la nota es
    /// la mayoria.
    /// </summary>
    /// <param name="siNota">
    /// Lo que se pone para una nota: nada en una fila, donde las notas son
    /// la mayoria; el icono de nota en la cabecera de su grupo, que si
    /// necesita uno.
    /// </param>
    internal static string IconoDe(string tipo, string siNota = "") => tipo switch
    {
        Tipos.Marcador => Estilo.Iconos.Enlace,
        Tipos.Plantilla => Estilo.Iconos.Plantilla,
        Tipos.Correo => Estilo.Iconos.Correo,
        Tipos.Prompt => Estilo.Iconos.Prompt,
        _ => siNota,
    };

    // ------------------------------------------------------ el estado

    bool _activa;
    bool _encima;
    bool _marcando;
    bool _marcada;

    public bool Activa
    {
        get => _activa;
        set { if (_activa != value) { _activa = value; TodoCambio(); } }
    }

    public bool Encima
    {
        get => _encima;
        set { if (_encima != value) { _encima = value; TodoCambio(); } }
    }

    public bool Marcando
    {
        get => _marcando;
        set { if (_marcando != value) { _marcando = value; TodoCambio(); } }
    }

    public bool Marcada
    {
        get => _marcada;
        set { if (_marcada != value) { _marcada = value; TodoCambio(); } }
    }

    // ------------------------------------------------------ el aspecto

    /// <summary>
    /// El MINIMO de la tarjeta, no su alto: crece con lo que lleve
    /// dentro, hasta las lineas que permite cada plantilla.
    /// </summary>
    public double Alto => Compacta ? Estilo.AltoFilaMini : Estilo.AltoFila;

    /// <summary>
    /// Las primeras lineas del texto, con sus saltos. Es lo que la tarjeta
    /// enseña: en el historial y en un apunte es todo lo que hay; en un
    /// guardado va debajo del nombre.
    /// </summary>
    public string Vista { get; } = "";

    /// <summary>
    /// Dos lineas, como Win+V; una con el panel estrecho, donde dos
    /// lineas de pocas palabras no dicen mas que una.
    /// </summary>
    public int LineasVista => Compacta ? 1 : 2;

    public Visibility VerVista =>
        !EsImagen && Vista.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// El nombre en negrita solo lo lleva un guardado. En el historial no
    /// hay nombre, y repetir la primera linea en negrita encima de ella
    /// misma seria decir dos veces lo mismo.
    /// </summary>
    public Visibility VerTitulo =>
        Dato is Snippet ? Visibility.Visible : Visibility.Collapsed;

    // --------------------------------------------------- la miniatura

    readonly string? _rutaImagen;
    Microsoft.UI.Xaml.Media.Imaging.BitmapImage? _miniatura;

    public Visibility VerImagen =>
        EsImagen ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// La imagen, decodificada al alto en que se ve y solo cuando una
    /// tarjeta la pide. La lista virtualiza: de ochenta entradas solo se
    /// pintan las que caben en pantalla, y solo esas pagan su miniatura.
    /// </summary>
    public Microsoft.UI.Xaml.Media.ImageSource? Miniatura
    {
        get
        {
            if (_miniatura is not null || _rutaImagen is null) return _miniatura;

            try
            {
                _miniatura = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage
                {
                    DecodePixelHeight = 48,
                    DecodePixelType =
                        Microsoft.UI.Xaml.Media.Imaging.DecodePixelType.Logical,
                    UriSource = new Uri(_rutaImagen),
                };
            }
            catch (UriFormatException e)
            {
                Registro.Fallo($"miniatura de {_rutaImagen}", e);
            }

            return _miniatura;
        }
    }

    // ------------------------------------------ la tarjeta del apunte

    /// <summary>El nombre del apunte, si le pusieron uno.</summary>
    public string Nombre { get; } = "";

    public Visibility VerNombre =>
        Nombre.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// La franja de arriba del apunte: el color de la cabecera de su
    /// ventana, para reconocer en la lista la nota que se tiene delante.
    /// </summary>
    public Brush RayaApunte => Estilo.Pincel(Estilo.ColorNota(
        Dato is Nota nota ? ColoresNota.De(nota) : ColoresNota.PorDefecto).Cabecera);

    // ----------------------------------------------------- la tarjeta

    /// <summary>
    /// El relleno es el mismo en todas: con el borde siempre de 1 px, el
    /// texto no salta al moverse con las flechas.
    /// </summary>
    public Thickness Relleno => new(12, 10, 6, 8);

    /// <summary>
    /// La elegida se dice con el fondo, un escalon mas claro que el de las
    /// demas. Hasta la 4.17.0 llevaba un contorno blanco de 2 px, como
    /// Win+V, y al usuario no le gustaba.
    /// </summary>
    public Brush Fondo => Estilo.Pincel(
        Activa ? Estilo.Actual.Borde
        : Encima ? Estilo.Actual.Hover
        : Estilo.Actual.Tarjeta);

    public Brush BordeColor => Estilo.Pincel(Estilo.Actual.Borde);

    public Thickness BordeGrosor => new(1);

    public Brush ColorTitulo => Estilo.Pincel(Estilo.Actual.Texto);

    /// <summary>
    /// Debajo de un nombre, el texto va mas apagado; solo, va con el color
    /// del texto, que es lo unico que hay que leer.
    /// </summary>
    public Brush ColorVista => Estilo.Pincel(
        Dato is Snippet ? Estilo.Actual.Medio : Estilo.Actual.Texto);

    public Brush ColorIcono => Estilo.Pincel(Estilo.Actual.Medio);

    public Brush ColorCasilla => Estilo.Pincel(
        Marcada ? Estilo.ColorAcento.Color : Estilo.Actual.Tenue);

    /// <summary>
    /// Fijada, del color del texto y rellena; sin fijar, apagada. Asi se
    /// ve de un vistazo que esta fijado sin pasar el raton por encima.
    /// </summary>
    public Brush ColorAlfiler => Estilo.Pincel(
        Fijada ? Estilo.Actual.Texto : Estilo.Actual.Tenue);

    public string GlifoAlfiler =>
        Fijada ? Estilo.Iconos.Fijado : Estilo.Iconos.Fijar;

    public Brush ColorMenu => Estilo.Pincel(Estilo.Actual.Medio);

    public Visibility VerCasilla =>
        Marcando ? Visibility.Visible : Visibility.Collapsed;

    public Visibility VerIcono =>
        !Marcando && Icono.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Los tres puntos, siempre a la vista como en Win+V. Escondidos hasta
    /// pasar el raton, en la 4.15.0 habia que adivinar que existian.
    /// </summary>
    public Visibility VerMenu =>
        Marcando ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>La chincheta de la tarjeta: solo el historial se fija.</summary>
    public Visibility VerFijar =>
        EsHist && !Marcando ? Visibility.Visible : Visibility.Collapsed;

    public string GlifoCasilla =>
        Marcada ? Estilo.Iconos.CasillaMarcada : Estilo.Iconos.Casilla;

    // Los rotulos del menu de la fila. Van aqui y no como literal en
    // el XAML porque el idioma se elige en caliente y un literal en el
    // marcado no se vuelve a leer.
    public string TextoFijar =>
        Textos.T(Fijada ? "Quitar de arriba" : "Fijar arriba");

    public string TxtAbrir => Textos.T("Abrir en el navegador");
    public string TxtPegar => Textos.T("Pegar");
    public string TxtPegarPlano => Textos.T("Pegar sin formato");
    public string TxtCopiar => Textos.T("Copiar");
    public string TxtEditar =>
        Textos.T(EsApunte ? "Editar" : "Editar y guardar...");
    public string TxtBorrar => Textos.T("Borrar");

    /// <summary>
    /// Pegar y pegar sin formato. Se esconden en los apuntes, que es lo
    /// unico que separa al bloc del resto del panel.
    /// </summary>
    public Visibility VerPegar =>
        EsApunte ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// «Abrir en el navegador» tampoco: un apunte que mencione una
    /// direccion sigue siendo un apunte, y abrirlo se lleva el foco
    /// fuera igual que pegar.
    /// </summary>
    public Visibility VerAbrir =>
        EsEnlace && !EsApunte ? Visibility.Visible : Visibility.Collapsed;

    public Visibility VerFijarMenu =>
        EsHist ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Solo se puede editar lo que es texto: una imagen del historial
    /// no tiene nada que abrir en el editor.
    /// </summary>
    public Visibility VerEditar =>
        EsImagen ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// Vuelve a leer la paleta. Los pinceles de la fila se construyen
    /// desde codigo, asi que un cambio de tema de Windows no los toca
    /// solo: hay que decirselo.
    /// </summary>
    public void Refrescar() => TodoCambio();

    void TodoCambio([CallerMemberName] string? _ = null)
    {
        // Todo lo visible depende de estas cuatro banderas, asi que se
        // avisa de golpe con la cadena vacia: es lo que XAML entiende
        // como "vuelve a leerlo todo".
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    }
}
