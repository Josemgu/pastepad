using Pastepad.Nucleo;

namespace Pastepad.Nucleo.Pruebas;

/// <summary>
/// Las 19 pruebas de prueba.py, traducidas una por una y con el mismo
/// nombre. Son la especificacion ejecutable del modelo: si estas pasan,
/// la logica esta portada.
///
/// Corren sin abrir ninguna ventana y sin el Windows App SDK. Esa es la
/// ventaja de tener el nucleo separado de la interfaz, y es lo que
/// permitio migrar de tkinter a Flet reutilizando 906 lineas.
/// </summary>
public abstract class BaseConCarpetaTemporal
{
    protected string Temporal { get; private set; } = "";
    protected Rutas Rutas { get; private set; } = null!;

    [TestInitialize]
    public void Preparar()
    {
        Temporal = Path.Combine(
            Path.GetTempPath(), "pastepad-pruebas-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(Temporal);
        Rutas = Rutas.EnCarpeta(Temporal);
    }

    [TestCleanup]
    public void Limpiar()
    {
        try
        {
            if (Directory.Exists(Temporal)) Directory.Delete(Temporal, true);
        }
        catch (IOException)
        {
            // Una carpeta temporal que sobrevive no invalida la prueba.
        }
    }
}

[TestClass]
public sealed class PruebaModelo : BaseConCarpetaTemporal
{
    Almacen Nuevo() => new(Rutas);

    [TestMethod]
    public void test_crear_y_borrar_carpeta()
    {
        var a = Nuevo();

        a.CrearCarpeta("Trabajo");

        a.AnadirSnippet(new Snippet
        {
            Titulo = "uno",
            Categoria = "Trabajo",
            Runs = [Modelo.CrearFragmento("hola")],
        });

        a.AnadirSnippet(new Snippet
        {
            Titulo = "dos",
            Categoria = "Trabajo",
            Runs = [Modelo.CrearFragmento("adios")],
        });

        Assert.HasCount(2, a.ContenidoDe("Trabajo"));

        int borrados = a.BorrarCarpeta("Trabajo");

        Assert.AreEqual(2, borrados);
        CollectionAssert.DoesNotContain(a.Carpetas, "Trabajo");
        Assert.IsEmpty(a.Snippets);
    }

    [TestMethod]
    public void test_renombrar_arrastra_contenido()
    {
        var a = Nuevo();

        a.CrearCarpeta("Vieja");

        a.AnadirSnippet(new Snippet
        {
            Titulo = "x",
            Categoria = "Vieja",
            Runs = [Modelo.CrearFragmento("y")],
        });

        Assert.IsTrue(a.RenombrarCarpeta("Vieja", "Nueva"));
        Assert.AreEqual("Nueva", a.Snippets[0].Categoria);
    }

    [TestMethod]
    public void test_no_renombrar_a_uno_existente()
    {
        var a = Nuevo();

        a.CrearCarpeta("A");
        a.CrearCarpeta("B");

        Assert.IsFalse(a.RenombrarCarpeta("A", "B"));
    }

    [TestMethod]
    public void test_fijados_sobreviven_al_recorte()
    {
        var a = Nuevo();

        var fijo = new Entrada
        {
            Tipo = Entrada.Texto_,
            Texto = "importante",
            Pin = true,
        };

        a.Hist.Add(fijo);

        for (int i = 0; i < Config.MaxHist + 20; i++)
        {
            a.Anotar(new Entrada
            {
                Tipo = Entrada.Texto_,
                Texto = $"relleno {i}",
            });
        }

        CollectionAssert.Contains(a.Hist, fijo);

        int libres = a.Hist.Count(x => !x.Pin);
        Assert.IsLessThanOrEqualTo(Config.MaxHist, libres,
            $"quedaron {libres} sueltas, el tope es {Config.MaxHist}");
    }

    [TestMethod]
    public void test_vaciar_respeta_fijados()
    {
        var a = Nuevo();

        a.Hist =
        [
            new Entrada { Tipo = Entrada.Texto_, Texto = "a", Pin = true },
            new Entrada { Tipo = Entrada.Texto_, Texto = "b" },
        ];

        a.VaciarHistorial();

        Assert.HasCount(1, a.Hist);
    }

    [TestMethod]
    public void test_no_repite_lo_recien_copiado()
    {
        var a = Nuevo();

        Assert.IsTrue(a.Anotar(
            new Entrada { Tipo = Entrada.Texto_, Texto = "igual" }));

        Assert.IsFalse(a.Anotar(
            new Entrada { Tipo = Entrada.Texto_, Texto = "igual" }));
    }

    [TestMethod]
    public void test_escritura_atomica()
    {
        var a = Nuevo();
        a.CrearCarpeta("Persistente");

        var otro = Nuevo();

        CollectionAssert.Contains(otro.Carpetas, "Persistente");
    }
}

[TestClass]
public sealed class PruebaPlantillas
{
    [TestMethod]
    public void test_campos_en_orden_sin_repetir()
    {
        const string t = "Hola [[nombre]], sobre [[tema]] y otra vez [[nombre]].";

        CollectionAssert.AreEqual(
            new[] { "nombre", "tema" }, Modelo.CamposDe(t));
    }

    [TestMethod]
    public void test_rellenar()
    {
        var f = new[] { Modelo.CrearFragmento("Hola [[nombre]]") };

        var r = Modelo.Rellenar(f, new Dictionary<string, string>
        {
            ["nombre"] = "Ana",
        });

        Assert.AreEqual("Hola Ana", Modelo.TextoDe(r));
    }

    /// <summary>
    /// Con barra de formato, un guardado tiene varios fragmentos y el
    /// corte cae donde el usuario puso la negrita. Un [[campo]] partido
    /// en tres no lo veia el reemplazo de antes y se pegaba con los
    /// corchetes dentro.
    /// </summary>
    [TestMethod]
    public void test_rellenar_un_campo_partido_entre_fragmentos()
    {
        var f = new[]
        {
            Modelo.CrearFragmento("Hola [["),
            Modelo.CrearFragmento("nombre", negrita: 1),
            Modelo.CrearFragmento("]], que tal"),
        };

        var r = Modelo.Rellenar(f, new Dictionary<string, string> { ["nombre"] = "Ana" });

        Assert.AreEqual("Hola Ana, que tal", Modelo.TextoDe(r));
        Assert.DoesNotContain("[[", Modelo.TextoDe(r));
    }

    /// <summary>
    /// Y el resto del formato no se mueve: lo que estaba en negrita sigue
    /// en negrita despues de rellenar.
    /// </summary>
    [TestMethod]
    public void test_rellenar_conserva_el_formato_de_alrededor()
    {
        var f = new[]
        {
            Modelo.CrearFragmento("Estimado "),
            Modelo.CrearFragmento("[[cliente]]", negrita: 1, color: "#C00000"),
            Modelo.CrearFragmento(": adjunto el informe de [[mes]]."),
        };

        var r = Modelo.Rellenar(f, new Dictionary<string, string>
        {
            ["cliente"] = "Ana Perez",
            ["mes"] = "julio",
        });

        Assert.AreEqual(
            "Estimado Ana Perez: adjunto el informe de julio.", Modelo.TextoDe(r));

        var enNegrita = r.Single(x => x.B == 1);
        Assert.AreEqual("Ana Perez", enNegrita.T);
        Assert.AreEqual("#C00000", enNegrita.C);
    }

    /// <summary>
    /// Rellenar no puede multiplicar los fragmentos: sin unir los trozos
    /// seguidos con el mismo formato, cada pegado dejaba uno por pieza.
    /// </summary>
    [TestMethod]
    public void test_rellenar_no_multiplica_los_fragmentos()
    {
        var f = new[] { Modelo.CrearFragmento("a [[x]] b [[x]] c") };

        var r = Modelo.Rellenar(f, new Dictionary<string, string> { ["x"] = "1" });

        Assert.AreEqual("a 1 b 1 c", Modelo.TextoDe(r));
        Assert.HasCount(1, r);
    }

    [TestMethod]
    public void test_una_linea_corta_bien()
    {
        string largo = string.Concat(Enumerable.Repeat("palabra ", 5000));

        Assert.IsLessThanOrEqualTo(43, Modelo.UnaLinea(largo, 40).Length);
    }
}

[TestClass]
public sealed class PruebaBusqueda : BaseConCarpetaTemporal
{
    [TestMethod]
    public void test_ignora_tildes()
    {
        Assert.AreEqual("informacion", Busqueda.Normalizar("información"));
    }

    [TestMethod]
    public void test_palabras_en_cualquier_orden()
    {
        var p = Busqueda.Puntuar(["rep", "men"], "reporte mensual", "");

        Assert.IsNotNull(p);
    }

    [TestMethod]
    public void test_titulo_pesa_mas_que_cuerpo()
    {
        var enTitulo = Busqueda.Puntuar(["pago"], "pago pendiente", "");
        var enCuerpo = Busqueda.Puntuar(["pago"], "otra cosa", "hay un pago aqui");

        Assert.IsNotNull(enTitulo);
        Assert.IsNotNull(enCuerpo);
        Assert.IsGreaterThan(enCuerpo.Value, enTitulo.Value,
            $"titulo {enTitulo} no supera a cuerpo {enCuerpo}");
    }

    [TestMethod]
    public void test_no_coincide_devuelve_none()
    {
        Assert.IsNull(Busqueda.Puntuar(["zzz"], "hola", "mundo"));
    }

    /// <summary>
    /// Vaciar suelta la cache entera, y la busqueda siguiente encuentra lo
    /// mismo que antes: vaciarla no puede costar resultados.
    /// </summary>
    [TestMethod]
    public void test_indice_vaciado_sigue_encontrando()
    {
        var a = new Almacen(Rutas);
        a.Anotar(new Entrada { Texto = "informe trimestral" });

        var idx = new Indice(a);
        Assert.HasCount(1, idx.Buscar("trimes"));
        Assert.AreEqual(1, idx.EnCache);

        idx.Vaciar();
        Assert.AreEqual(0, idx.EnCache);

        Assert.HasCount(1, idx.Buscar("trimes"));
        Assert.AreEqual(1, idx.EnCache, "la busqueda la vuelve a llenar");
    }

    [TestMethod]
    public void test_indice_se_rehace_al_invalidar()
    {
        var a = new Almacen(Rutas);
        var idx = new Indice(a);

        Assert.AreEqual(0, idx.Cuantas());

        a.AnadirSnippet(new Snippet
        {
            Titulo = "Reporte mensual",
            Categoria = "W",
            Runs = [Modelo.CrearFragmento("cifras")],
        });

        idx.Invalidar();

        Assert.HasCount(1, idx.Buscar("rep men"));
        Assert.IsEmpty(idx.Buscar("inexistente"));
    }
}

/// <summary>
/// Estas no vienen de prueba.py. Guardan la promesa de que el JSON que
/// escribimos es el mismo que leia la v3.0.1: se escribio una vez
/// "EsImagen": false en cada entrada —una propiedad calculada que se
/// colo en el archivo— y la comprobacion de ida y vuelta no lo vio,
/// porque comparaba los campos ya parseados y no las claves crudas.
/// </summary>
[TestClass]
public sealed class PruebaFormatoDelArchivo : BaseConCarpetaTemporal
{
    static HashSet<string> ClavesDe(System.Text.Json.JsonElement e) =>
        [.. e.EnumerateObject().Select(p => p.Name)];

    [TestMethod]
    public void historial_solo_lleva_las_claves_de_siempre()
    {
        var a = new Almacen(Rutas);

        a.Anotar(new Entrada { Tipo = Entrada.Texto_, Texto = "suelta" });
        a.Anotar(new Entrada { Tipo = Entrada.Texto_, Texto = "fijada" });
        a.Fijar(a.Hist[0]);
        a.Volcar(forzar: true);

        using var doc = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Rutas.Historial));

        var entradas = doc.RootElement.EnumerateArray().ToList();
        Assert.HasCount(2, entradas);

        var fijada = entradas.First(e => ClavesDe(e).Contains("pin"));
        var suelta = entradas.First(e => !ClavesDe(e).Contains("pin"));

        CollectionAssert.AreEquivalent(
            new[] { "tipo", "texto", "pin" }, ClavesDe(fijada).ToArray());

        // Sin pin cuando es false, igual que hacia el JSON de Python,
        // donde la clave sencillamente no estaba.
        CollectionAssert.AreEquivalent(
            new[] { "tipo", "texto" }, ClavesDe(suelta).ToArray());
    }

    [TestMethod]
    public void una_imagen_lleva_ruta_y_no_texto()
    {
        var a = new Almacen(Rutas);

        a.Anotar(new Entrada { Tipo = Entrada.Imagen, Ruta = @"C:\x\img.bmp" });
        a.Volcar(forzar: true);

        using var doc = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Rutas.Historial));

        CollectionAssert.AreEquivalent(
            new[] { "tipo", "ruta" },
            ClavesDe(doc.RootElement.EnumerateArray().First()).ToArray());
    }

    [TestMethod]
    public void un_snippet_lleva_titulo_categoria_y_runs()
    {
        var a = new Almacen(Rutas);

        a.AnadirSnippet(new Snippet
        {
            Titulo = "Plantilla",
            Categoria = "Trabajo",
            Runs = [Modelo.CrearFragmento("Hola")],
        });

        using var doc = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Rutas.Datos));

        CollectionAssert.AreEquivalent(
            new[] { "categorias", "snippets" },
            ClavesDe(doc.RootElement).ToArray());

        var snippet = doc.RootElement.GetProperty("snippets")
                                     .EnumerateArray().First();

        CollectionAssert.AreEquivalent(
            new[] { "titulo", "categoria", "runs" }, ClavesDe(snippet).ToArray());

        // Las claves de una letra son las que hacen que el archivo no
        // engorde, y las que ya escribia la version en Python.
        CollectionAssert.AreEquivalent(
            new[] { "t", "f", "s", "b", "i", "u", "c" },
            ClavesDe(snippet.GetProperty("runs").EnumerateArray().First()).ToArray());
    }
}

/// <summary>
/// Un archivo que existe y no se puede leer NO se sobrescribe.
///
/// Viene de un fallo real: una instancia arranco sin poder acceder a su
/// carpeta, enseño un historial vacio y al cerrarse guardo ese vacio
/// encima de las entradas de verdad. Sin un solo mensaje, porque el
/// registro de errores vivia en la misma carpeta rota.
/// </summary>
[TestClass]
public sealed class PruebaNoPisarLoIlegible : BaseConCarpetaTemporal
{
    const string Corrupto = "{ esto no es JSON valido";

