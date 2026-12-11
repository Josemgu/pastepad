using System.Text.Json.Serialization;

namespace Pastepad.Nucleo;

/// <summary>
/// Base comun de lo que puede aparecer en una lista o en un resultado
/// de busqueda: un snippet guardado o una entrada del historial.
/// </summary>
public abstract class Elemento
{
}

/// <summary>
/// Un trozo de texto con su formato. Un snippet es una lista de estos.
/// Las claves van de una letra para que el JSON no engorde, y son las
/// mismas que escribia la version en Python: quien ya use pastepad no
/// puede perder nada.
/// </summary>
public sealed class Fragmento
{
    [JsonPropertyName("t")] public string T { get; set; } = "";
    [JsonPropertyName("f")] public string F { get; set; } = Config.FuenteDef;
    [JsonPropertyName("s")] public int S { get; set; } = Config.TamDef;
    [JsonPropertyName("b")] public int B { get; set; }
    [JsonPropertyName("i")] public int I { get; set; }
    [JsonPropertyName("u")] public int U { get; set; }
    [JsonPropertyName("c")] public string C { get; set; } = Config.ColorDef;
}

/// <summary>Un texto guardado a proposito, dentro de una carpeta.</summary>
public sealed class Snippet : Elemento
{
    [JsonPropertyName("titulo")] public string Titulo { get; set; } = "";

    [JsonPropertyName("categoria")] public string Categoria { get; set; } = "";

    [JsonPropertyName("runs")] public List<Fragmento> Runs { get; set; } = [];

