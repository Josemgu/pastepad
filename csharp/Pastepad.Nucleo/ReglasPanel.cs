namespace Pastepad.Nucleo;

/// <summary>
/// Las decisiones del panel que no dependen de como se pinta: que se ve
/// segun la pestaña y la busqueda, como se agrupan los guardados, que
/// tarjeta queda elegida al borrar y que se hace con un apunte al
/// guardarlo.
///
/// Vivian dentro del panel, mezcladas con controles de WinUI, y ahi no
/// habia forma de probarlas sin abrir la ventana. Aqui las prueba
/// Pastepad.Nucleo.Pruebas; el panel solo las aplica.
/// </summary>
public static class ReglasPanel
{
    // ------------------------------------------------------- pestañas

    public const string Reciente = "reciente";
    public const string Guardados = "guardados";
    public const string Notas = "notas";

    /// <summary>Lo que enseña la lista.</summary>
    public enum Vista
    {
        /// <summary>El historial, lo fijado primero.</summary>
        Reciente,

        /// <summary>Los textos guardados, de una carpeta o de todas.</summary>
        Guardados,

        /// <summary>Los apuntes, lo ultimo tocado primero.</summary>
        Apuntes,

        /// <summary>Buscando desde Reciente o Guardados: cruza los dos.</summary>
        BuscarTodo,

        /// <summary>
        /// Buscando desde Notas. Los apuntes solo se buscan aqui: en el
        /// buscador general todo lo que sale se puede pegar, y un apunte
        /// no se pega.
        /// </summary>
        BuscarApuntes,
    }

    /// <summary>
    /// Que se ve con esa pestaña y esa busqueda. Los espacios de los lados
    /// no cuentan: un buscador con un espacio no es una busqueda.
    /// </summary>
    public static Vista QueVista(string pestana, string? consulta)
    {
        bool buscando = (consulta ?? "").Trim().Length > 0;

        return (pestana, buscando) switch
        {
            (Notas, true) => Vista.BuscarApuntes,
            (_, true) => Vista.BuscarTodo,
            (Guardados, false) => Vista.Guardados,
            (Notas, false) => Vista.Apuntes,
            _ => Vista.Reciente,
        };
    }

    /// <summary>
    /// Lo que va en la lista, ya en orden. La carpeta solo filtra los
    /// guardados sin buscar: buscando, el buscador cruza todas, que es lo
    /// que se espera de «buscar en todo».
    /// </summary>
    public static List<Elemento> Contenido(
        Almacen almacen, Indice indice, Vista vista, string? consulta, string? carpeta)
    {
        string q = (consulta ?? "").Trim();

        return vista switch
        {
            Vista.BuscarApuntes => [.. almacen.BuscarNotas(q)],
            Vista.BuscarTodo => [.. indice.Buscar(q).Select(r => r.Dato)],
            Vista.Guardados => [.. almacen.Snippets.Where(s => carpeta is null || s.Categoria == carpeta)],
            Vista.Apuntes => [.. almacen.Notas],
            _ => [.. almacen.HistOrdenado()],
        };
    }

    // ------------------------------------------------- los guardados

    /// <summary>
    /// Un grupo de Guardados: los de un tipo, con su cabecera o sin ella,
    /// y lo que se ve de el segun este abierto o plegado.
    /// </summary>
    public sealed record Grupo<T>(
        string Clave, string Tipo, int Cuantos, bool ConCabecera, bool Abierto,
        IReadOnlyList<T> Visibles);

    /// <summary>
    /// El orden de los grupos y la clave con que se recuerda si estan
    /// abiertos. La de las notas guardadas sigue siendo «notas» aunque en
    /// pantalla se llamen «Textos»: es la que ya tienen guardada los
    /// usuarios.
    /// </summary>
    public static readonly IReadOnlyList<(string Clave, string Tipo)> OrdenGrupos =
    [
        ("marcadores", Tipos.Marcador),
        ("plantillas", Tipos.Plantilla),
        ("correos", Tipos.Correo),
        ("prompts", Tipos.Prompt),
        ("notas", Tipos.Nota),
    ];