    [TestMethod]
    public void un_historial_ilegible_no_se_sobrescribe()
    {
        File.WriteAllText(Rutas.Historial, Corrupto);

        var a = new Almacen(Rutas);

        Assert.IsTrue(a.LecturaIncompleta);
        Assert.IsNotNull(a.Problema);

        a.Anotar(new Entrada { Tipo = Entrada.Texto_, Texto = "nueva" });
        a.Volcar(forzar: true);

        Assert.AreEqual(Corrupto, File.ReadAllText(Rutas.Historial),
            "se piso un archivo que no se pudo leer");
    }

    [TestMethod]
    public void unos_snippets_ilegibles_no_se_sobrescriben()
    {
        File.WriteAllText(Rutas.Datos, Corrupto);

        var a = new Almacen(Rutas);
        a.CrearCarpeta("Trabajo");

        Assert.AreEqual(Corrupto, File.ReadAllText(Rutas.Datos));
    }

    [TestMethod]
    public void el_archivo_sano_si_se_escribe_aunque_otro_este_roto()
    {
        File.WriteAllText(Rutas.Historial, Corrupto);

        var a = new Almacen(Rutas);
        a.CrearCarpeta("Trabajo");

        // Solo se protege lo que no se pudo leer. Bloquearlo todo
        // convertiria un archivo roto en un programa inutil.
        CollectionAssert.Contains(new Almacen(Rutas).Carpetas, "Trabajo");
    }

    [TestMethod]
    public void sin_archivos_no_hay_problema_que_avisar()
    {
        var a = new Almacen(Rutas);

        // Primer arranque: que no existan es lo normal, no un fallo.
        Assert.IsFalse(a.LecturaIncompleta);
        Assert.IsNull(a.Problema);
    }

    /// <summary>
    /// El agujero que dejaba File.Exists: la referencia de .NET avisa de
    /// que devuelve false cuando no hay permiso para leer, en vez de
    /// lanzar. Con la pregunta delante, un archivo denegado pasaba por
    /// "primer arranque" y no se marcaba: el programa cargaba vacio y a
    /// partir de ahi escribia encima del bueno, en silencio.
    ///
    /// Aqui la denegacion se monta con una carpeta que se llama como el
    /// archivo. No es un rodeo caprichoso: medido, File.Exists devuelve
    /// **false** sobre ella y abrirla da UnauthorizedAccessException con
    /// HResult 0x80070005, exactamente lo mismo que un permiso denegado
    /// de verdad. Y sale igual en cualquier maquina, sin tocar ACLs ni
    /// pedir elevacion.
    /// </summary>
    [TestMethod]
    public void un_historial_que_existe_y_no_se_deja_leer_se_marca()
    {
        var incidencias = new List<string>();

        Directory.CreateDirectory(Rutas.Historial);

        var a = new Almacen(Rutas, (donde, _) => incidencias.Add(donde));

        Assert.IsTrue(a.LecturaIncompleta,
            "File.Exists mintio y se tomo por primer arranque");

        Assert.IsNotNull(a.Problema);
        Assert.IsNotEmpty(incidencias, "y ademas sin dejar una linea");

        // Y con la marca puesta, no se escribe encima.
        incidencias.Clear();

        a.Anotar(new Entrada { Tipo = Entrada.Texto_, Texto = "de esta sesion" });
        a.Volcar(forzar: true);

        Assert.IsTrue(
            incidencias.Any(x => x.Contains("no se escribe")),
            "se escribio sobre lo que no se pudo leer");

        Assert.IsFalse(File.Exists(Rutas.Historial),
            "se creo un historial nuevo encima de lo que habia");
    }

    /// <summary>
    /// El otro camino: el archivo esta abierto por otro y no se puede
    /// compartir. Cubre el reintento —tres pasadas de 100 ms, por si es
    /// la instancia anterior terminando de morirse— y que, si aun asi no
    /// entra, lo del usuario se queda como estaba.
    /// </summary>
    [TestMethod]
    public void un_historial_que_no_se_puede_abrir_no_se_sobrescribe()
    {
        const string bueno = """[{"tipo":"texto","texto":"lo del usuario"}]""";

        File.WriteAllText(Rutas.Historial, bueno);

        var incidencias = new List<string>();

        using (new FileStream(Rutas.Historial, FileMode.Open,
                              FileAccess.Read, FileShare.None))
        {
            var a = new Almacen(Rutas, (donde, _) => incidencias.Add(donde));

            Assert.IsTrue(a.LecturaIncompleta,
                "un archivo bloqueado tiene que marcarse como ilegible");

            Assert.IsNotNull(a.Problema);
            Assert.IsEmpty(a.Hist);

            a.Anotar(new Entrada { Tipo = Entrada.Texto_, Texto = "de esta sesion" });
            a.Volcar(forzar: true);
        }

        Assert.AreEqual(bueno, File.ReadAllText(Rutas.Historial),
            "se piso el historial del usuario con el vacio de esta sesion");

        // Y no en silencio: el reintento y el abandono dejan linea.
        Assert.IsNotEmpty(incidencias);
    }

    /// <summary>
    /// El otro lado de lo mismo: que no exista sigue siendo primer
    /// arranque y se escribe con toda normalidad. Si el arreglo de arriba
    /// se pasara de prudente, el programa no guardaria nunca nada.
    /// </summary>
    [TestMethod]
    public void un_archivo_que_no_existe_sigue_siendo_primer_arranque()
    {
        var incidencias = new List<string>();

        var a = new Almacen(Rutas, (donde, _) => incidencias.Add(donde));

        Assert.IsFalse(a.LecturaIncompleta);
        Assert.IsEmpty(incidencias, "un primer arranque no es una incidencia");

        a.Anotar(new Entrada { Tipo = Entrada.Texto_, Texto = "la primera" });
        a.Volcar(forzar: true);

        CollectionAssert.Contains(
            new Almacen(Rutas).Hist.Select(x => x.Texto).ToList(), "la primera");
    }
}

[TestClass]
public sealed class PruebaTituloGuardado : BaseConCarpetaTemporal
{
    const string Largo =
        "Hola [[nombre]], tu cita es el [[dia]] a las [[hora]]. "
        + "Gracias por confiar en nosotros y hasta pronto.";

    /// <summary>
    /// Lo que se guarda tiene que estar contenido en lo que el usuario
    /// escribio. Se guardaba el resumen de pantalla, y los puntos
    /// suspensivos acababan dentro de snippets.json: "Hola [[nombre]],
    /// tu cita es el [[dia]] a las [[hora]]. Graci...". Un titulo que el
    /// usuario nunca escribio, en su archivo.
    /// </summary>
    [TestMethod]
    public void test_el_titulo_guardado_no_lleva_puntos_suspensivos()
    {
        var s = Modelo.CrearSnippet(Largo, "Trabajo");

        Assert.DoesNotContain("...", s.Titulo);

        Assert.Contains(s.Titulo, Largo,
            "el titulo guardado no es un trozo literal del texto");
    }

    /// <summary>Y sobrevive intacto al viaje por el disco.</summary>
    [TestMethod]
    public void test_el_titulo_sobrevive_al_guardado_y_la_relectura()
    {
        var a = new Almacen(Rutas);
        a.AnadirSnippet(Modelo.CrearSnippet(Largo, "Trabajo"));

        var leido = new Almacen(Rutas).Snippets.Single();

        Assert.AreEqual(Largo, leido.Titulo);
        Assert.AreEqual(Largo, Modelo.TextoDe(leido.Runs));

        Assert.DoesNotContain("...", File.ReadAllText(Rutas.Datos));
    }

    /// <summary>
    /// Solo la primera linea, y sin los saltos de linea dentro: un
    /// titulo de varias lineas rompe la fila.
    /// </summary>
    [TestMethod]
    public void test_solo_la_primera_linea_con_algo_escrito()
    {
        Assert.AreEqual("la primera",
            Modelo.PrimeraLinea("\n  \n  la   primera  \nla segunda\n"));

        Assert.AreEqual("", Modelo.PrimeraLinea(""));
        Assert.AreEqual("", Modelo.PrimeraLinea("   \n\t\n"));
    }

    /// <summary>
    /// El TextBox de WinUI separa las lineas con \r a secas. Partiendo
    /// solo por \n, el titulo de un texto de tres lineas guardado desde
    /// el dialogo salia "Primera linea Segunda linea Tercera linea":
    /// las tres pegadas. Comprobado leyendo el snippets.json que escribio
    /// el programa.
    /// </summary>
    [TestMethod]
    public void test_el_titulo_con_saltos_de_windows_y_de_textbox()
    {
        Assert.AreEqual("Primera linea",
            Modelo.PrimeraLinea("Primera linea\rSegunda linea\rTercera linea"));

        Assert.AreEqual("Primera linea",
            Modelo.PrimeraLinea("Primera linea\r\nSegunda linea"));

        Assert.AreEqual("Primera linea",
            Modelo.CrearSnippet("Primera linea\rSegunda linea", "Trabajo").Titulo);
    }

    /// <summary>
    /// Desde la 4.3.0 el nombre se pide para cualquier guardado y no
    /// solo para los enlaces, asi que este reparto pasa de valer para los
    /// marcadores a valer para todo lo que se guarda.
    ///
    /// Dejarlo en blanco tiene que seguir dando la primera linea: es lo
    /// que hace que quien guarda dos frases no tenga que rellenar un
    /// campo mas.
    /// </summary>
    [TestMethod]
    public void test_el_nombre_en_blanco_deja_la_primera_linea()
    {
        const string cuerpo = "Hi team,\rI am practicing Git.";

        foreach (string? vacio in new[] { null, "", "   ", "\r\n" })
        {
            Assert.AreEqual("Hi team,",
                Modelo.CrearSnippet(cuerpo, "Cuerpos", vacio).Titulo,
                $"con el nombre en '{vacio ?? "null"}'");
        }

        // Y con nombre gana el nombre, que es el caso que pidio el
        // usuario: cinco cuerpos que empiezan igual y hay que
        // distinguirlos en la fila.
        Assert.AreEqual("Practicando Git",
            Modelo.CrearSnippet(cuerpo, "Cuerpos", "  Practicando Git  ").Titulo);
    }

    /// <summary>
    /// Y las lineas se cuentan igual vengan como vengan: el dialogo de
    /// agregar una lista contaba "1 nota" con sesenta lineas pegadas.
    /// </summary>
    [TestMethod]
    public void test_las_lineas_se_parten_venga_como_venga_el_salto()
    {
        Assert.HasCount(3, Modelo.LineasDe("una\rdos\rtres"));
        Assert.HasCount(3, Modelo.LineasDe("una\r\ndos\r\ntres"));
        Assert.HasCount(3, Modelo.LineasDe("una\ndos\ntres"));

        // Las vacias son separacion, no contenido.
        Assert.HasCount(2, Modelo.LineasDe("una\r\n\r\n  \r\ndos"));
        Assert.IsEmpty(Modelo.LineasDe(""));
    }

    /// <summary>
    /// Abrir un guardado en el editor y guardarlo **sin tocar nada**
    /// tiene que dejarlo igual. Esta es la prueba del fallo que se colo
    /// en la 4.0.1: una nota de cien lineas se quedaba en la primera —de
    /// 7990 caracteres a 77— y el titulo propio se perdia. No se ve
    /// mirando la pantalla, hay que mirar el archivo.
    ///
    /// Reproduce el viaje entero: leer del disco, sacar el texto como lo
    /// saca el dialogo, rearmarlo como lo rearma al guardar, y volver a
    /// leer.
    /// </summary>
    [TestMethod]
    public void test_abrir_y_guardar_sin_cambios_no_toca_el_guardado()
    {
        string largo = string.Join(
            "\r\n",
            Enumerable.Range(1, 100).Select(n => $"Linea {n} de la nota larga"));

        var a = new Almacen(Rutas);

        a.AnadirSnippet(new Snippet
        {
            Titulo = "TITULO DISTINTO DEL TEXTO",
            Categoria = "Trabajo",
            Runs = [Modelo.CrearFragmento(largo)],
        });

        var antes = new Almacen(Rutas).Snippets.Single();

        // Lo que el dialogo carga en la caja y devuelve al guardar.
        string cargado = Modelo.TextoDe(antes.Runs);

        Assert.AreEqual(largo.Length, cargado.Length,
            "el editor no carga el texto entero");

        var otro = new Almacen(Rutas);
        var viejo = otro.Snippets.Single();

        otro.ReemplazarSnippet(
            viejo, Modelo.CrearSnippet(cargado, viejo.Categoria, viejo.Titulo));

        var despues = new Almacen(Rutas).Snippets.Single();

        Assert.AreEqual(largo, Modelo.TextoDe(despues.Runs),
            "guardar sin cambios cambio el texto");

        Assert.AreEqual("TITULO DISTINTO DEL TEXTO", despues.Titulo,
            "guardar sin cambios se llevo el titulo por delante");
    }

    /// <summary>
    /// Un marcador puede llevar nombre propio. Sin el, el titulo es la
    /// direccion, y buscar por titulo en una lista de direcciones no
    /// sirve de nada.
    /// </summary>
    [TestMethod]
    public void test_el_marcador_puede_llevar_nombre_propio()
    {
        const string url = "https://ejemplo.com/muy/larga/y/fea?x=1";

        var conNombre = Modelo.CrearSnippet(url, "Trabajo", "Panel de la SIE");
        Assert.AreEqual("Panel de la SIE", conNombre.Titulo);
        Assert.AreEqual(url, Modelo.TextoDe(conNombre.Runs));

        // Sin nombre, o con uno en blanco, sigue valiendo la primera
        // linea: no se puede quedar un guardado sin titulo.
        Assert.AreEqual(url, Modelo.CrearSnippet(url, "Trabajo").Titulo);
        Assert.AreEqual(url, Modelo.CrearSnippet(url, "Trabajo", "   ").Titulo);
    }

    /// <summary>
    /// Y un texto de varias lineas no es un enlace aunque venga partido
    /// con \r a secas, que es como lo devuelve el TextBox.
    /// </summary>
    [TestMethod]
    public void test_un_texto_de_varias_lineas_no_es_enlace()
    {
        Assert.IsTrue(Modelo.EsEnlace("https://ejemplo.com"));
        Assert.IsFalse(Modelo.EsEnlace("https://ejemplo.com\rsegunda linea"));
        Assert.IsFalse(Modelo.EsEnlace("https://ejemplo.com\r\nsegunda linea"));
    }

