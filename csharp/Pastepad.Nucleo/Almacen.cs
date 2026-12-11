using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pastepad.Nucleo;

/// <summary>
/// Todo el estado de la aplicacion en un solo sitio. Antes cada parte
/// de la interfaz leia y escribia los archivos por su cuenta; ahora
/// pasan por aqui, que es lo unico que toca el disco.
/// </summary>
public sealed class Almacen
{
    /// <summary>Cada cuanto se vuelca el historial pendiente.</summary>
    public static readonly TimeSpan IntervaloVolcado = TimeSpan.FromSeconds(3);

    static readonly JsonSerializerOptions _formato = new()
    {
        WriteIndented = true,
        IndentSize = 1,
        // Equivale al ensure_ascii=False de Python: las tildes y los
        // acentos se escriben tal cual en vez de como \uXXXX.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Cualquier fallo que el almacen se traga para poder seguir. La
    /// aplicacion lo engancha a su registro: ningun catch mudo, que fue
    /// la razon de que el fallo del atajo pasara tres intentos sin
    /// diagnostico.
    /// </summary>
    public event Action<string, Exception>? Incidencia;

    /// <summary>
    /// Lo que merece una linea en el registro sin ser un fallo: sobre
    /// todo, que una lectura que habia fallado saliera bien al reintento.
    /// Ese dato es el que cierra el diagnostico de por que a veces no se
    /// podia leer el historial.
    /// </summary>
    public event Action<string>? Aviso;

    /// <summary>
    /// Cuantas veces se reintenta una lectura que da <see
    /// cref="IOException"/>, y cuanto se espera entre una y otra.
    ///
    /// La hipotesis del fallo abierto es una violacion de uso compartido
    /// con la instancia anterior todavia muriendose: el archivo se libera
    /// en milisegundos. Si es eso, el segundo intento entra y el registro
    /// lo dice; si no lo es, tres intentos cuestan 200 ms una vez en el
    /// arranque y no se pierde nada.
    /// </summary>
    const int Intentos = 3;

    static readonly TimeSpan EsperaEntreIntentos = TimeSpan.FromMilliseconds(100);

    public Rutas Rutas { get; }

    public List<string> Carpetas { get; private set; } = [];
    public List<Snippet> Snippets { get; private set; } = [];
    public List<Entrada> Hist { get; set; } = [];

    /// <summary>
    /// Los apuntes del bloc, lo ultimo tocado primero. Nunca se pegan;
    /// ver <see cref="Nota"/>.
    /// </summary>
    public List<Nota> Notas { get; private set; } = [];

    JsonObject _prefs = [];

    bool _histSucio;
    long _ultimoVolcado;

    /// <summary>
    /// Archivos que existen pero no se pudieron leer. Sobre estos NO se
    /// escribe: hacerlo cambiaria "no pude leer tus datos" por "acabo de
    /// borrarlos".
    ///
    /// Paso de verdad: una instancia arranco sin poder acceder a su
    /// carpeta, mostro un historial vacio, y al cerrarse guardo ese
    /// vacio encima de las entradas reales. En silencio absoluto,
    /// porque el registro de errores vivia en la misma carpeta que
    /// tampoco funcionaba.
    /// </summary>
    readonly HashSet<string> _ilegibles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// True si algun archivo existia y no se pudo leer. Cuando pasa, lo
    /// cargado NO es el estado real del usuario.
    /// </summary>
    public bool LecturaIncompleta => _ilegibles.Count > 0;

    /// <summary>
    /// Por que esta sesion no debe escribir NADA, si es el caso.
    ///
    /// Es mas fuerte que <see cref="_ilegibles"/>: aquello protege los
    /// archivos que no se pudieron leer, uno a uno, y esto para la
    /// sesion entera. Se usa cuando lo que falla no es un archivo sino
    /// el sitio: si lo que se lee no es lo que el usuario tiene, lo que
    /// se escriba tampoco ira donde el usuario cree.
    /// </summary>
    string? _congelado;

    /// <summary>
    /// Deja la sesion en solo lectura, para siempre. No hay vuelta
    /// atras a proposito: quien decide esto lo hace al arrancar y con
    /// motivo, y una sesion que se descongela sola es justo la que
    /// acabaria escribiendo donde no debe.
    /// </summary>
    public void Congelar(string motivo)
    {
        _congelado ??= motivo;
        Aviso?.Invoke("almacen congelado: " + motivo);
    }

    public bool Congelado => _congelado is not null;

    /// <summary>
    /// Que contarle al usuario, si hay algo que contarle. La interfaz
    /// tiene que enseñarlo: un fallo de datos que no se ve es peor que
    /// uno que se ve.
    ///
    /// El congelado va primero porque explica el otro: cuando los
    /// archivos que se ven no son los del usuario, «no pude leer tus
    /// datos» describe el sintoma y no la causa.
    /// </summary>
    public string? Problema => _congelado ?? (LecturaIncompleta
        ? "No pude leer tus datos guardados ("
          + string.Join(", ", _ilegibles.Select(Path.GetFileName))
          + "). Para no perderlos, no voy a escribir sobre ellos: lo de "
          + "esta sesion no se guardara. Cierra el programa y vuelve a "
          + "abrirlo."
        : null);

    /// <summary>
    /// Los dos avisadores se reciben aqui y no se enganchan despues a
    /// proposito: todas las lecturas pasan en este constructor. Suscrito
    /// desde fuera, el registro se perdia entero justo el dia que hacia
    /// falta —el arranque en el que no se pudo leer el historial es el
    /// unico que tiene algo que contar— y quedaba un Problema en pantalla
    /// sin una sola linea en errores.log que lo explicara.
    /// </summary>
    public Almacen(
        Rutas? rutas = null,
        Action<string, Exception>? incidencia = null,
        Action<string>? aviso = null)
    {
        if (incidencia is not null) Incidencia += incidencia;
        if (aviso is not null) Aviso += aviso;

        Rutas = rutas ?? Rutas.Predeterminadas();

        _prefs = Leer<JsonObject>(Rutas.Preferencias) ?? [];
        Hist = Leer<List<Entrada>>(Rutas.Historial) ?? [];

        Notas = Leer<List<Nota>>(Rutas.Notas) ?? [];
        OrdenarNotas();

        // Los apuntes de antes de la 4.15.0 traen "texto" y no "runs".
        foreach (var n in Notas)
        {
            if (n.Runs.Count == 0)
                n.Runs = [Modelo.CrearFragmento(n.Texto ?? "")];

            n.Texto = null;
        }

        var coleccion = Leer<Coleccion>(Rutas.Datos) ?? new Coleccion();
        Carpetas = coleccion.Categorias;
        Snippets = coleccion.Snippets;

        // Los snippets de versiones viejas traen "texto" y no "runs".
        foreach (var s in Snippets)
        {
            if (s.Runs.Count == 0)
                s.Runs = [Modelo.CrearFragmento(s.Texto ?? "")];
        }
    }

    // ------------------------------------------------------- archivos

    /// <summary>
    /// Que el archivo no exista es normal: primer arranque. Que exista y
    /// no se pueda leer es otra cosa muy distinta, y hay que
    /// distinguirlas — de eso depende que se escriba encima o no.
    ///
    /// Se abre una sola vez en lugar de preguntar con File.Exists y leer
    /// despues. La referencia de .NET lo dice literal: File.Exists
    /// devuelve false si no hay permiso para leer, y no lanza. Con la
    /// pregunta delante, un archivo al que se nos deniega el acceso
    /// pasaba por "primer arranque": el programa cargaba un historial
    /// vacio, no lo marcaba como ilegible, y al cerrarse lo escribia
    /// encima del bueno. Abriendolo, "no existe" y "no puedo" llegan como
    /// dos excepciones distintas y no hay forma de confundirlas.
    /// </summary>
    T? Leer<T>(string ruta) where T : class
    {
        for (int intento = 1; ; intento++)
        {
            try
            {
                // FileShare.ReadWrite: solo se lee, y bloquear a quien
                // esta escribiendo no ayudaria a nadie.
                using var flujo = new FileStream(
                    ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

                var dato = JsonSerializer.Deserialize<T>(flujo);

                if (intento > 1)
                {
                    Aviso?.Invoke($"{ruta} se leyo bien al intento {intento} "
                                + $"de {Intentos}");
                }

                return dato;
            }
            catch (Exception e) when (e is FileNotFoundException
                                        or DirectoryNotFoundException)
            {
                // El unico caso benigno, y el unico que no se marca.
                return null;
            }
            catch (IOException e) when (intento < Intentos)
            {
                Incidencia?.Invoke(
                    $"no se pudo leer {ruta} (intento {intento} de {Intentos}); "
                    + $"se reintenta en {EsperaEntreIntentos.TotalMilliseconds:F0} ms",
                    e);

                Thread.Sleep(EsperaEntreIntentos);
            }
            catch (Exception e)
            {
                // Cualquier otra cosa es ilegible, sin lista de tipos que
                // acertar: el programa arranca igual, pero a partir de
                // aqui este archivo no se toca. Equivocarse por este lado
                // cuesta una sesion; por el otro, el historial entero.
                Incidencia?.Invoke($"no se pudo leer {ruta}; no se escribira "
                                 + "sobre el en toda la sesion", e);
                _ilegibles.Add(ruta);
                return null;
            }
        }
    }

    /// <summary>
    /// Escribe primero en un archivo aparte y luego lo mueve. Si el
    /// programa se cierra a mitad de la escritura, el archivo bueno
    /// sigue intacto en vez de quedar cortado.
    /// </summary>
    bool Escribir<T>(string ruta, T datos)
    {
        // Sesion congelada: no se escribe nada, en ningun archivo.
        //
        // Este es el unico sitio por el que pasan TODAS las escrituras,
        // asi que es el unico donde la garantia se puede dar de verdad.
        // Ponerlo en Volcar dejaria fuera lo que se guarda al instante
        // —fijar, borrar, vaciar—, que es justo lo que el usuario hace a
        // proposito y lo que mas duele perder.
        if (_congelado is not null)
        {
            Incidencia?.Invoke(
                $"no se escribe {ruta}: {_congelado}",
                new InvalidOperationException("almacen congelado"));

            return false;
        }

        // Lo que no se pudo leer no se sobrescribe. Preferimos perder lo
        // de esta sesion a perder lo de todas las anteriores.
        if (_ilegibles.Contains(ruta))
        {
            Incidencia?.Invoke(
                $"no se escribe {ruta}: no se pudo leer al arrancar",
                new InvalidOperationException("archivo marcado como ilegible"));

            return false;
        }

        string temporal = ruta + ".tmp";

        try
        {
            string carpeta = Path.GetDirectoryName(ruta) ?? "";
            if (carpeta.Length > 0) Directory.CreateDirectory(carpeta);

            File.WriteAllText(temporal,
                JsonSerializer.Serialize(datos, _formato));

            File.Move(temporal, ruta, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException
                                    or UnauthorizedAccessException
                                    or NotSupportedException)
        {
            Incidencia?.Invoke($"no se pudo escribir {ruta}", e);

            try
            {
                if (File.Exists(temporal)) File.Delete(temporal);
            }
            catch (IOException borrado)
            {
                Incidencia?.Invoke($"no se pudo limpiar {temporal}", borrado);
            }

            return false;
        }
    }

    // --------------------------------------------------- preferencias

    public T? Pref<T>(string clave, T? defecto = default)
    {
        if (!_prefs.TryGetPropertyValue(clave, out var valor) || valor is null)
            return defecto;

        try
        {
            return valor.GetValue<T>();
        }
        catch (Exception e) when (e is InvalidOperationException
                                    or FormatException)
        {
            Incidencia?.Invoke($"preferencia '{clave}' con tipo raro", e);
            return defecto;
        }
    }

    public void PonerPref<T>(string clave, T valor)
    {
        _prefs[clave] = JsonValue.Create(valor);
        Escribir(Rutas.Preferencias, _prefs);
    }

    // -------------------------------------------------------- guardar

    public void GuardarDatos() => Escribir(Rutas.Datos, new Coleccion
    {
        Categorias = Carpetas,
        Snippets = Snippets,
    });

    /// <summary>
    /// Marca el historial como pendiente; el disco puede esperar. Antes
    /// cada copia reescribia el JSON entero: con 80 entradas de 20 KB
    /// son 7,8 ms y 1,2 MB en cada Ctrl+C.
    ///
    /// Con <paramref name="ya"/> se escribe en el acto: lo que el
    /// usuario hizo a proposito (fijar, borrar, vaciar) tiene que
    /// sobrevivir aunque el programa muera un segundo despues. Lo que se
    /// difiere es solo la captura automatica del portapapeles.
    /// </summary>
    public void GuardarHist(bool ya = false)
    {
        _histSucio = true;
        if (ya) Volcar(true);
    }

    /// <summary>Hay historial en memoria que todavia no esta en disco.</summary>
    public bool HistPendiente => _histSucio;

    /// <summary>
    /// Escribe el historial pendiente. True si toco el disco.
    /// </summary>
    public bool Volcar(bool forzar = false)
    {
        if (!_histSucio) return false;

        long ahora = Stopwatch.GetTimestamp();

        if (!forzar &&
            Stopwatch.GetElapsedTime(_ultimoVolcado, ahora) < IntervaloVolcado)
            return false;

        // Solo se da por escrito si se escribio. Hasta la 4.18.0 se
        // marcaba limpio aunque la escritura fallara —el antivirus o una
        // copia de seguridad con el archivo abierto—, y como ya no habia
        // nada pendiente, ni el siguiente volcado ni el del cierre lo
        // volvian a intentar: esas copias se perdian.
        //
        // Con la sesion congelada no se va a escribir nunca, y darlo por
        // pendiente solo haria reintentar para siempre.
        if (!Escribir(Rutas.Historial, Hist) && !Congelado) return false;

        _histSucio = false;
        _ultimoVolcado = ahora;
        return true;
    }

    // ------------------------------------------------------- carpetas

    public bool CrearCarpeta(string nombre)
    {
        if (string.IsNullOrEmpty(nombre) || Carpetas.Contains(nombre))
            return false;

        Carpetas.Add(nombre);
        GuardarDatos();
        return true;
    }

    public bool RenombrarCarpeta(string viejo, string nuevo)
    {
        if (string.IsNullOrEmpty(nuevo) ||
            Carpetas.Contains(nuevo) ||
            !Carpetas.Contains(viejo))
            return false;

        Carpetas[Carpetas.IndexOf(viejo)] = nuevo;

        foreach (var s in Snippets)
        {
            if (s.Categoria == viejo) s.Categoria = nuevo;
        }

        GuardarDatos();
        return true;
    }

    /// <summary>
    /// Quita y renombra varias carpetas de una vez, como las deja el
    /// dialogo «Editar carpetas». Devuelve los nombres nuevos que no se
    /// pudieron poner porque ya los tiene otra carpeta que se queda.
    ///
    /// De una sola pasada y no renombre a renombre, que es como se hacia
    /// hasta la 4.18.0. Asi fallaban dos cosas que el dialogo permite:
    /// intercambiar dos nombres (A↔B: al poner B a la primera, B todavia
    /// existia) y renombrar a un nombre cuya carpeta se quitaba despues en
    /// la misma lista. Aqui se quita primero, y los renombres pasan por un
    /// nombre provisional que ninguna carpeta puede tener.
    /// </summary>
    public List<string> CambiarCarpetas(
        IEnumerable<string> quitar, IEnumerable<(string Viejo, string Nuevo)> renombrar)
    {
        var fallidos = new List<string>();

        foreach (var nombre in quitar)
        {
            foreach (var s in ContenidoDe(nombre)) Snippets.Remove(s);
            Carpetas.Remove(nombre);
        }

        var pendientes = renombrar
            .Where(r => r.Viejo != r.Nuevo && !string.IsNullOrEmpty(r.Nuevo)
                        && Carpetas.Contains(r.Viejo))
            .ToList();

        // Primera pasada: cada una a un nombre que no puede chocar con nada.
        var provisional = new Dictionary<string, (string Viejo, string Nuevo)>();

        for (int i = 0; i < pendientes.Count; i++)
        {
            string tmp = "\u0000provisional\u0000" + i;
            Mover(pendientes[i].Viejo, tmp);
            provisional[tmp] = pendientes[i];
        }

        // Segunda: a su nombre final, o de vuelta al suyo si ese nombre lo
        // tiene una carpeta que se queda.
        foreach (var (tmp, r) in provisional)
        {
            if (Carpetas.Contains(r.Nuevo))
            {
                Mover(tmp, r.Viejo);
                fallidos.Add(r.Nuevo);
                continue;
            }

            Mover(tmp, r.Nuevo);
        }

        GuardarDatos();
        return fallidos;

        void Mover(string de, string a)
        {
            Carpetas[Carpetas.IndexOf(de)] = a;

            foreach (var s in Snippets)
            {
                if (s.Categoria == de) s.Categoria = a;
            }
        }
    }

    public List<Snippet> ContenidoDe(string carpeta) =>
        Snippets.Where(s => s.Categoria == carpeta).ToList();

    /// <summary>Se lleva la carpeta y todo lo que tenga dentro.</summary>
    public int BorrarCarpeta(string carpeta)
    {
        var dentro = ContenidoDe(carpeta);

        foreach (var s in dentro) Snippets.Remove(s);

        Carpetas.Remove(carpeta);
        GuardarDatos();
        return dentro.Count;
    }

    // ---------------------------------------------------------- notas

    /// <summary>
    /// Lo ultimo tocado, arriba. Se ordena por la cadena ISO-8601 tal
    /// cual: ese formato esta hecho para que el orden alfabetico y el
    /// cronologico sean el mismo, y asi no hay que interpretar fechas
    /// —que es donde se cuelan los problemas de region— solo para
    /// ordenar. Una nota sin fecha, de un archivo escrito a mano, cae al
    /// final en vez de romper nada.
    /// </summary>
    void OrdenarNotas() =>
        Notas = Notas.OrderByDescending(n => Instante(n.Editada)).ToList();

    /// <summary>
    /// El momento de una fecha guardada, para ordenar. Comparar las
    /// cadenas tal cual —como se hacia hasta la 4.18.0— falla cuando dos
    /// fechas llevan distinto desfase: la noche del cambio de hora, una
    /// edicion a las 02:30+02:00 quedaba por encima de otra posterior a
    /// las 02:10+01:00. Se interpreta con la cultura invariante, que es en
    /// la que se escribe, asi que la region del equipo no entra.
    /// </summary>
    static DateTime Instante(string iso) =>
        DateTimeOffset.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture,
                                System.Globalization.DateTimeStyles.None, out var cuando)
            ? cuando.UtcDateTime
            : DateTime.MinValue;

    public void GuardarNotas()
    {
        OrdenarNotas();
        Escribir(Rutas.Notas, Notas);
    }

    public void AnadirNota(Nota nota)
    {
        Notas.Add(nota);
        GuardarNotas();
    }

    /// <summary>
    /// Cambia el texto de un apunte que ya existe y lo sube al principio.
    /// Se busca por referencia y no por indice: la lista se reordena en
    /// cada guardado, y un indice tomado antes de reordenar apunta a otra
    /// nota.
    /// </summary>
    public bool CambiarNota(
        Nota nota, IReadOnlyList<Fragmento> runs, string cuando,
        string? titulo = null)
    {
        if (!Notas.Contains(nota)) return false;

        nota.Runs = Modelo.LimpiarRuns(runs);
        if (titulo is not null) nota.Titulo = titulo.Trim();
        nota.Editada = cuando;

        GuardarNotas();
        return true;
    }

    /// <summary>
    /// Los apuntes que coinciden con lo escrito, los mas parecidos
    /// primero. Solo se llama desde la pestaña de apuntes: en el buscador
    /// general no salen, porque ahi todo lo que aparece se puede pegar y
    /// un apunte no.
    ///
    /// El nombre pesa mas que el cuerpo —eso lo hace Puntuar—, que es lo
    /// que pone el apunte el primero cuando lo llamas por su nombre,
    /// aunque esas mismas letras aparezcan dentro de otros diez.
    /// </summary>
    public List<Nota> BuscarNotas(string consulta)
    {
        var palabras = Busqueda.Palabras(consulta);
        if (palabras.Length == 0) return Notas;

        return Notas
            .Select(n => (Nota: n, Punto: Busqueda.Puntuar(
                palabras,
                Busqueda.Normalizar(Modelo.NombreDe(n)),
                Busqueda.Normalizar(Modelo.TextoDe(n.Runs)))))
            .Where(x => x.Punto is not null)
            .OrderByDescending(x => x.Punto!.Value)
            .Select(x => x.Nota)
            .ToList();
    }

    /// <summary>
    /// Cambia el color de una nota sin tocar su fecha: pintarla no es
    /// escribirla, y no tiene por que subirla al principio de la lista.
    /// </summary>
    public bool CambiarColor(Nota nota, string color)
    {
        if (!Notas.Contains(nota) || !ColoresNota.Todos.Contains(color))
            return false;

        nota.Color = color == ColoresNota.PorDefecto ? null : color;

        GuardarNotas();
        return true;
    }

    public bool BorrarNota(Nota nota)
    {
        if (!Notas.Remove(nota)) return false;

        GuardarNotas();
        return true;
    }

    // ------------------------------------------------------- snippets

    public void AnadirSnippet(Snippet snippet)
    {
        CrearCarpeta(snippet.Categoria);
        Snippets.Add(snippet);
        GuardarDatos();
    }

    /// <summary>
    /// Deja la carpeta con exactamente estos guardados, en este orden.
    /// Lo de fuera de la carpeta no se toca y conserva su sitio.
    ///
    /// De una sola escritura: guardar 3000 notas quitando cien no puede
    /// ser tres mil borrados y tres mil altas, cada uno serializando el
    /// archivo entero.
    /// </summary>
    public void ReemplazarContenido(string carpeta, IReadOnlyList<Snippet> nuevos)
    {
        int donde = Snippets.FindIndex(s => s.Categoria == carpeta);

        var fuera = Snippets.Where(s => s.Categoria != carpeta).ToList();

        // La carpeta vuelve donde empezaba: sin esto, editarla la mandaba
        // al final de snippets.json y el orden de la pestana cambiaba
        // solo por haber abierto el editor.
        fuera.InsertRange(donde < 0 ? fuera.Count : Math.Min(donde, fuera.Count),
                          nuevos);

        Snippets = fuera;

        if (!Carpetas.Contains(carpeta)) Carpetas.Add(carpeta);

        GuardarDatos();
    }

    public bool ReemplazarSnippet(Snippet viejo, Snippet nuevo)
    {
        int i = Snippets.IndexOf(viejo);
        if (i < 0) return false;

        Snippets[i] = nuevo;
        CrearCarpeta(nuevo.Categoria);
        GuardarDatos();
        return true;
    }

    // ------------------------------------------------------ historial

    /// <summary>
    /// Mete algo copiado al principio, debajo de los fijados.
    /// </summary>
    public bool Anotar(Entrada entrada)
    {
        // Solo mira las cuatro ultimas copias: repetir algo copiado hace
        // veinte entradas es legitimo, repetir lo de hace un momento es
        // casi siempre el mismo Ctrl+C contado dos veces.
        foreach (var x in UltimasCopias())
        {
            if (entrada.Tipo == Entrada.Texto_ && x.Texto == entrada.Texto)
                return false;
        }

        // Delante de la primera sin fijar, que es donde empiezan las
        // copias. No en el puesto «numero de fijadas»: fijar no mueve la
        // entrada, asi que las fijadas no tienen por que estar todas al
        // principio, y contando se metia la copia nueva debajo de otras
        // mas viejas.
        int sitio = Hist.FindIndex(x => !x.Pin);
        Hist.Insert(sitio < 0 ? Hist.Count : sitio, entrada);

        Recortar();
        GuardarHist();
        return true;
    }

    /// <summary>
    /// Deja solo las ultimas MaxHist sueltas. Las fijadas no cuentan.
    /// </summary>
    void Recortar()
    {
        var libres = Hist.Where(x => !x.Pin).ToList();

        foreach (var viejo in libres.Skip(Config.MaxHist))
        {
            BorrarImagen(viejo);
            Hist.Remove(viejo);
        }
    }

    void BorrarImagen(Entrada entrada)
    {
        if (!entrada.EsImagen || string.IsNullOrEmpty(entrada.Ruta)) return;

        // Si el historial no se va a poder escribir —sesion congelada, o
        // un historial.json que no se pudo leer—, el del disco sigue
        // apuntando a esta imagen: borrarla lo dejaria con una entrada
        // rota. Que sobre un archivo es mejor.
        if (Congelado || _ilegibles.Contains(Rutas.Historial)) return;

        try
        {
            File.Delete(entrada.Ruta);
        }
        catch (Exception e) when (e is IOException
                                    or UnauthorizedAccessException)
        {
            // Que quede un bmp huerfano no justifica perder la entrada.
            Incidencia?.Invoke($"no se pudo borrar {entrada.Ruta}", e);
        }
    }

    public void Fijar(Entrada entrada)
    {
        entrada.Pin = !entrada.Pin;
        GuardarHist(true);
    }

    public bool Borrar(Elemento elemento)
    {
        switch (elemento)
        {
            case Entrada entrada:
                BorrarImagen(entrada);
                if (!Hist.Remove(entrada)) return false;
                GuardarHist(true);
                return true;

            case Snippet snippet:
                if (!Snippets.Remove(snippet)) return false;
                GuardarDatos();
                return true;

            // Tambien por aqui, y no solo por BorrarNota: el menu de la
            // fila y el borrado en bloque pasan por este metodo. Sin el
            // caso, el apunte se quitaba de la pantalla al refrescar y
            // reaparecia al abrir el panel, porque nunca se toco el
            // archivo.
            case Nota nota:
                return BorrarNota(nota);

            default:
                return false;
        }
    }

    public int BorrarVarios(IEnumerable<Elemento> elementos) =>
        elementos.Count(Borrar);

    /// <summary>Los fijados sobreviven: para eso estan.</summary>
    public void VaciarHistorial()
    {
        foreach (var x in Hist)
        {
            if (!x.Pin) BorrarImagen(x);
        }

        Hist = Hist.Where(x => x.Pin).ToList();
        GuardarHist(true);
    }

    public List<Entrada> HistOrdenado() =>
        [.. Hist.Where(x => x.Pin), .. Hist.Where(x => !x.Pin)];

    /// <summary>
    /// True si entre las ultimas entradas ya hay una imagen con esa
    /// huella. Mismo criterio que con el texto en <see cref="Anotar"/>:
    /// repetir lo de hace un momento es casi siempre la misma copia
    /// contada dos veces.
    /// </summary>
    public bool ImagenReciente(string firma) =>
        UltimasCopias().Any(x => x.EsImagen && x.Firma == firma);

    /// <summary>
    /// Las cuatro copias mas recientes, sin contar las fijadas. Hasta la
    /// 4.18.0 se miraban las cuatro primeras del historial, fijadas
    /// incluidas: con cuatro fijadas no quedaba hueco para ninguna copia, y
    /// las capturas de Recortes volvian a guardarse dos veces.
    /// </summary>
    IEnumerable<Entrada> UltimasCopias() => Hist.Where(x => !x.Pin).Take(4);

    /// <summary>
    /// Guarda una imagen y la anota en el historial. Recibe los bytes ya
    /// convertidos —PNG, o BMP si la conversion fallo—: convertir
    /// imagenes es cosa de la capa grafica, y este ensamblado no la
    /// conoce.
    ///
    /// False sin tocar el disco si la misma imagen se acaba de guardar.
    /// Antes de la 4.17.0 cada captura de Recortes dejaba dos archivos de
    /// 9 MB, y en un equipo con antivirus cada uno se escanea entero.
    /// </summary>
    public bool GuardarImagen(byte[] datos, string extension = "bmp", string? firma = null)
    {
        if (firma is not null && ImagenReciente(firma)) return false;

        // Por aqui no pasa Escribir<T>, que es donde se corta lo demas:
        // sin esta linea una sesion congelada seguia llenando la carpeta
        // de imagenes de otro sitio.
        if (Congelado) return false;

        try
        {
            Directory.CreateDirectory(Rutas.Imagenes);

            string ruta = Path.Combine(
                Rutas.Imagenes,
                $"img_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.{extension}");

            File.WriteAllBytes(ruta, datos);

            return Anotar(new Entrada
            {
                Tipo = Entrada.Imagen,
                Ruta = ruta,
                Firma = firma,
            });
        }
        catch (Exception e) when (e is IOException
                                    or UnauthorizedAccessException)
        {
            Incidencia?.Invoke("no se pudo guardar la imagen", e);
            return false;
        }
    }
}