    /// <summary>
    /// Reparte los guardados por tipo, en el orden de
    /// <see cref="OrdenGrupos"/>, sin grupos vacios.
    ///
    /// Con un solo grupo no hay cabecera: no hay nada que separar, y
    /// plegarlo dejaria la pestaña en blanco. Un grupo plegado no enseña
    /// nada mas que su cabecera.
    /// </summary>
    public static List<Grupo<T>> Agrupar<T>(
        IEnumerable<T> elementos, Func<T, string> tipoDe, Func<string, bool> abierto)
    {
        var porTipo = elementos.GroupBy(tipoDe).ToDictionary(g => g.Key, g => g.ToList());

        var presentes = OrdenGrupos.Where(g => porTipo.ContainsKey(g.Tipo)).ToList();
        bool conCabecera = presentes.Count > 1;

        return presentes.Select(g =>
        {
            var todos = porTipo[g.Tipo];
            bool estaAbierto = !conCabecera || abierto(g.Clave);

            return new Grupo<T>(
                g.Clave, g.Tipo, todos.Count, conCabecera, estaAbierto,
                estaAbierto ? todos : []);
        }).ToList();
    }

    // ------------------------------------------------------ la lista

    /// <summary>La primera tarjeta, saltando cabeceras; -1 si no hay.</summary>
    public static int PrimeraTarjeta(IReadOnlyList<bool> esTarjeta)
    {
        for (int i = 0; i < esTarjeta.Count; i++)
        {
            if (esTarjeta[i]) return i;
        }

        return -1;
    }

    /// <summary>
    /// Que tarjeta queda elegida despues de borrar la que estaba en
    /// <paramref name="donde"/>, con la lista ya rehecha: la que ocupa su
    /// sitio, o la ultima si se borro la ultima, saltando cabeceras de
    /// grupo. -1 si ya no queda ninguna.
    ///
    /// Es lo que deja borrar varias seguidas con Supr sin volver a buscar
    /// por donde iba.
    /// </summary>
    public static int TrasBorrar(IReadOnlyList<bool> esTarjeta, int donde)
    {
        if (esTarjeta.Count == 0) return -1;

        int i = Math.Clamp(donde, 0, esTarjeta.Count - 1);

        // Hacia abajo primero: es lo que ocupa su sitio.
        for (int j = i; j < esTarjeta.Count; j++)
        {
            if (esTarjeta[j]) return j;
        }

        // Si no quedan debajo, la ultima de las de arriba.
        for (int j = i - 1; j >= 0; j--)
        {
            if (esTarjeta[j]) return j;
        }

        return -1;
    }

    // ---------------------------------------------------- los apuntes

    /// <summary>Que hacer con el apunte abierto al guardarlo.</summary>
    public enum AlGuardar
    {
        /// <summary>No hay nada nuevo que escribir.</summary>
        Nada,

        /// <summary>Hay cambios: se escriben.</summary>
        Guardar,

        /// <summary>
        /// Se deja sin texto ni nombre: se borra, como en las notas rapidas
        /// de Windows. Abrir uno nuevo y no escribir no deja una tarjeta
        /// vacia.
        /// </summary>
        Borrar,
    }

    /// <param name="alSalir">
    /// Si se esta dejando el apunte —volver a la lista, cambiar de pestaña,
    /// esconder el panel, cerrar pastepad— o es el guardado automatico de
    /// mientras se escribe.
    ///
    /// **Solo se borra al salir.** Hasta la 4.18.0 tambien borraba el
    /// guardado automatico: quien vaciaba un apunte para reescribirlo y
    /// paraba un momento se quedaba sin el, y todo lo que escribia despues
    /// ya no se guardaba en ningun sitio.
    /// </param>
    public static AlGuardar QueHacerConApunte(
        string texto, string nombre, bool hayCambios, bool alSalir)
    {
        bool vacio = texto.Trim().Length == 0 && nombre.Trim().Length == 0;

        if (vacio) return alSalir ? AlGuardar.Borrar : AlGuardar.Nada;

        return hayCambios ? AlGuardar.Guardar : AlGuardar.Nada;
    }
}