    /// <summary>
    /// Lo que se guarda lleva los saltos de Windows. Con \r a secas, un
    /// texto de tres lineas pegado en el Bloc de notas salia en una.
    /// </summary>
    [TestMethod]
    public void test_lo_guardado_lleva_los_saltos_de_windows()
    {
        var s = Modelo.CrearSnippet("una\rdos\r\ntres\ncuatro", "Trabajo");

        Assert.AreEqual("una\r\ndos\r\ntres\r\ncuatro", Modelo.TextoDe(s.Runs));

        // Y no los duplica al pasar dos veces.
        Assert.AreEqual("una\r\ndos",
            Modelo.NormalizarSaltos(Modelo.NormalizarSaltos("una\r\ndos")));
    }

    /// <summary>
    /// Y el resumen de pantalla sigue marcando el corte: quitarle los
    /// puntos suspensivos al guardado no puede quitarselos a la fila.
    /// </summary>
    [TestMethod]
    public void test_el_resumen_de_pantalla_si_marca_el_corte()
    {
        Assert.EndsWith("...", Modelo.UnaLinea(Largo, 40));
    }
}

/// <summary>
/// El editor de la carpeta entera: una caja con una nota por linea.
///
/// Lo que se juega aqui es lo mismo de siempre —que guardar no destruya
/// lo que el usuario no pidio destruir—, y con el volumen que el usuario
/// dio de ejemplo: 3000 notas de las que se borran cien.
/// </summary>
[TestClass]
public sealed class PruebaEditarCarpeta : BaseConCarpetaTemporal
{
    static Snippet Nota(
        string texto, string? titulo = null, string carpeta = "Trabajo") =>
        Modelo.CrearSnippet(texto, carpeta, titulo);

    [TestMethod]
    public void test_las_lineas_intactas_conservan_su_misma_nota()
    {
        var uno = Nota("https://ejemplo.com/x", "Panel de la SIE");
        var dos = Nota("segunda");

        // Una con formato puesto a mano, que es lo que se perderia si la
        // fusion rehiciera las notas en vez de reutilizarlas.
        var tres = new Snippet
        {
            Titulo = "tercera",
            Categoria = "Trabajo",
            Runs = [Modelo.CrearFragmento("tercera", "Arial", 20, negrita: 1)],
        };

        var antes = Modelo.PartirCarpeta([uno, dos, tres]);

        var f = Modelo.FusionarCarpeta(
            antes, "https://ejemplo.com/x\rsegunda\rtercera", "Trabajo");

        Assert.AreEqual(3, f.Conservadas);
        Assert.AreEqual(0, f.Nuevas);
        Assert.IsEmpty(f.Quitadas);

        // La misma nota, no una copia igual.
        Assert.AreSame(uno, f.Resultado[0]);
        Assert.AreSame(tres, f.Resultado[2]);

        Assert.AreEqual("Panel de la SIE", f.Resultado[0].Titulo,
            "el nombre propio del marcador se rehizo");

        Assert.AreEqual("Arial", f.Resultado[2].Runs[0].F);
        Assert.AreEqual(20, f.Resultado[2].Runs[0].S);
        Assert.AreEqual(1, f.Resultado[2].Runs[0].B);
    }

    /// <summary>
    /// El ejemplo del usuario, con su volumen: 3000 notas linea por
    /// linea y quiere quitar cien. Las 2900 que quedan no se tocan.
    /// </summary>
    [TestMethod]
    public void test_quitar_cien_de_tres_mil_no_toca_las_otras()
    {
        var carpeta = Enumerable.Range(1, 3000)
            .Select(n => Nota($"nota numero {n}"))
            .ToList();

        var antes = Modelo.PartirCarpeta(carpeta);

        string editado = string.Join("\r",
            Enumerable.Range(101, 2900).Select(n => $"nota numero {n}"));

        var f = Modelo.FusionarCarpeta(antes, editado, "Trabajo");

        Assert.HasCount(2900, f.Resultado);
        Assert.HasCount(100, f.Quitadas);
        Assert.AreEqual(2900, f.Conservadas);
        Assert.AreEqual(0, f.Nuevas, "se rehizo alguna nota que no cambio");

        Assert.AreSame(carpeta[100], f.Resultado[0]);
        Assert.AreSame(carpeta[2999], f.Resultado[2899]);

        // Y las que se van son las cien primeras, no otras cien.
        CollectionAssert.AreEqual(
            carpeta.Take(100).ToList(), f.Quitadas);
    }

    /// <summary>
    /// El viaje entero por el disco, que es donde se vieron los dos
    /// fallos que destruian texto en silencio: se guarda, se relee, y se
    /// cuenta lo que hay en snippets.json.
    /// </summary>
    [TestMethod]
    public void test_guardar_la_carpeta_editada_sobrevive_al_disco()
    {
        var a = new Almacen(Rutas);

        foreach (var n in Enumerable.Range(1, 3000))
            a.Snippets.Add(Nota($"nota numero {n}"));

        a.CrearCarpeta("Trabajo");
        a.AnadirSnippet(Nota("de otra carpeta", carpeta: "Otra"));

        var otro = new Almacen(Rutas);
        var antes = Modelo.PartirCarpeta(otro.ContenidoDe("Trabajo"));

        Assert.HasCount(3000, antes.DeUnaLinea);

        string editado = string.Join("\r",
            Enumerable.Range(101, 2900).Select(n => $"nota numero {n}"));

        var f = Modelo.FusionarCarpeta(antes, editado, "Trabajo");
        otro.ReemplazarContenido("Trabajo", f.Resultado);

        var leido = new Almacen(Rutas);

        Assert.HasCount(2900, leido.ContenidoDe("Trabajo"));
        Assert.HasCount(1, leido.ContenidoDe("Otra"),
            "editar una carpeta se llevo por delante otra");

        Assert.AreEqual("nota numero 101",
            Modelo.TextoDe(leido.ContenidoDe("Trabajo")[0].Runs));

        Assert.AreEqual("nota numero 3000",
            Modelo.TextoDe(leido.ContenidoDe("Trabajo")[2899].Runs));
    }

    /// <summary>
    /// Una nota de varias lineas no cabe en "una nota por linea": ni se
    /// ensena partida ni se pierde al guardar.
    /// </summary>
    [TestMethod]
    public void test_una_nota_de_varias_lineas_se_queda_como_estaba()
    {
        var larga = Nota(string.Join("\r\n",
            Enumerable.Range(1, 60).Select(n => $"linea {n}")));

        var antes = Modelo.PartirCarpeta([Nota("corta"), larga]);

        Assert.HasCount(1, antes.DeUnaLinea);
        Assert.HasCount(1, antes.DeVariasLineas);
        Assert.AreEqual("corta", antes.Texto,
            "la nota larga se colo en la caja partida en 60 lineas");

        // El usuario borra "corta" y guarda con la caja vacia.
        var f = Modelo.FusionarCarpeta(antes, "", "Trabajo");

        Assert.HasCount(1, f.Quitadas);
        Assert.HasCount(1, f.Resultado);
        Assert.AreSame(larga, f.Resultado[0]);

        Assert.HasCount(60, Modelo.LineasDe(Modelo.TextoDe(f.Resultado[0].Runs)),
            "la nota de 60 lineas salio partida o recortada");
    }

    /// <summary>
    /// Dos notas con el mismo texto son dos notas. Emparejadas de una en
    /// una, dejar una sola linea repetida borra una y conserva la otra.
    /// </summary>
    [TestMethod]
    public void test_dos_notas_iguales_se_emparejan_una_a_una()
    {
        var uno = Nota("repetida");
        var dos = Nota("repetida");

        var antes = Modelo.PartirCarpeta([uno, dos]);

        var dosVeces = Modelo.FusionarCarpeta(antes, "repetida\rrepetida", "Trabajo");
        Assert.AreEqual(2, dosVeces.Conservadas);
        Assert.IsEmpty(dosVeces.Quitadas);

        var unaVez = Modelo.FusionarCarpeta(antes, "repetida", "Trabajo");
        Assert.HasCount(1, unaVez.Resultado);
        Assert.HasCount(1, unaVez.Quitadas);
        Assert.AreSame(uno, unaVez.Resultado[0]);
    }

    /// <summary>
    /// Y lo que si cambio se guarda como nota nueva, con su titulo
    /// puesto por la primera linea, como cualquier otro guardado.
    /// </summary>
    [TestMethod]
    public void test_una_linea_cambiada_es_una_nota_nueva()
    {
        var antes = Modelo.PartirCarpeta([Nota("como estaba")]);

        var f = Modelo.FusionarCarpeta(antes, "como quedo", "Trabajo");

        Assert.AreEqual(0, f.Conservadas);
        Assert.AreEqual(1, f.Nuevas);
        Assert.HasCount(1, f.Quitadas);

        Assert.AreEqual("como quedo", f.Resultado[0].Titulo);
        Assert.AreEqual("Trabajo", f.Resultado[0].Categoria);
    }

    /// <summary>
    /// Reemplazar el contenido no puede mandar la carpeta al final del
    /// archivo: la pestana se ordena por como estan en snippets.json.
    /// </summary>
    [TestMethod]
    public void test_la_carpeta_editada_no_se_va_al_final()
    {
        var a = new Almacen(Rutas);

        a.AnadirSnippet(Nota("primera de trabajo"));
        a.AnadirSnippet(Nota("de otra", carpeta: "Otra"));

        a.ReemplazarContenido("Trabajo", [Nota("sigue siendo la primera")]);

        Assert.AreEqual("Trabajo", new Almacen(Rutas).Snippets[0].Categoria);
    }
}

/// <summary>
/// La barra de formato. Lo que se guarda tiene que seguir siendo texto
/// plano correcto y seguir teniendo sus [[campos]].
/// </summary>
[TestClass]
public sealed class PruebaFormato
{
    [TestMethod]
    public void test_el_texto_plano_no_depende_del_formato()
    {
        var runs = new[]
        {
            Modelo.CrearFragmento("Estimado ", "Calibri", 11),
            Modelo.CrearFragmento("Ana", "Arial", 14, negrita: 1, color: "#C00000"),
            Modelo.CrearFragmento(":\r\nadjunto lo pedido.", "Calibri", 11),
        };

        var s = Modelo.CrearSnippet(runs, "Correo");

        Assert.AreEqual("Estimado Ana:\r\nadjunto lo pedido.",
            Modelo.TextoDe(s.Runs));

        // El titulo sale del texto entero, no del primer fragmento.
        Assert.AreEqual("Estimado Ana:", s.Titulo);

        // Y los campos se siguen viendo aunque esten repartidos.
        CollectionAssert.AreEqual(
            new[] { "cliente" },
            Modelo.CamposDe(Modelo.TextoDe(new[]
            {
                Modelo.CrearFragmento("Hola [["),
                Modelo.CrearFragmento("cliente]]"),
            })));
    }

    [TestMethod]
    public void test_los_fragmentos_seguidos_con_el_mismo_formato_se_unen()
    {
        // Lo que devuelve el editor al escribir letra a letra.
        var runs = "hola".Select(c => Modelo.CrearFragmento(c.ToString())).ToList();

        var s = Modelo.CrearSnippet(runs, "Correo");

        Assert.HasCount(1, s.Runs);
        Assert.AreEqual("hola", s.Runs[0].T);
    }

    [TestMethod]
    public void test_los_saltos_del_editor_se_normalizan_al_guardar()
    {
        var s = Modelo.CrearSnippet(
            [Modelo.CrearFragmento("una\rdos"), Modelo.CrearFragmento("\rtres", negrita: 1)],
            "Correo");

        Assert.AreEqual("una\r\ndos\r\ntres", Modelo.TextoDe(s.Runs));
    }

    [TestMethod]
    public void test_vinetas_van_y_vienen()
    {
        const string bloque = "uno\rdos\rtres";

        string con = Modelo.AlternarVinetas(bloque);
        Assert.AreEqual("• uno\r• dos\r• tres", con);

        // Y el mismo boton las quita.
        Assert.AreEqual(bloque, Modelo.AlternarVinetas(con));
    }

    [TestMethod]
    public void test_numeros_van_y_vienen_y_sustituyen_a_la_vineta()
    {
        string num = Modelo.AlternarNumeros("uno\rdos\rtres");
        Assert.AreEqual("1. uno\r2. dos\r3. tres", num);

        Assert.AreEqual("uno\rdos\rtres", Modelo.AlternarNumeros(num));

        // Una linea ya numerada no se numera dos veces al pasar a viñeta.
        Assert.AreEqual("• uno\r• dos\r• tres", Modelo.AlternarVinetas(num));
    }

    [TestMethod]
    public void test_las_lineas_en_blanco_se_quedan_como_estan()
    {
        Assert.AreEqual("• uno\r\r• dos", Modelo.AlternarVinetas("uno\r\rdos"));
        Assert.AreEqual("1. uno\r\r2. dos", Modelo.AlternarNumeros("uno\r\rdos"));
    }
}

[TestClass]
public sealed class PruebaEnlaces
{
    [TestMethod]
    public void test_reconoce_direcciones()
    {
        foreach (var t in new[]
        {
            "https://github.com/x",
            "http://localhost:8000",
            "www.google.com",
            "  https://x.com  ",
        })
        {
            Assert.IsTrue(Modelo.EsEnlace(t), t);
        }
    }

    [TestMethod]
    public void test_ignora_texto_con_enlace_dentro()
    {
        // Un parrafo que menciona una url no debe abrirse al hacer clic.
        Assert.IsFalse(Modelo.EsEnlace("mira esto https://x.com"));
        Assert.IsFalse(Modelo.EsEnlace("texto normal"));
        Assert.IsFalse(Modelo.EsEnlace(""));
    }

    [TestMethod]
    public void test_completa_el_esquema()
    {
        Assert.AreEqual("https://www.google.com", Modelo.UrlDe("www.google.com"));
        Assert.AreEqual("https://x.com", Modelo.UrlDe("https://x.com"));
    }

    [TestMethod]
    public void test_dominio_limpio()
    {
        Assert.AreEqual("github.com",
            Modelo.DominioDe("https://www.github.com/a/b"));

        Assert.AreEqual("localhost:8000",
            Modelo.DominioDe("http://localhost:8000/x"));
    }
}