    /// <summary>
    /// De que es esto, si el usuario lo dijo: ver <see cref="Tipos"/>.
    ///
    /// Nulo mientras nadie lo elija, y entonces se deduce del texto como
    /// se ha hecho siempre. Por eso no se escribe cuando es nulo: un
    /// snippets.json de antes de esta version se vuelve a escribir tal
    /// cual, sin una clave que no estaba.
    /// </summary>
    [JsonPropertyName("tipo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Tipo { get; set; }

    /// <summary>
    /// Solo lo traen los archivos de versiones viejas, de antes de que
    /// un snippet pudiera llevar formato. Al cargar se convierte en un
    /// unico fragmento; no se vuelve a escribir.
    /// </summary>
    [JsonPropertyName("texto")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Texto { get; set; }
}

/// <summary>Algo que paso por el portapapeles.</summary>
public sealed class Entrada : Elemento
{
    public const string Texto_ = "texto";
    public const string Imagen = "imagen";

    [JsonPropertyName("tipo")] public string Tipo { get; set; } = Texto_;

    [JsonPropertyName("texto")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Texto { get; set; }

    [JsonPropertyName("ruta")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Ruta { get; set; }

    /// <summary>
    /// Se omite al escribir cuando es false, igual que hacia el JSON de
    /// Python, donde la clave sencillamente no estaba.
    /// </summary>
    [JsonPropertyName("pin")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Pin { get; set; }

    /// <summary>
    /// Huella de los pixeles de una imagen, para no guardar dos veces la
    /// misma captura: ver <see cref="Imagenes.Firma"/>. Va en el archivo
    /// para que la comparacion sobreviva a reiniciar el programa, y no se
    /// escribe cuando es nula: las entradas de texto y las imagenes de
    /// antes de la 4.16.0 se vuelven a escribir igual que estaban.
    /// </summary>
    [JsonPropertyName("firma")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Firma { get; set; }

    /// <summary>
    /// Calculada, no un campo del archivo. Sin este JsonIgnore se
    /// escribia como una clave mas y ensuciaba el JSON de la v3.
    /// </summary>
    [JsonIgnore]
    public bool EsImagen => Tipo == Imagen;
}

/// <summary>
/// Un apunte del bloc. No se pega nunca: se escribe, se lee y se borra,
/// como las notas rapidas de Windows.
///
/// Vive en su propio archivo y no dentro de snippets.json a proposito.
/// Lo de snippets.json existe para pegarlo en otro sitio; esto existe
/// para quedarse aqui. Mezclarlos obligaria a que cada lista, cada
/// busqueda y cada menu preguntase cual de las dos cosas es cada fila.
/// </summary>
public sealed class Nota : Elemento
{
    /// <summary>
    /// El nombre que le puso el usuario, para llamarlo por el desde el
    /// buscador. Opcional: un apunte sin nombre se reconoce por sus
    /// primeras lineas, que es como funcionan las notas rapidas.
    ///
    /// No se escribe cuando esta vacio, asi un notas.json de la 4.11.0
    /// se vuelve a escribir igual que estaba.
    /// </summary>
    [JsonPropertyName("titulo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string Titulo { get; set; } = "";

    /// <summary>
    /// El contenido, con su formato, igual que un guardado. Desde la
    /// 4.15.0 un apunte puede llevar negrita, cursiva, subrayado y
    /// listas.
    /// </summary>
    [JsonPropertyName("runs")] public List<Fragmento> Runs { get; set; } = [];

    /// <summary>
    /// Solo lo traen los notas.json de antes de la 4.15.0, cuando un
    /// apunte era texto plano. Al cargar se convierte en un unico
    /// fragmento y no se vuelve a escribir — el mismo camino que ya
    /// hicieron los guardados.
    /// </summary>
    [JsonPropertyName("texto")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Texto { get; set; }

    /// <summary>
    /// Cuando se toco por ultima vez, en ISO-8601. Cadena y no DateTime
    /// para que el archivo se lea igual en cualquier region: con
    /// DateTime, un equipo con otra configuracion regional escribe
    /// «15/08/2026» y otro lo lee como el 8 de marzo.
    ///
    /// Ordena la lista: lo ultimo tocado, arriba.
    /// </summary>
    [JsonPropertyName("editada")] public string Editada { get; set; } = "";

    /// <summary>
    /// El color de la nota, como en Notas rapidas: uno de
    /// <see cref="ColoresNota.Todos"/>. Nulo es el de fabrica, y entonces
    /// no se escribe: un notas.json de antes de la 4.17.0 se vuelve a
    /// escribir igual que estaba.
    /// </summary>
    [JsonPropertyName("color")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Color { get; set; }

    /// <summary>
    /// Donde estaba su ventana y si se quedo abierta al cerrar pastepad.
    /// Nulo mientras no se haya abierto nunca.
    /// </summary>
    [JsonPropertyName("ventana")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Geometria? Ventana { get; set; }
}

/// <summary>
/// La ventana de una nota: posicion y tamaño en pixeles fisicos, que es
/// como los da Windows, y si estaba abierta. Una nota que se dejo en el
/// escritorio vuelve a salir al arrancar, en su sitio, como hacen las
/// Notas rapidas de Windows.
/// </summary>
public sealed class Geometria
{
    [JsonPropertyName("x")] public int X { get; set; }
    [JsonPropertyName("y")] public int Y { get; set; }
    [JsonPropertyName("ancho")] public int Ancho { get; set; }
    [JsonPropertyName("alto")] public int Alto { get; set; }

    [JsonPropertyName("abierta")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Abierta { get; set; }
}

/// <summary>
/// Los colores que puede tener una nota. Aqui solo los nombres, que es lo
/// que se guarda y lo que se puede probar; los tonos los pone la
/// interfaz.
/// </summary>
public static class ColoresNota
{
    public const string PorDefecto = "amarilla";

    /// <summary>
    /// Todos claros, a proposito. El texto de una nota se guarda en negro
    /// —es el color de fabrica de un fragmento, el que se pega en Word—,
    /// y sobre un fondo oscuro no se leeria.
    /// </summary>
    public static readonly IReadOnlyList<string> Todos =
        ["amarilla", "verde", "rosa", "morada", "azul", "gris"];

    /// <summary>
    /// El de la nota, o el de fabrica si no tiene o el que tiene no
    /// existe: un archivo editado a mano no puede dejar una nota sin color.
    /// </summary>
    public static string De(Nota nota) =>
        nota.Color is { } c && Todos.Contains(c) ? c : PorDefecto;
}

/// <summary>El contenido de snippets.json.</summary>
internal sealed class Coleccion
{
    [JsonPropertyName("categorias")]
    public List<string> Categorias { get; set; } = [];

    [JsonPropertyName("snippets")]
    public List<Snippet> Snippets { get; set; } = [];
}