/// <summary>
/// La sesion congelada: cuando lo que se lee no es lo del usuario, no
/// se escribe NADA.
///
/// Esto no es teoria. El 14 de agosto de 2026 pastepad se abrio dentro
/// del contenedor de otra aplicacion empaquetada, Windows le redirigio
/// los archivos, y el usuario se encontro el programa vacio. Sus datos
/// estaban intactos en el disco; lo que fallaba era el sitio. Si esa
/// sesion hubiera escrito, se los habria llevado por delante de verdad.
/// </summary>
[TestClass]
public sealed class PruebaCongelado : BaseConCarpetaTemporal
{
    [TestMethod]
    public void test_congelado_no_escribe_ni_una_preferencia()
    {
        var a = new Almacen(Rutas);
        a.PonerPref("atajo", "ctrl+q");

        // Y ahora se congela, con el archivo ya en disco.
        a.Congelar("de prueba");
        a.PonerPref("atajo", "ctrl+j");

        // Lo de antes sigue; lo de despues no llego.
        Assert.AreEqual("ctrl+q", new Almacen(Rutas).Pref<string>("atajo"));
    }

    [TestMethod]
    public void test_congelado_no_escribe_lo_que_se_guarda_al_instante()
    {
        // Fijar, borrar y vaciar se escriben en el acto y no por el
        // volcado diferido. Si la garantia viviera en Volcar, esto se
        // colaria — y es justo lo que el usuario hace a proposito.
        var a = new Almacen(Rutas);
        a.AnadirSnippet(Modelo.CrearSnippet("uno", "Mis textos"));

        a.Congelar("de prueba");
        a.AnadirSnippet(Modelo.CrearSnippet("dos", "Mis textos"));

        Assert.HasCount(1, new Almacen(Rutas).Snippets);
    }

    [TestMethod]
    public void test_congelado_no_vuelca_el_historial()
    {
        var a = new Almacen(Rutas);
        a.Anotar(new Entrada { Tipo = Entrada.Texto_, Texto = "antes" });
        a.Volcar(forzar: true);

        a.Congelar("de prueba");
        a.Anotar(new Entrada { Tipo = Entrada.Texto_, Texto = "despues" });
        a.Volcar(forzar: true);

        var leido = new Almacen(Rutas);
        Assert.HasCount(1, leido.Hist);
        Assert.AreEqual("antes", leido.Hist[0].Texto);
    }

    [TestMethod]
    public void test_el_usuario_se_entera()
    {
        var a = new Almacen(Rutas);
        Assert.IsNull(a.Problema);
        Assert.IsFalse(a.Congelado);

        a.Congelar("me abrieron en el sitio equivocado");

        Assert.IsTrue(a.Congelado);
        Assert.AreEqual("me abrieron en el sitio equivocado", a.Problema);
    }

    [TestMethod]
    public void test_no_se_descongela()
    {
        // Una sesion que se descongela sola es la que acabaria
        // escribiendo donde no debe. El primer motivo manda.
        var a = new Almacen(Rutas);
        a.Congelar("el primero");
        a.Congelar("el segundo");

        Assert.AreEqual("el primero", a.Problema);

        a.PonerPref("x", "y");
        Assert.IsNull(new Almacen(Rutas).Pref<string>("x"));
    }
}

/// <summary>
/// De que es cada guardado. Lo que se prueba aqui no es la propuesta
/// —que es la clasificacion de siempre— sino las dos reglas nuevas: que
/// lo que elige el usuario gana, y que lo que no elige no se escribe.
/// </summary>
[TestClass]
public sealed class PruebaTipos
{
    [TestMethod]
    public void test_propone_lo_que_se_deducia_antes()
    {
        Assert.AreEqual(Tipos.Marcador, Tipos.Deducir("https://x.com"));
        Assert.AreEqual(Tipos.Plantilla, Tipos.Deducir("Hola [[nombre]]"));
        Assert.AreEqual(Tipos.Nota, Tipos.Deducir("una cosa cualquiera"));
        Assert.AreEqual(Tipos.Nota, Tipos.Deducir(""));
        Assert.AreEqual(Tipos.Nota, Tipos.Deducir(null));
    }

    [TestMethod]
    public void test_un_enlace_con_campos_es_marcador()
    {
        // Entre los dos gana el que se reconoce con mas certeza.
        Assert.AreEqual(Tipos.Marcador, Tipos.Deducir("https://x.com/[[id]]"));
    }

    [TestMethod]
    public void test_correo_no_se_deduce_nunca()
    {
        // No hay nada en un cuerpo de correo que lo separe de una nota.
        // Deducirlo por una arroba convertiria en correo cualquier texto
        // que mencione una direccion.
        Assert.AreEqual(Tipos.Nota, Tipos.Deducir("escribe a hola@x.com"));
        Assert.AreEqual(Tipos.Nota, Tipos.Deducir("Estimado cliente:"));
    }

    [TestMethod]
    public void test_el_prompt_tampoco_se_deduce()
    {
        // Y con el prompt es peor que con el correo: alli al menos hay
        // una arroba de la que tirar. Aqui es texto y ya.
        Assert.AreEqual(Tipos.Nota,
            Tipos.Deducir("Actúa como un revisor de código y explica..."));

        Assert.AreEqual(Tipos.Nota, Tipos.Deducir("Eres un asistente útil"));
    }

    [TestMethod]
    public void test_un_prompt_con_campos_se_propone_plantilla()
    {
        // Y esta bien: lo que decide si pregunta antes de pegar es el
        // texto, no el tipo. Quien lo quiera entre sus prompts lo cambia
        // a mano y le sigue preguntando los campos igual.
        Assert.AreEqual(Tipos.Plantilla,
            Tipos.Deducir("Resume esto en [[palabras]] palabras"));

        Assert.AreEqual(Tipos.Prompt, Tipos.De(
            Tipos.Prompt, "Resume esto en [[palabras]] palabras"));
    }

    [TestMethod]
    public void test_el_prompt_elegido_se_guarda()
    {
        var s = Modelo.CrearSnippet(
            "Actúa como un editor exigente", "Trabajo", null, Tipos.Prompt);

        Assert.AreEqual(Tipos.Prompt, s.Tipo);
        Assert.AreEqual(Tipos.Prompt, Tipos.De(s));
    }

    [TestMethod]
    public void test_los_cinco_tipos_y_sin_repetir()
    {
        // Todos alimenta el desplegable y los grupos del panel: uno
        // repetido saldria dos veces en la lista, y uno que falte deja
        // sus guardados sin grupo.
        Assert.HasCount(5, Tipos.Todos);
        Assert.HasCount(5, Tipos.Todos.Distinct().ToList());

        foreach (var t in Tipos.Todos) Assert.IsTrue(Tipos.Vale(t), t);

        // La nota va la ultima: es el cajon de sastre.
        Assert.AreEqual(Tipos.Nota, Tipos.Todos[^1]);
    }

    [TestMethod]
    public void test_lo_que_elige_el_usuario_manda()
    {
        // El caso que trajo todo esto: un cuerpo de correo es texto
        // corriente, y hasta ahora no habia forma de decir que era.
        Assert.AreEqual(Tipos.Correo, Tipos.De(Tipos.Correo, "Hola equipo,"));

        // Y al reves: una direccion que el usuario quiere tratar como
        // nota deja de comportarse como marcador.
        Assert.AreEqual(Tipos.Nota, Tipos.De(Tipos.Nota, "https://x.com"));
    }

    [TestMethod]
    public void test_sin_elegir_vale_lo_deducido()
    {
        Assert.AreEqual(Tipos.Marcador, Tipos.De(null, "https://x.com"));
        Assert.AreEqual(Tipos.Nota, Tipos.De("", "texto"));
    }

    [TestMethod]
    public void test_un_tipo_desconocido_no_deja_el_guardado_fuera()
    {
        // snippets.json se edita a mano y llega de versiones que aun no
        // existen. Un tipo que no conocemos no puede dejar la fila sin
        // grupo, que en la practica es desaparecer de la lista.
        Assert.AreEqual(Tipos.Nota, Tipos.De("factura", "texto"));
        Assert.IsFalse(Tipos.Vale("factura"));
        Assert.IsFalse(Tipos.Vale(null));
    }

    [TestMethod]
    public void test_no_se_escribe_lo_que_ya_se_deducia()
    {
        // Abrir un guardado y pulsar Guardar sin tocar nada no puede
        // añadirle una clave que antes no tenia.
        Assert.IsNull(Tipos.ParaGuardar(Tipos.Marcador, "https://x.com"));
        Assert.IsNull(Tipos.ParaGuardar(Tipos.Nota, "texto normal"));
        Assert.IsNull(Tipos.ParaGuardar(null, "texto normal"));
        Assert.IsNull(Tipos.ParaGuardar("factura", "texto normal"));
    }

    [TestMethod]
    public void test_si_se_escribe_lo_que_contradice_al_texto()
    {
        Assert.AreEqual(Tipos.Correo, Tipos.ParaGuardar(Tipos.Correo, "Hola,"));
        Assert.AreEqual(Tipos.Nota, Tipos.ParaGuardar(Tipos.Nota, "https://x.com"));
    }

    [TestMethod]
    public void test_el_guardado_nuevo_lo_lleva()
    {
        var s = Modelo.CrearSnippet("Hola equipo,", "Trabajo", null, Tipos.Correo);

        Assert.AreEqual(Tipos.Correo, s.Tipo);
        Assert.AreEqual(Tipos.Correo, Tipos.De(s));
    }

    [TestMethod]
    public void test_el_guardado_de_siempre_no_gana_una_clave()
    {
        var s = Modelo.CrearSnippet("https://x.com", "Trabajo");

        Assert.IsNull(s.Tipo);
        Assert.AreEqual(Tipos.Marcador, Tipos.De(s));
    }

    [TestMethod]
    public void test_con_formato_tambien()
    {
        var runs = new List<Fragmento>
        {
            Modelo.CrearFragmento("Estimado "),
            Modelo.CrearFragmento("cliente", negrita: 1),
        };

        var s = Modelo.CrearSnippet(runs, "Trabajo", "Bienvenida", Tipos.Correo);

        Assert.AreEqual(Tipos.Correo, s.Tipo);
        Assert.AreEqual("Bienvenida", s.Titulo);
        Assert.HasCount(2, s.Runs);
    }
}

/// <summary>
/// La linea con la que Windows nos reabre despues de actualizarnos.
/// Equivocarse aqui no rompe nada a la vista: pastepad vuelve a abrirse
/// tan tranquilo sobre otra carpeta de datos.
/// </summary>
[TestClass]
public sealed class PruebaArgumentos
{
    [TestMethod]
    public void test_sin_argumentos_no_registra_linea()
    {
        // null y cadena vacia significan lo mismo para la API de
        // Windows: borrar lo registrado. Devolver null lo deja claro.
        Assert.IsNull(Argumentos.Componer([]));
    }

    [TestMethod]
    public void test_argumento_simple_no_se_entrecomilla()
    {
        Assert.AreEqual("--datos C:\\temp\\prueba",
            Argumentos.Componer(["--datos", "C:\\temp\\prueba"]));
    }

    /// <summary>
    /// La que de verdad importa. La carpeta del proyecto es
    /// "Mi pequeno Secreto\Pastepad", con dos espacios, y sin comillas
    /// Windows la partiria en tres argumentos: pastepad volveria sin
    /// carpeta valida y escribiria donde no toca.
    ///
    /// Todas las pruebas manuales se hicieron sobre la ruta corta de 8.3,
    /// que no lleva espacios, asi que esta rama no se ejecuto ni una vez.
    /// </summary>
    [TestMethod]
    public void test_ruta_con_espacios_va_entre_comillas()
    {
        Assert.AreEqual(
            "--datos \"C:\\Users\\Ana Maria Perez\\Mi carpeta\"",
            Argumentos.Componer(
                ["--datos", "C:\\Users\\Ana Maria Perez\\Mi carpeta"]));
    }

    [TestMethod]
    public void test_no_entrecomilla_dos_veces()
    {
        Assert.AreEqual("--datos \"C:\\con espacios\"",
            Argumentos.Componer(["--datos", "\"C:\\con espacios\""]));
    }
}

/// <summary>
/// Fuera del paralelismo del resto: <see cref="Textos.Idioma"/> es
/// estatico —lo pone la aplicacion una vez al arrancar— y dos pruebas
/// cambiandolo a la vez se pisan. Costo dos fallos que no se repetian.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class PruebaTextos
{
    [TestCleanup]
    public void Limpiar() => Textos.Idioma = Textos.IdiomaDef;

    /// <summary>
    /// Las tres tablas, clave por clave. Es lo unico que este diseño no
    /// detecta solo: una clave que falte en frances no rompe nada ni
    /// avisa de nada, sale la frase en espaniol en mitad de una francesa.
    /// Y una que sobre es peso muerto que nadie vuelve a mirar.
    /// </summary>
    [TestMethod]
    public void test_los_tres_idiomas_tienen_las_mismas_claves()
    {
        var en = Textos.Tablas["en"].Keys.ToHashSet();

        foreach (var idioma in (string[])["pt", "fr"])
        {
            var otro = Textos.Tablas[idioma].Keys.ToHashSet();

            Assert.IsEmpty(en.Except(otro),
                $"a _{idioma} le faltan claves que si tiene _en");

            Assert.IsEmpty(otro.Except(en),
                $"_{idioma} tiene claves que _en no tiene");
        }
    }

    /// <summary>
    /// Ninguna traduccion puede pedir mas huecos que su clave: string
    /// .Format lanza FormatException si le faltan valores, y seria en
    /// marcha y solo en ese idioma.
    /// </summary>
    [TestMethod]
    public void test_ninguna_traduccion_pide_huecos_de_mas()
    {
        static int Huecos(string s) =>
            s.Split("%s").Length - 1 + s.Split("%d").Length - 1;

        foreach (var (idioma, tabla) in Textos.Tablas)
        {
            foreach (var (clave, valor) in tabla)
            {
                Assert.IsLessThanOrEqualTo(Huecos(clave), Huecos(valor),
                    $"_{idioma}['{clave}'] = '{valor}'");
            }
        }
    }

    /// <summary>
    /// Los huecos se numeran en el orden en que aparecen. Antes todos
    /// eran {0} y esta frase salia como "la carpeta 3 y sus 3 textos".
    /// </summary>
    [TestMethod]
    public void test_dos_huecos_reciben_valores_distintos()
    {
        Assert.AreEqual(
            "¿Eliminar la carpeta Trabajo y sus 3 textos? "
            + "Esto no se puede deshacer.",
            Textos.T("¿Eliminar la carpeta %s y sus %d textos? "
                     + "Esto no se puede deshacer.", "Trabajo", 3));

        Textos.Idioma = "en";

        Assert.AreEqual("Delete folder Trabajo and its 3 texts? "
                        + "This cannot be undone.",
            Textos.T("¿Eliminar la carpeta %s y sus %d textos? "
                     + "Esto no se puede deshacer.", "Trabajo", 3));
    }

    /// <summary>
    /// Una llave en el texto es literal. Las carpetas las nombra el
    /// usuario y nada le impide llamar a una "{plantillas}".
    /// </summary>
    [TestMethod]
    public void test_una_llave_en_el_texto_no_revienta()
    {
        Assert.AreEqual("¿Eliminar la carpeta {raro}?",
            Textos.T("¿Eliminar la carpeta %s?", "{raro}"));
    }

    /// <summary>
    /// Las tildes y los signos de apertura, que se habian perdido en los
    /// cuatro idiomas. Venia heredado de la version en Python, donde los
    /// nombres de idioma ya estaban sin acentuar; la regla de "sin tildes
    /// en el codigo" es para identificadores y comentarios, no para lo
    /// que lee el usuario.
    /// </summary>
    [TestMethod]
    public void test_los_textos_llevan_sus_tildes()
    {
        Assert.AreEqual("Español", Textos.Nombres["es"]);
        Assert.AreEqual("Português", Textos.Nombres["pt"]);
        Assert.AreEqual("Français", Textos.Nombres["fr"]);

        // Espaniol: la clave ES el texto, asi que se comprueba la clave.
        foreach (var esperado in (string[])[
            "Sí, borrar",
            "Cómo se enseñan",
            "Según Windows",
            "¿Eliminar la carpeta %s?",
            "¿Vaciar el historial? Los fijados se quedan.",
            "Nada coincide con esa búsqueda",
            "Quitar numeración y viñetas"])
        {
            Assert.Contains(esperado, Textos.Tablas["en"].Keys,
                $"la clave espaniola '{esperado}' no esta como se escribe");
        }

        Textos.Idioma = "fr";
        Assert.AreEqual("Récent", Textos.T("Reciente"));
        Assert.AreEqual("Enregistrés", Textos.T("Guardados"));
        Assert.AreEqual("Sélectionner", Textos.T("Seleccionar"));
        Assert.AreEqual("Système", Textos.T("Sistema"));
        Assert.AreEqual("Liste déroulante", Textos.T("Lista desplegable"));
        Assert.AreEqual("Forêt", Textos.T("Bosque"));

        Textos.Idioma = "pt";
        Assert.AreEqual("Aparência", Textos.T("Apariencia"));
        Assert.AreEqual("Limpar o histórico", Textos.T("Vaciar el historial"));
        Assert.AreEqual("Não foi possível abrir o link.",
            Textos.T("No se pudo abrir el enlace."));
    }

    /// <summary>Sin traduccion sale el espaniol, no un hueco.</summary>
    [TestMethod]
    public void test_lo_no_traducido_cae_en_espaniol()
    {
        Textos.Idioma = "fr";
        Assert.AreEqual("una frase que no existe",
            Textos.T("una frase que no existe"));
    }
}

[TestClass]
public sealed class PruebaAutoarranque : BaseConCarpetaTemporal
{
    /// <summary>
    /// Los tres casos de la preferencia. Se prueban aqui, sobre la
    /// decision pura, y no sobre el registro de Windows: HKCU es global
    /// y es del usuario, no de la prueba — una prueba que escriba ahi le
    /// cambia el arranque de sesion a quien la ejecute.
    /// </summary>
    [TestMethod]
    public void test_sin_preferencia_se_arranca_con_windows()
    {
        // Primer arranque: no hay config.json todavia.
        var a = new Almacen(Rutas);

        Assert.IsTrue(Autoarranque.Quiere(
            a.Pref(Autoarranque.Clave, Autoarranque.PorDefecto)));
    }

    [TestMethod]
    public void test_con_si_se_arranca_con_windows()
    {
        var a = new Almacen(Rutas);
        a.PonerPref(Autoarranque.Clave, "si");

        Assert.IsTrue(Autoarranque.Quiere(
            new Almacen(Rutas).Pref(Autoarranque.Clave, Autoarranque.PorDefecto)));
    }

    [TestMethod]
    public void test_con_no_no_se_arranca_con_windows()
    {
        var a = new Almacen(Rutas);
        a.PonerPref(Autoarranque.Clave, "no");

        Assert.IsFalse(Autoarranque.Quiere(
            new Almacen(Rutas).Pref(Autoarranque.Clave, Autoarranque.PorDefecto)));
    }

    /// <summary>
    /// Un config.json se edita a mano. "Si " con mayuscula o con un
    /// espacio de sobra sigue siendo que si.
    /// </summary>
    [TestMethod]
    public void test_el_si_se_lee_con_mano_ancha()
    {
        Assert.IsTrue(Autoarranque.Quiere("Si"));
        Assert.IsTrue(Autoarranque.Quiere(" si "));
        Assert.IsTrue(Autoarranque.Quiere("SI"));
    }

    /// <summary>
    /// Y lo que no es un si, no lo es — el mismo criterio que la version
    /// anterior, que comparaba con "si" tal cual.
    /// </summary>
    [TestMethod]
    public void test_lo_que_no_es_si_no_arranca()
    {
        Assert.IsFalse(Autoarranque.Quiere("no"));
        Assert.IsFalse(Autoarranque.Quiere(""));
        Assert.IsFalse(Autoarranque.Quiere("cualquier cosa"));
    }
}

[TestClass]
public sealed class PruebaVersiones
{
    /// <summary>
    /// La trampa de comparar versiones: como texto, "4.0.10" sale MENOR
    /// que "4.0.9" porque compara el "1" con el "9". Con diez parches
    /// publicados el aviso dejaria de aparecer, y en silencio.
    /// </summary>
    [TestMethod]
    public void test_la_decima_es_mayor_que_la_novena()
    {
        Assert.IsTrue(Versiones.HayNovedad("4.0.9", "4.0.10"),
            "4.0.10 tiene que ser mas nueva que 4.0.9");

        Assert.IsFalse(Versiones.HayNovedad("4.0.10", "4.0.9"));

        // Y que no sea casualidad de esos dos numeros.
        Assert.IsTrue(Versiones.HayNovedad("4.9.0", "4.10.0"));
        Assert.IsTrue(Versiones.HayNovedad("9.0.0", "10.0.0"));
    }

    [TestMethod]
    public void test_la_misma_version_no_es_novedad()
    {
        Assert.IsFalse(Versiones.HayNovedad("4.0.1", "4.0.1"));

        // Con distinto numero de partes tampoco: System.Version trata
        // las que faltan como -1, y "4.0.1" le saldria menor que
        // "4.0.1.0" si no se normalizaran.
        Assert.IsFalse(Versiones.HayNovedad("4.0.1", "4.0.1.0"));
        Assert.IsFalse(Versiones.HayNovedad("4.0.1.0", "4.0.1"));
    }

    [TestMethod]
    public void test_la_v_del_tag_se_quita()
    {
        Assert.AreEqual("4.0.1", Versiones.SinLaV("v4.0.1"));
        Assert.AreEqual("4.0.1", Versiones.SinLaV("4.0.1"));
        Assert.AreEqual("", Versiones.SinLaV(null));

        // Y el tag entero tambien vale para comparar.
        Assert.IsTrue(Versiones.HayNovedad("4.0.1", "v4.1.0"));
    }

    /// <summary>
    /// Lo que no se entiende no avisa. Mejor callarse que sacarle al
    /// usuario una banda con cualquier cosa dentro.
    /// </summary>
    [TestMethod]
    public void test_lo_que_no_se_entiende_no_avisa()
    {
        Assert.IsFalse(Versiones.HayNovedad("4.0.1", "cuatro"));
        Assert.IsFalse(Versiones.HayNovedad("4.0.1", ""));
        Assert.IsFalse(Versiones.HayNovedad("4.0.1", null));
        Assert.IsFalse(Versiones.HayNovedad(null, "4.1.0"));

        // Un tag de prueba tampoco: no se interpreta y no se avisa.
        Assert.IsFalse(Versiones.HayNovedad("4.0.1", "v4.1.0-beta1"));
    }

    [TestMethod]
    public void test_se_comprueba_una_vez_al_dia()
    {
        var ahora = new DateTimeOffset(2026, 8, 13, 10, 0, 0, TimeSpan.Zero);

        // Sin fecha guardada: primer arranque, toca.
        Assert.IsTrue(Versiones.TocaComprobar(null, ahora));

        // Ya se miro hoy, aunque se reabra el programa diez veces.
        Assert.IsFalse(Versiones.TocaComprobar("2026-08-13", ahora));

        Assert.IsTrue(Versiones.TocaComprobar("2026-08-12", ahora));

        // Una fecha que no se entiende no puede dejar el aviso apagado
        // para siempre.
        Assert.IsTrue(Versiones.TocaComprobar("ayer", ahora));

        Assert.AreEqual("2026-08-13", Versiones.Hoy(ahora));
    }

    /// <summary>
    /// De cada version se avisa una sola vez. Una banda que sale todos
    /// los dias se deja de leer.
    /// </summary>
    [TestMethod]
    public void test_no_se_repite_el_aviso_de_la_misma_version()
    {
        Assert.IsTrue(Versiones.TocaAvisar("4.0.1", "4.1.0", null));
        Assert.IsFalse(Versiones.TocaAvisar("4.0.1", "4.1.0", "4.1.0"));

        // Pero de la siguiente si.
        Assert.IsTrue(Versiones.TocaAvisar("4.0.1", "4.2.0", "4.1.0"));

        // Y si no hay novedad, no se avisa aunque no conste avisada.
        Assert.IsFalse(Versiones.TocaAvisar("4.1.0", "4.1.0", null));
    }
}

[TestClass]
public sealed class PruebaMedidasDelPanel
{
    /// <summary>
    /// El tamaño del primer arranque tiene que caber entre los topes del
    /// redimensionado. Si no, el panel nace fuera de sus propios limites
    /// y el presentador lo encoge nada mas abrirse — un arranque que se
    /// ve mal solo la primera vez es de los que nadie reproduce.
    /// </summary>
    [TestMethod]
    public void test_tamano_inicial_dentro_de_los_limites()
    {
        Assert.IsGreaterThanOrEqualTo(Config.MinAncho, Config.AnchoDef);
        Assert.IsLessThanOrEqualTo(Config.MaxAncho, Config.AnchoDef);

        Assert.IsGreaterThanOrEqualTo(Config.MinAlto, Config.AltoDef);
        Assert.IsLessThanOrEqualTo(Config.MaxAlto, Config.AltoDef);
    }
}

/// <summary>
/// El bloc de apuntes. Vive en su propio archivo y no se pega nunca, asi
/// que lo que hay que fijar aqui es que no se mezcle con lo demas y que
/// el orden aguante.
/// </summary>
[TestClass]
public sealed class PruebaNotas : BaseConCarpetaTemporal
{
    static DateTimeOffset El(int dia) =>
        new(2026, 8, dia, 10, 0, 0, TimeSpan.FromHours(-4));

    /// <summary>
    /// Un notas.json escrito antes de la 4.15.0 lleva "texto" y no
    /// "runs". Tiene que abrirse igual.
    ///
    /// Es la prueba que no se puede saltar: si esto falla, el usuario
    /// actualiza y se encuentra el bloc vacio. Y no fallaria a gritos
    /// —el archivo se lee, la lista se pinta, los apuntes salen sin nada
    /// dentro— que es la forma mas cara de fallar.
    /// </summary>
    [TestMethod]
    public void test_lee_los_apuntes_de_antes_del_formato()
    {
        File.WriteAllText(Rutas.Notas, """
            [
             {
              "titulo": "Servidor",
              "texto": "Security details\\r\\nIAM role",
              "editada": "2026-08-01T10:00:00.0000000-04:00"
             }
            ]
            """);

        var a = new Almacen(Rutas);

        Assert.HasCount(1, a.Notas);
        Assert.AreEqual("Servidor", a.Notas[0].Titulo);
        Assert.AreEqual("Security details\\r\\nIAM role", Modelo.TextoDe(a.Notas[0].Runs));

        // Y al reescribirlo ya va en el formato nuevo, sin la clave
        // vieja: dejarla seria tener el mismo contenido en dos sitios
        // que pueden discrepar.
        a.GuardarNotas();

        string crudo = File.ReadAllText(Rutas.Notas);
        StringAssert.Contains(crudo, "runs");
        Assert.DoesNotContain("\"texto\"", crudo);

        Assert.AreEqual(
            "Security details\\r\\nIAM role",
            Modelo.TextoDe(new Almacen(Rutas).Notas[0].Runs));
    }

    /// <summary>El formato viaja al archivo y vuelve.</summary>
    [TestMethod]
    public void test_el_formato_del_apunte_sobrevive()
    {
        var a = new Almacen(Rutas);

        a.AnadirNota(Modelo.CrearNota(
            [
                new Fragmento { T = "en negrita", B = 1 },
                new Fragmento { T = " y normal" },
            ],
            El(1)));

        var leidos = new Almacen(Rutas).Notas[0].Runs;

        Assert.HasCount(2, leidos);
        Assert.AreEqual(1, leidos[0].B);
        Assert.AreEqual(0, leidos[1].B);
        Assert.AreEqual("en negrita y normal", Modelo.TextoDe(leidos));
    }

    [TestMethod]
    public void test_la_nota_se_guarda_en_su_propio_archivo()
    {
        var a = new Almacen(Rutas);
        a.AnadirNota(Modelo.CrearNota("comprar pan", El(1)));

        Assert.IsTrue(File.Exists(Rutas.Notas), "no se escribio notas.json");

        // Y sobre todo: no se cuela en lo que si se pega.
        Assert.IsFalse(File.Exists(Rutas.Datos),
            "un apunte no puede acabar en snippets.json");

        var otra = new Almacen(Rutas);
        Assert.HasCount(1, otra.Notas);
        Assert.AreEqual("comprar pan", Modelo.TextoDe(otra.Notas[0].Runs));
    }

    /// <summary>
    /// Lo ultimo tocado, arriba — como las notas rapidas de Windows. Se
    /// comprueba tras releer el archivo, no solo en memoria: el orden
    /// tiene que sobrevivir al disco.
    /// </summary>
    [TestMethod]
    public void test_lo_ultimo_tocado_queda_arriba()
    {
        var a = new Almacen(Rutas);
        a.AnadirNota(Modelo.CrearNota("la vieja", El(1)));
        a.AnadirNota(Modelo.CrearNota("la nueva", El(3)));
        a.AnadirNota(Modelo.CrearNota("la de enmedio", El(2)));

        CollectionAssert.AreEqual(
            new[] { "la nueva", "la de enmedio", "la vieja" },
            new Almacen(Rutas).Notas.Select(n => Modelo.TextoDe(n.Runs)).ToArray());
    }

    [TestMethod]
    public void test_editar_una_nota_la_sube_al_principio()
    {
        var a = new Almacen(Rutas);
        a.AnadirNota(Modelo.CrearNota("la vieja", El(1)));
        a.AnadirNota(Modelo.CrearNota("la nueva", El(3)));

        var vieja = a.Notas.Single(n => Modelo.TextoDe(n.Runs) == "la vieja");
        Assert.IsTrue(a.CambiarNota(
            vieja, [Modelo.CrearFragmento("la vieja, retocada")],
            El(5).ToString("O")));

        CollectionAssert.AreEqual(
            new[] { "la vieja, retocada", "la nueva" },
            new Almacen(Rutas).Notas.Select(n => Modelo.TextoDe(n.Runs)).ToArray());
    }

    /// <summary>
    /// Se busca por referencia y no por indice a proposito: la lista se
    /// reordena en cada guardado, asi que un indice tomado antes apunta
    /// a otra nota. Esta prueba fija justo eso — la que se borra es la
    /// que se pidio, no la que quedo en esa posicion.
    /// </summary>
    [TestMethod]
    public void test_se_borra_la_que_se_pidio_aunque_la_lista_se_reordene()
    {
        var a = new Almacen(Rutas);
        a.AnadirNota(Modelo.CrearNota("primera", El(1)));
        a.AnadirNota(Modelo.CrearNota("segunda", El(2)));
        a.AnadirNota(Modelo.CrearNota("tercera", El(3)));

        var segunda = a.Notas.Single(n => Modelo.TextoDe(n.Runs) == "segunda");
        Assert.IsTrue(a.BorrarNota(segunda));

        CollectionAssert.AreEqual(
            new[] { "tercera", "primera" },
            new Almacen(Rutas).Notas.Select(n => Modelo.TextoDe(n.Runs)).ToArray());
    }

    [TestMethod]
    public void test_borrar_algo_que_ya_no_esta_no_revienta()
    {
        var a = new Almacen(Rutas);
        var suelta = Modelo.CrearNota("nunca se anadio", El(1));

        Assert.IsFalse(a.BorrarNota(suelta));
        Assert.IsFalse(a.CambiarNota(
            suelta, [Modelo.CrearFragmento("algo")], El(2).ToString("O")));
    }

    /// <summary>
    /// Un archivo escrito a mano puede no traer fecha. Eso no puede
    /// tumbar el arranque: la nota sin fecha se coloca al final y las
    /// demas conservan su orden.
    /// </summary>
    [TestMethod]
    public void test_una_nota_sin_fecha_no_rompe_el_orden()
    {
        File.WriteAllText(Rutas.Notas,
            """
            [
              { "texto": "sin fecha" },
              { "texto": "con fecha", "editada": "2026-08-01T10:00:00.0000000-04:00" }
            ]
            """);

        CollectionAssert.AreEqual(
            new[] { "con fecha", "sin fecha" },
            new Almacen(Rutas).Notas.Select(n => Modelo.TextoDe(n.Runs)).ToArray());
    }

    /// <summary>
    /// Los saltos se normalizan al entrar, como en todo lo que llega del
    /// usuario: una caja de WinUI devuelve \r a secas, y guardarlo asi
    /// deja un apunte de tres lineas convertido en una.
    /// </summary>
    [TestMethod]
    public void test_los_saltos_se_normalizan()
    {
        var a = new Almacen(Rutas);
        a.AnadirNota(Modelo.CrearNota("una\rdos\ntres", El(1)));

        Assert.AreEqual(
            "una\r\ndos\r\ntres",
            Modelo.TextoDe(new Almacen(Rutas).Notas[0].Runs));

        var n = a.Notas[0];
        a.CambiarNota(
            n, [Modelo.CrearFragmento("cuatro\rcinco")],
            El(2).ToString("O"));

        Assert.AreEqual(
            "cuatro\r\ncinco",
            Modelo.TextoDe(new Almacen(Rutas).Notas[0].Runs));
    }

    /// <summary>
    /// La fecha se escribe en ISO-8601 y no en el formato de la region.
    /// Con «15/08/2026», un equipo configurado en ingles lee el mismo
    /// archivo como el 8 de marzo, y el orden de la lista cambia solo.
    /// </summary>
    [TestMethod]
    public void test_la_fecha_va_en_iso_8601()
    {
        var nota = Modelo.CrearNota("x", El(9));

        StringAssert.StartsWith(nota.Editada, "2026-08-09T10:00:00");
        StringAssert.Contains(nota.Editada, "-04:00");
    }
}

/// <summary>
/// Lo que se ve en la tarjeta de un apunte sin abrirlo. La regla es que
/// tiene que distinguir dos apuntes que empiezan igual, que es
/// justamente lo que una sola linea no hace.
/// </summary>
[TestClass]
public sealed class PruebaVistazo
{
    /// <summary>Los saltos se conservan; no es un renglon.</summary>
    [TestMethod]
    public void test_conserva_los_saltos()
    {
        var v = Modelo.Vistazo("Security details\r\nIAM role\r\nOwner ID");

        Assert.AreEqual(3, v.Split('\n').Length);
        Assert.AreEqual("Security details", v.Split('\n')[0]);
    }

    /// <summary>
    /// El caso que motivo todo esto: dos apuntes con la misma primera
    /// linea. Resumidos a un renglon salian identicos en la lista.
    /// </summary>
    [TestMethod]
    public void test_distingue_dos_que_empiezan_igual()
    {
        var a = Modelo.Vistazo("Security details\r\nIAM role\r\nOwner 111");
        var b = Modelo.Vistazo("Security details\r\nIAM role\r\nOwner 222");

        Assert.AreNotEqual(a, b);
        StringAssert.Contains(a, "111");
    }

    [TestMethod]
    public void test_se_salta_los_huecos_de_arriba_y_de_abajo()
    {
        Assert.AreEqual(
            "Lo primero de verdad",
            Modelo.Vistazo("\r\n   \r\nLo primero de verdad\r\n\r\n"));
    }

    [TestMethod]
    public void test_corta_por_lineas()
    {
        var muchas = string.Join(
            "\r\n", Enumerable.Range(1, 20).Select(i => "linea " + i));

        Assert.AreEqual(6, Modelo.Vistazo(muchas).Split('\n').Length);
    }

    /// <summary>
    /// La segunda red: seis lineas de mil caracteres tampoco caben.
    /// </summary>
    [TestMethod]
    public void test_corta_por_caracteres()
    {
        var v = Modelo.Vistazo(new string('x', 500));

        Assert.IsTrue(v.Length <= 241, "salieron " + v.Length);
        StringAssert.EndsWith(v, "…");
    }

    [TestMethod]
    public void test_vacio_no_revienta()
    {
        Assert.AreEqual("", Modelo.Vistazo(""));
        Assert.AreEqual("", Modelo.Vistazo("   \r\n\r\n  "));
    }
}

/// <summary>
/// Llamar a un apunte por su nombre. Es lo que convierte el bloc en algo
/// que se usa: sin nombre hay que reconocer la nota por como empieza, y
/// con veinte apuntes eso deja de funcionar.
/// </summary>
[TestClass]
public sealed class PruebaNombreDeApuntes : BaseConCarpetaTemporal
{
    static Nota Apunte(string titulo, string texto) => new()
    {
        Titulo = titulo,
        Runs = [Modelo.CrearFragmento(texto)],
        Editada = "2026-09-10T10:00:00.0000000-04:00",
    };

    [TestMethod]
    public void test_sin_nombre_vale_la_primera_linea()
    {
        Assert.AreEqual(
            "Security details",
            Modelo.NombreDe(Apunte("", "Security details\r\nIAM role")));
    }

    [TestMethod]
    public void test_con_nombre_manda_el_nombre()
    {
        Assert.AreEqual(
            "Servidor AWS",
            Modelo.NombreDe(Apunte("Servidor AWS", "Security details\r\nIAM role")));
    }

    /// <summary>
    /// El nombre pesa mas que el cuerpo. Si no, buscar «servidor» pondria
    /// primero cualquier apunte que mencione la palabra por dentro, y el
    /// que se llama asi quedaria enterrado.
    /// </summary>
    [TestMethod]
    public void test_el_que_se_llama_asi_va_primero()
    {
        var almacen = new Almacen(Rutas);

        almacen.AnadirNota(Apunte("Otra cosa", "aqui hablo del servidor y del servidor"));
        almacen.AnadirNota(Apunte("Servidor AWS", "IAM role"));

        var salen = almacen.BuscarNotas("servidor");

        Assert.AreEqual(2, salen.Count);
        Assert.AreEqual("Servidor AWS", salen[0].Titulo);
    }

    [TestMethod]
    public void test_encuentra_por_el_cuerpo_tambien()
    {
        var almacen = new Almacen(Rutas);
        almacen.AnadirNota(Apunte("Servidor AWS", "Owner ID 334716554232"));

        Assert.AreEqual(1, almacen.BuscarNotas("334716554232").Count);
        Assert.AreEqual(0, almacen.BuscarNotas("nada de esto").Count);
    }

    /// <summary>Sin escribir nada salen todos, sin filtrar.</summary>
    [TestMethod]
    public void test_consulta_vacia_los_devuelve_todos()
    {
        var almacen = new Almacen(Rutas);
        almacen.AnadirNota(Apunte("Uno", "a"));
        almacen.AnadirNota(Apunte("Dos", "b"));

        Assert.AreEqual(2, almacen.BuscarNotas("").Count);
        Assert.AreEqual(2, almacen.BuscarNotas("   ").Count);
    }

    /// <summary>
    /// Las tildes dan igual, como en el buscador de siempre.
    /// </summary>
    [TestMethod]
    public void test_las_tildes_dan_igual()
    {
        var almacen = new Almacen(Rutas);
        almacen.AnadirNota(Apunte("Reunión de equipo", "notas"));

        Assert.AreEqual(1, almacen.BuscarNotas("reunion").Count);
    }

    /// <summary>
    /// El nombre viaja al archivo y vuelve. Una clave nueva que no se
    /// relea deja al usuario renombrando lo mismo cada vez.
    /// </summary>
    [TestMethod]
    public void test_el_nombre_sobrevive_al_archivo()
    {
        var primero = new Almacen(Rutas);
        primero.AnadirNota(Modelo.CrearNota(
            "algo", DateTimeOffset.Now, "Mi pizarra"));

        var segundo = new Almacen(Rutas);

        Assert.AreEqual(1, segundo.Notas.Count);
        Assert.AreEqual("Mi pizarra", segundo.Notas[0].Titulo);
    }
}

/// <summary>
/// Las imagenes copiadas: cabeceras, huella y que la misma captura no
/// se guarde dos veces. Hasta la 4.15.0 cada captura de Recortes dejaba
/// dos BMP de 9 MB, y el antivirus del equipo escaneaba los dos.
/// </summary>
[TestClass]
public sealed class PruebaImagenes : BaseConCarpetaTemporal
{
    /// <summary>Una cabecera BITMAPINFOHEADER de 40 bytes y nada mas.</summary>
    static byte[] Cabecera(int bits, uint compresion, uint coloresUsados = 0,
                           int tamCabecera = 40, int extra = 0)
    {
        var dib = new byte[tamCabecera + extra];
        BitConverter.GetBytes(tamCabecera).CopyTo(dib, 0);
        BitConverter.GetBytes(2).CopyTo(dib, 4);
        BitConverter.GetBytes(2).CopyTo(dib, 8);
        BitConverter.GetBytes((ushort)1).CopyTo(dib, 12);
        BitConverter.GetBytes((ushort)bits).CopyTo(dib, 14);
        BitConverter.GetBytes(compresion).CopyTo(dib, 16);
        BitConverter.GetBytes(coloresUsados).CopyTo(dib, 32);
        return dib;
    }

    static int Desplazamiento(byte[] bmp) => BitConverter.ToInt32(bmp, 10);

    /// <summary>
    /// El caso de siempre, 24 o 32 bits sin mascaras: 14 + 40.
    /// </summary>
    [TestMethod]
    public void test_bmp_sin_mascaras_empieza_en_54()
    {
        var bmp = Imagenes.DibABmp(Cabecera(32, 0, extra: 16));

        Assert.AreEqual((byte)'B', bmp[0]);
        Assert.AreEqual((byte)'M', bmp[1]);
        Assert.AreEqual(bmp.Length, BitConverter.ToInt32(bmp, 2));
        Assert.AreEqual(54, Desplazamiento(bmp));
    }

    /// <summary>
    /// BI_BITFIELDS con la cabecera corta lleva tres mascaras detras.
    /// Con el 54 fijo de antes, el visor las leia como pixeles.
    /// </summary>
    [TestMethod]
    public void test_bmp_con_mascaras_salta_las_mascaras()
    {
        var bmp = Imagenes.DibABmp(Cabecera(32, 3, extra: 12 + 16));

        Assert.AreEqual(66, Desplazamiento(bmp));
    }

    /// <summary>Uno de 8 bits trae paleta: 256 colores de 4 bytes.</summary>
    [TestMethod]
    public void test_bmp_de_8_bits_salta_la_paleta()
    {
        var bmp = Imagenes.DibABmp(Cabecera(8, 0, extra: 1024 + 4));

        Assert.AreEqual(54 + 1024, Desplazamiento(bmp));
    }

    /// <summary>La V5 ya lleva las mascaras dentro de sus 124 bytes.</summary>
    [TestMethod]
    public void test_bmp_v5_no_suma_mascaras()
    {
        var bmp = Imagenes.DibABmp(Cabecera(32, 3, tamCabecera: 124, extra: 16));

        Assert.AreEqual(14 + 124, Desplazamiento(bmp));
    }

    /// <summary>Un DIB roto no puede tirar la aplicacion.</summary>
    [TestMethod]
    public void test_dib_corto_no_revienta()
    {
        var bmp = Imagenes.DibABmp([1, 2, 3]);

        Assert.HasCount(17, bmp);
        Assert.IsLessThanOrEqualTo(bmp.Length, Desplazamiento(bmp));
    }

    /// <summary>
    /// El DIB que se arma para pegar va de abajo arriba: la primera fila
    /// que entrega el decodificador es la ultima del archivo.
    /// </summary>
    [TestMethod]
    public void test_dib_va_de_abajo_arriba()
    {
        byte[] pixeles =
        [
            1, 1, 1, 1,   2, 2, 2, 2,
            3, 3, 3, 3,   4, 4, 4, 4,
        ];

        var dib = Imagenes.Dib(2, 2, pixeles);

        Assert.HasCount(40 + 16, dib);
        Assert.AreEqual(40, BitConverter.ToInt32(dib, 0));
        Assert.AreEqual(2, BitConverter.ToInt32(dib, 4));
        Assert.AreEqual(2, BitConverter.ToInt32(dib, 8), "alto positivo");
        Assert.AreEqual(32, BitConverter.ToUInt16(dib, 14));
        Assert.AreEqual(0u, BitConverter.ToUInt32(dib, 16), "BI_RGB");
        Assert.AreEqual(16, BitConverter.ToInt32(dib, 20));
        Assert.AreEqual(3, dib[40], "la fila de abajo va primero");
        Assert.AreEqual(1, dib[48]);
        Assert.AreEqual(40, Imagenes.InicioPixeles(dib));
    }

    [TestMethod]
    public void test_dib_con_pixeles_de_menos_lanza()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Imagenes.Dib(2, 2, new byte[15]));
    }

    [TestMethod]
    public void test_la_firma_depende_de_pixeles_y_tamano()
    {
        byte[] a = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[] b = [1, 2, 3, 4, 5, 6, 7, 9];

        Assert.AreEqual(Imagenes.Firma(2, 1, a), Imagenes.Firma(2, 1, [.. a]));
        Assert.AreNotEqual(Imagenes.Firma(2, 1, a), Imagenes.Firma(2, 1, b));
        Assert.AreNotEqual(Imagenes.Firma(2, 1, a), Imagenes.Firma(1, 2, a),
            "mismos bytes, otra forma: otra imagen");
    }

    int ArchivosDeImagen() =>
        Directory.Exists(Rutas.Imagenes)
            ? Directory.GetFiles(Rutas.Imagenes).Length
            : 0;

    /// <summary>
    /// El fallo que se vio en la maquina del usuario: la misma captura
    /// dos veces en un segundo. La segunda no toca el disco.
    /// </summary>
    [TestMethod]
    public void test_la_misma_imagen_seguida_se_guarda_una_vez()
    {
        var a = new Almacen(Rutas);

        Assert.IsTrue(a.GuardarImagen([1, 2, 3], "png", "AAA"));
        Assert.IsFalse(a.GuardarImagen([1, 2, 3], "png", "AAA"));

        Assert.HasCount(1, a.Hist);
        Assert.AreEqual(1, ArchivosDeImagen());
        Assert.EndsWith(".png", a.Hist[0].Ruta!);
    }

    [TestMethod]
    public void test_imagenes_distintas_se_guardan_las_dos()
    {
        var a = new Almacen(Rutas);

        Assert.IsTrue(a.GuardarImagen([1], "png", "AAA"));
        Thread.Sleep(5); // el nombre lleva los milisegundos
        Assert.IsTrue(a.GuardarImagen([2], "png", "BBB"));

        Assert.HasCount(2, a.Hist);
    }

    /// <summary>
    /// Mismo criterio que con el texto: volver a copiar algo de hace
    /// rato es legitimo, solo se descarta lo de hace un momento.
    /// </summary>
    [TestMethod]
    public void test_la_misma_imagen_mas_tarde_si_se_guarda()
    {
        var a = new Almacen(Rutas);

        a.GuardarImagen([1], "png", "AAA");

        for (int i = 0; i < 4; i++)
            a.Anotar(new Entrada { Texto = $"texto {i}" });

        Assert.IsTrue(a.GuardarImagen([1], "png", "AAA"));
    }

    /// <summary>
    /// La huella va al archivo, asi que reiniciar entre las dos copias
    /// no las convierte en dos imagenes.
    /// </summary>
    [TestMethod]
    public void test_la_firma_sobrevive_al_archivo()
    {
        var primero = new Almacen(Rutas);
        primero.GuardarImagen([1], "png", "AAA");
        primero.Volcar(forzar: true);

        var segundo = new Almacen(Rutas);

        Assert.AreEqual("AAA", segundo.Hist[0].Firma);
        Assert.IsTrue(segundo.ImagenReciente("AAA"));
    }

    /// <summary>
    /// Las entradas de texto no ganan una clave nueva en el JSON: un
    /// historial de antes se vuelve a escribir igual que estaba.
    /// </summary>
    [TestMethod]
    public void test_el_texto_no_escribe_firma()
    {
        var a = new Almacen(Rutas);
        a.Anotar(new Entrada { Texto = "hola" });
        a.Volcar(forzar: true);

        StringAssert.DoesNotMatch(
            File.ReadAllText(Rutas.Historial),
            new System.Text.RegularExpressions.Regex("firma"));
    }

    /// <summary>
    /// Sin huella, como cuando la conversion a PNG falla, se guarda
    /// siempre: preferible un duplicado a perder la copia.
    /// </summary>
    [TestMethod]
    public void test_sin_firma_no_se_descarta()
    {
        var a = new Almacen(Rutas);

        Assert.IsTrue(a.GuardarImagen([1]));
        Thread.Sleep(5);
        Assert.IsTrue(a.GuardarImagen([1]));

        Assert.EndsWith(".bmp", a.Hist[0].Ruta!);
    }

    /// <summary>
    /// Una sesion congelada no escribe nada, imagenes incluidas: antes
    /// estas se escribian igual, porque no pasan por Escribir.
    /// </summary>
    [TestMethod]
    public void test_congelado_no_guarda_imagenes()
    {
        var a = new Almacen(Rutas);
        a.Congelar("de prueba");

        Assert.IsFalse(a.GuardarImagen([1], "png", "AAA"));
        Assert.AreEqual(0, ArchivosDeImagen());
        Assert.IsEmpty(a.Hist);
    }
}

/// <summary>
/// El color de una nota. No puede cambiar la fecha de la nota ni
/// ensuciar un notas.json de antes.
/// </summary>
[TestClass]
public sealed class PruebaColoresDeNotas : BaseConCarpetaTemporal
{
    static DateTimeOffset El(int dia) =>
        new(2026, 8, dia, 10, 0, 0, TimeSpan.FromHours(-4));

    [TestMethod]
    public void test_una_nota_sin_tocar_no_escribe_color()
    {
        var a = new Almacen(Rutas);
        a.AnadirNota(Modelo.CrearNota("hola", El(1)));

        string json = File.ReadAllText(Rutas.Notas);

        Assert.DoesNotContain("\"color\"", json);
    }

    [TestMethod]
    public void test_el_color_vuelve_del_archivo()
    {
        var a = new Almacen(Rutas);
        var nota = Modelo.CrearNota("hola", El(1));
        a.AnadirNota(nota);

        Assert.IsTrue(a.CambiarColor(nota, "verde"));

        var b = new Almacen(Rutas);
        Assert.AreEqual("verde", ColoresNota.De(b.Notas[0]));
    }

    /// <summary>
    /// Volver al de fabrica deja la clave fuera, igual que si nunca se
    /// hubiera tocado.
    /// </summary>
    [TestMethod]
    public void test_el_color_de_fabrica_no_se_escribe()
    {
        var a = new Almacen(Rutas);
        var nota = Modelo.CrearNota("hola", El(1));
        a.AnadirNota(nota);

        a.CambiarColor(nota, "rosa");
        a.CambiarColor(nota, ColoresNota.PorDefecto);

        Assert.IsNull(nota.Color);
        Assert.DoesNotContain("\"color\"", File.ReadAllText(Rutas.Notas));
    }

    [TestMethod]
    public void test_un_color_que_no_existe_no_se_acepta()
    {
        var a = new Almacen(Rutas);
        var nota = Modelo.CrearNota("hola", El(1));
        a.AnadirNota(nota);

        Assert.IsFalse(a.CambiarColor(nota, "fucsia"));
        Assert.AreEqual(ColoresNota.PorDefecto, ColoresNota.De(nota));
    }

    /// <summary>
    /// Un notas.json editado a mano con un color raro no deja la nota sin
    /// color: sale con el de fabrica.
    /// </summary>
    [TestMethod]
    public void test_un_color_raro_en_el_archivo_sale_de_fabrica()
    {
        var nota = new Nota { Color = "fucsia" };

        Assert.AreEqual(ColoresNota.PorDefecto, ColoresNota.De(nota));
    }

    /// <summary>
    /// Pintar una nota no es escribirla: no cambia su fecha ni la sube al
    /// principio de la lista.
    /// </summary>
    [TestMethod]
    public void test_el_color_no_cambia_el_orden()
    {
        var a = new Almacen(Rutas);
        var vieja = Modelo.CrearNota("la vieja", El(1));
        var nueva = Modelo.CrearNota("la nueva", El(3));
        a.AnadirNota(vieja);
        a.AnadirNota(nueva);

        string antes = vieja.Editada;

        a.CambiarColor(vieja, "azul");

        Assert.AreEqual(antes, vieja.Editada);
        Assert.AreSame(nueva, a.Notas[0]);
    }

    /// <summary>
    /// Una nota que ya se borro no se puede pintar: escribirla la haria
    /// reaparecer en el archivo.
    /// </summary>
    [TestMethod]
    public void test_una_nota_borrada_no_cambia_de_color()
    {
        var a = new Almacen(Rutas);
        var nota = Modelo.CrearNota("hola", El(1));
        a.AnadirNota(nota);
        a.BorrarNota(nota);

        Assert.IsFalse(a.CambiarColor(nota, "verde"));
        Assert.IsEmpty(new Almacen(Rutas).Notas);
    }
}

/// <summary>
/// El volcado del historial bajo demanda: la aplicacion solo programa un
/// volcado cuando hay algo pendiente, asi que lo pendiente tiene que
/// decirse bien.
/// </summary>
[TestClass]
public sealed class PruebaVolcadoPendiente : BaseConCarpetaTemporal
{
    [TestMethod]
    public void test_una_copia_deja_el_historial_pendiente_hasta_volcarlo()
    {
        var a = new Almacen(Rutas);
        Assert.IsFalse(a.HistPendiente, "recien abierto no hay nada pendiente");

        a.Anotar(new Entrada { Texto = "hola" });
        Assert.IsTrue(a.HistPendiente);

        a.Volcar(forzar: true);
        Assert.IsFalse(a.HistPendiente);
        Assert.Contains("hola", File.ReadAllText(Rutas.Historial));
    }

    /// <summary>
    /// Volcar antes del intervalo no escribe, y lo pendiente tiene que
    /// seguir pendiente: si no, la aplicacion no volveria a pedirlo y la
    /// copia se quedaria sin escribir hasta la siguiente.
    /// </summary>
    [TestMethod]
    public void test_volcar_demasiado_pronto_lo_deja_pendiente()
    {
        var a = new Almacen(Rutas);

        a.Anotar(new Entrada { Texto = "uno" });
        a.Volcar(forzar: true);

        a.Anotar(new Entrada { Texto = "dos" });
        Assert.IsFalse(a.Volcar(), "dentro del intervalo no se escribe");
        Assert.IsTrue(a.HistPendiente);
    }
}

/// <summary>
/// Las decisiones del panel, sin abrir el panel: que se ve, como se
/// agrupa, que queda elegido al borrar y que se hace con un apunte.
/// </summary>
[TestClass]
public sealed class PruebaReglasPanel : BaseConCarpetaTemporal
{
    // ------------------------------------------------------- que se ve

    [TestMethod]
    public void test_sin_buscar_cada_pestana_enseña_lo_suyo()
    {
        Assert.AreEqual(ReglasPanel.Vista.Reciente, ReglasPanel.QueVista(ReglasPanel.Reciente, ""));
        Assert.AreEqual(ReglasPanel.Vista.Guardados, ReglasPanel.QueVista(ReglasPanel.Guardados, null));
        Assert.AreEqual(ReglasPanel.Vista.Apuntes, ReglasPanel.QueVista(ReglasPanel.Notas, ""));
    }

    [TestMethod]
    public void test_buscando_desde_notas_solo_se_buscan_apuntes()
    {
        Assert.AreEqual(ReglasPanel.Vista.BuscarApuntes, ReglasPanel.QueVista(ReglasPanel.Notas, "pan"));
        Assert.AreEqual(ReglasPanel.Vista.BuscarTodo, ReglasPanel.QueVista(ReglasPanel.Reciente, "pan"));
        Assert.AreEqual(ReglasPanel.Vista.BuscarTodo, ReglasPanel.QueVista(ReglasPanel.Guardados, "pan"));
    }

    [TestMethod]
    public void test_un_buscador_con_espacios_no_es_una_busqueda()
    {
        Assert.AreEqual(ReglasPanel.Vista.Reciente, ReglasPanel.QueVista(ReglasPanel.Reciente, "   "));
    }

    [TestMethod]
    public void test_la_carpeta_filtra_los_guardados_pero_no_la_busqueda()
    {
        var a = new Almacen(Rutas);
        a.AnadirSnippet(Modelo.CrearSnippet("factura de luz", "Casa"));
        a.AnadirSnippet(Modelo.CrearSnippet("factura de agua", "Trabajo"));
        var idx = new Indice(a);

        var deCasa = ReglasPanel.Contenido(a, idx, ReglasPanel.Vista.Guardados, "", "Casa");
        Assert.HasCount(1, deCasa);

        var todas = ReglasPanel.Contenido(a, idx, ReglasPanel.Vista.Guardados, "", null);
        Assert.HasCount(2, todas);

        var buscando = ReglasPanel.Contenido(a, idx, ReglasPanel.Vista.BuscarTodo, "factura", "Casa");
        Assert.HasCount(2, buscando, "buscar cruza todas las carpetas");
    }

    [TestMethod]
    public void test_reciente_enseña_lo_fijado_primero()
    {
        var a = new Almacen(Rutas);
        a.Anotar(new Entrada { Texto = "uno" });
        a.Anotar(new Entrada { Texto = "dos" });
        a.Fijar(a.Hist.Single(e => e.Texto == "uno"));

        var lista = ReglasPanel.Contenido(a, new Indice(a), ReglasPanel.Vista.Reciente, "", null);

        Assert.AreEqual("uno", ((Entrada)lista[0]).Texto);
    }

    // --------------------------------------------------- los grupos

    static string Tipo(string t) => t;

    [TestMethod]
    public void test_un_solo_grupo_va_sin_cabecera_y_entero()
    {
        var grupos = ReglasPanel.Agrupar([Tipos.Nota, Tipos.Nota], Tipo, _ => false);

        Assert.HasCount(1, grupos);
        Assert.IsFalse(grupos[0].ConCabecera);
        Assert.IsTrue(grupos[0].Abierto, "sin cabecera no se puede plegar");
        Assert.HasCount(2, grupos[0].Visibles);
    }

    [TestMethod]
    public void test_los_grupos_salen_en_orden_y_sin_vacios()
    {
        var grupos = ReglasPanel.Agrupar(
            [Tipos.Nota, Tipos.Marcador, Tipos.Nota, Tipos.Prompt], Tipo, _ => true);

        CollectionAssert.AreEqual(
            new[] { "marcadores", "prompts", "notas" },
            grupos.Select(g => g.Clave).ToArray());

        Assert.IsTrue(grupos.All(g => g.ConCabecera));
        Assert.AreEqual(2, grupos[^1].Cuantos);
    }

    [TestMethod]
    public void test_un_grupo_plegado_solo_enseña_su_cabecera()
    {
        var grupos = ReglasPanel.Agrupar(
            [Tipos.Nota, Tipos.Marcador], Tipo, clave => clave == "notas");

        var marcadores = grupos.Single(g => g.Clave == "marcadores");
        Assert.IsFalse(marcadores.Abierto);
        Assert.IsEmpty(marcadores.Visibles);
        Assert.AreEqual(1, marcadores.Cuantos, "la cabecera sigue contando lo que hay");

        Assert.HasCount(1, grupos.Single(g => g.Clave == "notas").Visibles);
    }

    [TestMethod]
    public void test_sin_guardados_no_hay_grupos()
    {
        Assert.IsEmpty(ReglasPanel.Agrupar(Array.Empty<string>(), Tipo, _ => true));
    }

    // ------------------------------------------------ elegir y borrar

    [TestMethod]
    public void test_la_primera_tarjeta_salta_las_cabeceras()
    {
        Assert.AreEqual(1, ReglasPanel.PrimeraTarjeta([false, true, true]));
        Assert.AreEqual(-1, ReglasPanel.PrimeraTarjeta([false, false]));
        Assert.AreEqual(-1, ReglasPanel.PrimeraTarjeta([]));
    }

    [TestMethod]
    public void test_al_borrar_queda_la_que_ocupa_su_sitio()
    {
        // Habia [t, t, t] y se borro la del medio: quedan dos.
        Assert.AreEqual(1, ReglasPanel.TrasBorrar([true, true], 1));
    }

    /// <summary>
    /// Borrar la ultima deja elegida la anterior. Hasta la 4.17.0 se
    /// volvia a la primera de toda la lista.
    /// </summary>
    [TestMethod]
    public void test_al_borrar_la_ultima_queda_la_anterior()
    {
        Assert.AreEqual(1, ReglasPanel.TrasBorrar([true, true], 2));
    }

    [TestMethod]
    public void test_al_borrar_se_salta_la_cabecera_que_queda_en_su_sitio()
    {
        // [cabecera, t, cabecera, t]: si en su sitio queda una cabecera,
        // la tarjeta de debajo.
        Assert.AreEqual(3, ReglasPanel.TrasBorrar([false, true, false, true], 2));

        // Y si debajo solo quedan cabeceras, la tarjeta de arriba.
        Assert.AreEqual(1, ReglasPanel.TrasBorrar([false, true, false], 2));
    }

    [TestMethod]
    public void test_al_borrar_la_ultima_tarjeta_no_queda_ninguna()
    {
        Assert.AreEqual(-1, ReglasPanel.TrasBorrar([], 0));
        Assert.AreEqual(-1, ReglasPanel.TrasBorrar([false], 0));
    }

    // ---------------------------------------------------- los apuntes

    [TestMethod]
    public void test_un_apunte_que_se_deja_sin_texto_ni_nombre_se_borra()
    {
        Assert.AreEqual(ReglasPanel.AlGuardar.Borrar,
            ReglasPanel.QueHacerConApunte("  \r\n ", " ", hayCambios: true, alSalir: true));
        Assert.AreEqual(ReglasPanel.AlGuardar.Borrar,
            ReglasPanel.QueHacerConApunte("", "", hayCambios: false, alSalir: true));
    }

    /// <summary>
    /// El fallo de la 4.18.0: vaciar un apunte para reescribirlo y parar
    /// un momento lo borraba, y lo escrito despues se perdia.
    /// </summary>
    [TestMethod]
    public void test_el_guardado_automatico_nunca_borra()
    {
        Assert.AreEqual(ReglasPanel.AlGuardar.Nada,
            ReglasPanel.QueHacerConApunte("", "", hayCambios: true, alSalir: false));
    }

    [TestMethod]
    public void test_un_apunte_solo_con_nombre_se_queda()
    {
        Assert.AreEqual(ReglasPanel.AlGuardar.Guardar,
            ReglasPanel.QueHacerConApunte("", "Lista de la compra", hayCambios: true, alSalir: true));
    }

    [TestMethod]
    public void test_un_apunte_sin_cambios_no_toca_el_disco()
    {
        Assert.AreEqual(ReglasPanel.AlGuardar.Nada,
            ReglasPanel.QueHacerConApunte("hola", "", hayCambios: false, alSalir: true));
        Assert.AreEqual(ReglasPanel.AlGuardar.Nada,
            ReglasPanel.QueHacerConApunte("hola", "", hayCambios: false, alSalir: false));
    }
}

/// <summary>
/// Los fallos que encontro la revision de la 4.18.0, cada uno con el caso
/// que lo reproducia. Si alguno vuelve, su prueba lo dice.
/// </summary>
[TestClass]
public sealed class PruebaRevision418 : BaseConCarpetaTemporal
{
    static DateTimeOffset El(int dia) =>
        new(2026, 8, dia, 10, 0, 0, TimeSpan.FromHours(-4));

    /// <summary>
    /// Una escritura que falla deja el historial pendiente, para que el
    /// siguiente volcado o el del cierre lo vuelvan a intentar.
    /// </summary>
    [TestMethod]
    public void test_si_el_volcado_falla_el_historial_sigue_pendiente()
    {
        var a = new Almacen(Rutas);
        a.Anotar(new Entrada { Texto = "importante" });

        // Una carpeta donde va el archivo: mover el temporal encima falla.
        Directory.CreateDirectory(Rutas.Historial);

        a.Volcar(forzar: true);
        Assert.IsTrue(a.HistPendiente, "no se escribio: tiene que seguir pendiente");

        Directory.Delete(Rutas.Historial);

        Assert.IsTrue(a.Volcar(forzar: true));
        Assert.IsFalse(a.HistPendiente);
        Assert.Contains("importante", File.ReadAllText(Rutas.Historial));
    }

    [TestMethod]
    public void test_congelado_el_volcado_no_queda_pendiente_para_siempre()
    {
        var a = new Almacen(Rutas);
        a.Anotar(new Entrada { Texto = "x" });
        a.Congelar("de prueba");

        a.Volcar(forzar: true);

        Assert.IsFalse(a.HistPendiente);
        Assert.IsFalse(File.Exists(Rutas.Historial));
    }

    [TestMethod]
    public void test_congelado_no_borra_imagenes_del_disco()
    {
        var a = new Almacen(Rutas);
        a.GuardarImagen([1, 2, 3], "png", "AAA");
        a.Volcar(forzar: true);

        string ruta = a.Hist[0].Ruta!;
        a.Congelar("de prueba");

        a.Borrar(a.Hist[0]);
        a.VaciarHistorial();

        Assert.IsTrue(File.Exists(ruta), "el historial del disco sigue apuntandola");
    }

    /// <summary>
    /// Con cuatro fijadas, la misma copia dos veces seguidas entraba dos
    /// veces, y la misma captura se guardaba dos veces.
    /// </summary>
    [TestMethod]
    public void test_las_fijadas_no_tapan_la_deteccion_de_repetidos()
    {
        var a = new Almacen(Rutas);

        for (int i = 0; i < 4; i++)
        {
            a.Anotar(new Entrada { Texto = $"fijada {i}" });
            a.Fijar(a.Hist.First(e => e.Texto == $"fijada {i}"));
        }

        Assert.IsTrue(a.Anotar(new Entrada { Texto = "copia" }));
        Assert.IsFalse(a.Anotar(new Entrada { Texto = "copia" }));

        Assert.IsTrue(a.GuardarImagen([1], "png", "F1"));
        Assert.IsFalse(a.GuardarImagen([1], "png", "F1"));
    }

    /// <summary>
    /// Fijar no mueve la entrada. Con una fijada mas abajo, la copia
    /// nueva se colaba debajo de otras mas viejas.
    /// </summary>
    [TestMethod]
    public void test_la_copia_nueva_va_la_primera_de_las_sin_fijar()
    {
        var a = new Almacen(Rutas);
        a.Anotar(new Entrada { Texto = "c" });
        a.Anotar(new Entrada { Texto = "b" });
        a.Anotar(new Entrada { Texto = "a" });
        a.Fijar(a.Hist.Single(e => e.Texto == "c"));

        a.Anotar(new Entrada { Texto = "d" });

        CollectionAssert.AreEqual(
            new[] { "c", "d", "a", "b" },
            a.HistOrdenado().Select(e => e.Texto).ToArray());
    }

    [TestMethod]
    public void test_una_ruta_acabada_en_barra_se_entrecomilla_bien()
    {
        // «"C:\Mis datos\"» se leia como C:\Mis datos" —con la comilla
        // dentro—. Las barras del final se doblan.
        Assert.AreEqual("--datos \"C:\\Mis datos\\\\\"",
            Argumentos.Componer(["--datos", "C:\\Mis datos\\"]));
    }

    [TestMethod]
    public void test_tabuladores_vacios_y_comillas_se_entrecomillan()
    {
        Assert.AreEqual("\"a\tb\"", Argumentos.Componer(["a\tb"]));
        Assert.AreEqual("--x \"\" y", Argumentos.Componer(["--x", "", "y"]));
        Assert.AreEqual("\"di \\\"hola\\\"\"", Argumentos.Componer(["di \"hola\""]));
    }

    /// <summary>
    /// La noche del cambio de hora: la edicion posterior, con otro
    /// desfase, tiene que quedar arriba.
    /// </summary>
    [TestMethod]
    public void test_las_notas_se_ordenan_por_el_instante_y_no_por_el_texto()
    {
        var a = new Almacen(Rutas);
        var antes = Modelo.CrearNota("antes", El(1));
        var despues = Modelo.CrearNota("despues", El(1));
        a.AnadirNota(antes);
        a.AnadirNota(despues);

        a.CambiarNota(antes, antes.Runs, "2026-10-25T02:30:00.0000000+02:00");
        a.CambiarNota(despues, despues.Runs, "2026-10-25T02:10:00.0000000+01:00");

        Assert.AreSame(despues, a.Notas[0]);
    }

    [TestMethod]
    public void test_un_salto_partido_entre_fragmentos_no_dobla_la_linea()
    {
        var runs = Modelo.LimpiarRuns(
            [Modelo.CrearFragmento("a\r"), Modelo.CrearFragmento("\nb")]);

        Assert.AreEqual("a\r\nb", Modelo.TextoDe(runs));
    }

    [TestMethod]
    public void test_un_año_al_principio_no_se_toma_por_numeracion()
    {
        Assert.AreEqual("• 2026. Resumen\r• otra",
            Modelo.AlternarVinetas("2026. Resumen\rotra"));

        // Una lista de verdad si se convierte.
        Assert.AreEqual("• uno\r• dos", Modelo.AlternarVinetas("1. uno\r2. dos"));
    }

    [TestMethod]
    public void test_un_guardado_solo_de_espacios_no_cuenta_como_borrado()
    {
        var dentro = new List<Snippet>
        {
            Modelo.CrearSnippet("a", "C"),
            new() { Titulo = "vacio", Categoria = "C", Runs = [Modelo.CrearFragmento("   ")] },
        };

        var partida = Modelo.PartirCarpeta(dentro);
        var fusion = Modelo.FusionarCarpeta(partida, partida.Texto, "C");

        Assert.IsEmpty(fusion.Quitadas, "sin tocar la caja no se quita nada");
    }
}

[TestClass]
public sealed class PruebaCambiarCarpetas : BaseConCarpetaTemporal
{
    Almacen ConCarpetas(params string[] nombres)
    {
        var a = new Almacen(Rutas);
        foreach (var n in nombres) a.AnadirSnippet(Modelo.CrearSnippet("texto de " + n, n));
        return a;
    }

    [TestMethod]
    public void test_intercambiar_dos_nombres()
    {
        var a = ConCarpetas("A", "B");

        var fallidos = a.CambiarCarpetas([], [("A", "B"), ("B", "A")]);

        Assert.IsEmpty(fallidos);
        Assert.AreEqual("B", a.Snippets.Single(s => Modelo.TextoDe(s.Runs) == "texto de A").Categoria);
        Assert.AreEqual("A", a.Snippets.Single(s => Modelo.TextoDe(s.Runs) == "texto de B").Categoria);
    }

    [TestMethod]
    public void test_renombrar_al_nombre_de_una_que_se_quita()
    {
        var a = ConCarpetas("A", "B");

        var fallidos = a.CambiarCarpetas(["B"], [("A", "B")]);

        Assert.IsEmpty(fallidos);
        CollectionAssert.AreEqual(new[] { "B" }, a.Carpetas.ToArray());
        Assert.HasCount(1, a.Snippets, "lo de la B quitada se fue con ella");
    }

    [TestMethod]
    public void test_un_nombre_que_ya_tiene_otra_se_rechaza_y_no_se_pierde_nada()
    {
        var a = ConCarpetas("A", "B");

        var fallidos = a.CambiarCarpetas([], [("A", "B")]);

        CollectionAssert.AreEqual(new[] { "B" }, fallidos.ToArray());
        CollectionAssert.AreEquivalent(new[] { "A", "B" }, a.Carpetas.ToArray());
        Assert.HasCount(2, a.Snippets);
    }

    [TestMethod]
    public void test_los_cambios_llegan_al_archivo()
    {
        var a = ConCarpetas("A");
        a.CambiarCarpetas([], [("A", "Nueva")]);

        var b = new Almacen(Rutas);
        CollectionAssert.AreEqual(new[] { "Nueva" }, b.Carpetas.ToArray());
    }
}
