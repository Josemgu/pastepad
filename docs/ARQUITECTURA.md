# Cómo funciona pastepad por dentro

Este documento explica las piezas del programa, cómo se hablan y qué pasa,
paso a paso, en cada cosa que hace el usuario. Es para quien vaya a tocar
el código. Las decisiones medidas —por qué el atajo va sobre una ventana
solo-mensajes, por qué el panel se compone fuera de pantalla— están en
`CLAUDE.md`, y no se repiten aquí: aquí está el mapa.

Estado: versión 4.18.0. Si cambias algo que este documento describe,
cámbialo también aquí en el mismo commit.

## Las tres capas

```mermaid
flowchart TB
    subgraph Windows
        W1[Atajo global<br/>WM_HOTKEY]
        W2[Portapapeles<br/>WM_CLIPBOARDUPDATE]
        W3[Apagado / actualización<br/>WM_QUERYENDSESSION]
        W4[Icono de la bandeja]
    end

    subgraph App["Pastepad.App · WinUI 3, solo Windows"]
        B[Sistema/Buzon<br/>ventana solo-mensajes]
        C[Sistema/Cierre<br/>ventana de nivel superior]
        A[App<br/>coordina todo]
        P[Panel<br/>la ventana que se ve]
        D[Capa + Dialogos<br/>pantallas del panel]
        S[Sistema/*<br/>Portapapeles, Foco, Conversion...]
    end

    subgraph Nucleo["Pastepad.Nucleo · .NET puro, con pruebas"]
        AL[Almacen<br/>lo único que toca el disco]
        R[ReglasPanel<br/>qué se ve, grupos, selección]
        M[Modelo, Busqueda, Imagenes,<br/>Tipos, Textos, Versiones...]
    end

    W1 --> B
    W2 --> B
    W4 --> B
    W3 --> C
    B --> A
    C --> A
    A --> P
    P --> D
    A --> S
    A --> AL
    P --> AL
    P --> R
    R --> AL
    AL --> M
```

**Pastepad.Nucleo** no sabe nada de ventanas. Guarda y lee los datos,
decide qué se ve en cada pestaña, cómo se agrupan los guardados, qué
tarjeta queda elegida al borrar, cómo se normaliza un texto, cómo se
compara una versión. Todo eso tiene pruebas en `Pastepad.Nucleo.Pruebas`,
que corren en cualquier sistema sin abrir nada.

**Pastepad.App** es todo lo que necesita Windows: las ventanas, el atajo,
el portapapeles, el foco, la bandeja. Aquí no hay pruebas automáticas
—necesitarían una sesión de Windows con escritorio—, y por eso la regla es
que **cualquier decisión que se pueda separar de la pantalla vive en el
núcleo**. El panel se limita a aplicar lo que el núcleo decide.

**La comprobación de lo que no tiene pruebas** la hace la integración
continua: `compilar.yml` publica el programa en un Windows limpio, lo
arranca con `--datos` en una carpeta de pruebas y exige que llegue a la
línea «listo en» del registro sin ningún `FALLO`. `release.yml` hace lo
mismo antes de construir cada instalador.

## Un solo hilo de interfaz

Casi todo corre en el hilo de interfaz de WinUI:

- Los mensajes de las dos ventanas nativas (`Buzon`, `Cierre`) los despacha
  la misma bomba de mensajes de WinUI, en ese hilo.
- El almacén se toca **solo** desde ese hilo. No tiene cerrojos porque no
  los necesita mientras se respete esto.
- Los temporizadores de .NET (`System.Threading.Timer`) saltan en otro
  hilo, así que lo único que hacen es encolar el trabajo en el hilo de
  interfaz con `DispatcherQueue.TryEnqueue`. Los de WinUI
  (`DispatcherQueueTimer`) ya saltan en él.
- Lo pesado y sin estado va fuera con `Task.Run` o con las operaciones
  asíncronas de Windows: decodificar y comprimir una imagen, calcular su
  huella, esperar a que una ventana esté delante, registrar la tarea
  programada.

Si añades algo que toque el almacén desde otro hilo, encólalo. No metas
cerrojos en `Almacen`: cambiarían el modelo de todo el programa.

## El arranque

`Program.Main` → `App.OnLaunched`, en este orden:

1. **Registro.** Se anota el arranque con el entorno y cuánto llevaba
   Windows encendido, en el log de datos y en el de junto al ejecutable.
2. **Instancia única.** `AppInstance.FindOrRegisterForKey` con una clave que
   depende de la carpeta de datos. Si ya hay una copia abierta, se le pide
   que enseñe el panel (`Buzon.PedirQueSeMuestre`) y esta se cierra.
3. **Almacén.** Se leen los cuatro archivos. Si alguno existe y no se puede
   leer, se apunta como ilegible y **no se escribirá encima**.
4. **Guardián de carpeta.** `Paquete.RutaDesviada` escribe una sonda y
   mira dónde acaba. Si Windows está desviando la carpeta (otra aplicación
   empaquetada abrió pastepad), el almacén se **congela**: la sesión no
   escribe nada y el panel se abre explicando por qué.
5. **Panel.** Se construye, se le aplica el tema y se compone una vez
   fuera de pantalla (`Calentar`) para que la primera apertura no salga a
   medio pintar.
6. **Buzón.** Ventana solo-mensajes que registra el atajo global y escucha
   el portapapeles. Si el atajo del usuario está cogido, se cae al de
   fábrica y se avisa por la bandeja.
7. **Bandeja, escucha de cierre y autoarranque.** Se registra cómo
   reabrirnos tras una actualización y se reescribe la entrada de
   arranque con Windows (clave Run y tarea programada).
8. **Temporizadores.** Volcado del historial (parado hasta que haya algo
   que volcar), limpieza de memoria (parado hasta que se esconda el
   panel) y comprobación de versión nueva (a los 45 s y luego cada día).

Termina con la línea «listo en N ms», que es la que busca la prueba de
arranque.

## Copiar algo

```mermaid
sequenceDiagram
    participant W as Windows
    participant B as Buzon
    participant A as App (Portapapeles)
    participant P as Sistema/Portapapeles
    participant C as Conversion
    participant AL as Almacen

    W->>B: WM_CLIPBOARDUPDATE
    B->>A: AlPortapapeles()
    A->>A: misma secuencia que la última? fin
    A->>A: lo puse yo al pegar? / en pausa? fin
    A->>P: Leer()
    P-->>A: Texto / Imagen / Privado / Nada / Ocupado
    alt Texto
        A->>AL: Anotar(entrada)
        AL-->>A: true si no es repetida
        A->>A: ProgramarVolcado()
    else Imagen
        A->>C: DibAPng (fuera del hilo)
        C-->>A: PNG + huella de los píxeles
        A->>AL: GuardarImagen(png, firma)
        A->>A: ProgramarVolcado()
    else Ocupado
        A->>A: reintentar en 250 ms (hasta 3 veces)
    end
    A->>A: RefrescarLista() — solo si el panel se ve
```

Lo que hay que saber de cada paso:

- **Secuencia.** `WM_CLIPBOARDUPDATE` llega varias veces por copia. El
  número de secuencia del portapapeles es lo que distingue una copia de un
  aviso repetido.
- **Privado.** Si quien copia marca el contenido como no guardable
  (gestores de contraseñas, modo incógnito), no se lee nada.
- **Texto.** Se lee como mucho `Config.MaxCaracteres` (200.000), sin
  convertir el resto.
- **Repetidos.** `Almacen.Anotar` mira las cuatro últimas copias **sin
  contar las fijadas**. Las imágenes se comparan por la huella de sus
  píxeles, porque Recortes pone la misma captura dos veces con cabeceras
  distintas.
- **Imágenes.** Se guardan en PNG. Si la conversión falla, se guarda el BMP
  antes que perder la copia. Las conversiones van de una en una
  (`SemaphoreSlim`) para que la segunda tanda de Recortes encuentre ya
  anotada la primera.
- **Ocupado.** Si otro programa tiene el portapapeles abierto, la lectura
  devuelve `Ocupado` y se reintenta: no va a llegar otro aviso para esa
  copia.
- **Recorte.** El historial guarda 80 entradas sin fijar. Al pasarse, las
  más viejas se van y sus imágenes se borran del disco.

## Abrir el panel

`WM_HOTKEY` → `App.AlAtajo`:

1. Se apunta la ventana que tenía el foco: es donde se pegará después.
2. Si el panel ya se ve, se esconde. Si no, `Panel.Asomar`.
3. `Asomar` coloca el panel junto al puntero, vacía el buscador, rehace la
   lista (`Refrescar`), lo enseña y pide el primer plano —primero sin
   engancharse al hilo de nadie, que no se puede quedar esperando—.
4. El foco va a la pizarra si hay un apunte abierto en Notas, al buscador
   si no, y a ninguna parte si hay una pantalla abierta (`Capa`).
5. Se anota cuánto tardó, en tres trozos: la cola del mensaje, asomar y el
   primer fotograma.

Abrirlo desde la bandeja o desde una segunda instancia pasa por el mismo
`Asomar`, pero **no** apunta ventana a la que volver: ahí lo que estaba
delante es la barra de tareas. Pegar desde esa apertura solo copia.

## La lista: qué se ve

`Panel.Refrescar` es corto porque las decisiones están en el núcleo:

```mermaid
flowchart LR
    T[pestaña + buscador] --> QV[ReglasPanel.QueVista]
    QV --> V{Vista}
    V --> CO[ReglasPanel.Contenido<br/>+ carpeta elegida]
    CO --> F[una Fila por elemento]
    F --> G{¿Guardados<br/>sin buscar?}
    G -- sí --> AG[ReglasPanel.Agrupar<br/>cabeceras y plegados]
    G -- no --> L[lista tal cual]
    AG --> IS[Lista.ItemsSource]
    L --> IS
```

- **Las cinco vistas:** Reciente, Guardados, Apuntes, buscar en todo y
  buscar apuntes. Desde Notas solo se buscan apuntes, porque en el
  buscador general todo lo que sale se puede pegar y un apunte no.
- **La carpeta** filtra Guardados sin buscar. Buscando se cruza todo.
- **Los grupos** de Guardados van en orden fijo (marcadores, plantillas,
  correos, prompts, textos). Con un solo grupo no hay cabecera, y uno
  plegado solo enseña su cabecera.
- **La lista se entrega entera** a `ItemsSource` en cada refresco. No es
  una colección observable que se llena tarjeta a tarjeta: así se recoloca
  una vez y no ochenta.
- **El buscador espera** 150 ms desde la última tecla. Enter y la flecha
  abajo fuerzan la búsqueda pendiente antes de actuar.
- **Con el panel escondido no se refresca.** Copiar no reconstruye una lista
  que nadie mira; al abrirlo se rehace igual.

Cada `Fila` es una tarjeta ya resuelta a textos y colores. La miniatura de
una imagen se decodifica al alto en que se ve, y solo cuando la lista pinta
esa tarjeta.

## Usar una tarjeta

`Panel.Usar(fila)` decide según lo que sea:

| Qué es | Qué hace |
|---|---|
| Apunte | Lo abre en la pizarra. Un apunte no se pega nunca. |
| Entrada del historial | La pega, aunque sea una dirección web. |
| Guardado de tipo marcador | Lo abre en el navegador (desde el menú ⋯ también se puede pegar). |
| Guardado con `[[campos]]` | Pregunta los campos y pega el resultado. |
| Cualquier otro guardado | Lo pega con su formato. |

### Pegar

`App.Pegar` / `PegarFragmentos` → `TrasCopiar`:

1. Se pone en el portapapeles: texto plano y RTF para un guardado con
   formato, DIB y PNG para una imagen.
2. Se apunta la secuencia: lo que acabamos de poner no vuelve a entrar en
   el historial.
3. Se esconde el panel **antes** de devolver el foco.
4. `Foco.Devolver` pone delante la ventana de antes. Si no puede, el aviso
   va por la bandeja, porque el panel ya no se ve.
5. Se espera a que esa ventana esté delante de verdad (como mucho 400 ms)
   y se manda Ctrl+V.

## Los apuntes (la pizarra)

El apunte abierto vive dentro del panel, en el hueco de la lista. Esconder
el panel no lo cierra: al volver a llamarlo con el atajo, si se está en
Notas, el cursor vuelve al final de lo escrito.

Cuándo se escribe al disco, y qué se hace:

| Momento | Regla (`ReglasPanel.QueHacerConApunte`) |
|---|---|
| 800 ms después de la última tecla | Guarda si hay cambios. **Nunca borra.** |
| Volver a la lista, cambiar de pestaña, esconder el panel, abrir otro apunte, cerrar pastepad o apagar Windows | Guarda si hay cambios; si se deja sin texto ni nombre, lo borra. |

Si el apunte abierto se borra desde la lista (menú, Supr, selección
múltiple), el siguiente refresco lo suelta (`SoltarPizarraSiYaNoEsta`).

El texto de un apunte se guarda con formato, como un guardado. La hoja es
clara y del color de la nota, así que el negro de fábrica se ve negro.

## Las pantallas (Capa)

Nuevo texto, Editar texto, Apariencia, las carpetas y las confirmaciones
no son ventanas ni cuadros flotantes: son `Capa`, una rejilla del panel
que tapa la lista de borde a borde, bajo la cabecera, y crece y encoge con
él.

- Se usan como un diálogo: `await capa.ShowAsync()` vuelve cuando alguien
  llama a `Hide()`. Cerrar sin aceptar es cancelar.
- Son una pila: una pantalla puede abrir otra encima, y al cerrarla vuelve
  la de debajo tal cual estaba.
- Con una abierta, el panel no se esconde al perder el foco, Escape la
  cierra, Ctrl+1/2/3 no cambian de pestaña, Apariencia no se abre otra vez
  y al reabrir el panel el foco se queda en ella.

El editor de texto de un guardado tiene el color del panel. Como lo
guardado va en negro (para que salga negro en Word y Outlook),
`Formato.Cargar` enseña ese negro con el color del texto del tema y
`Formato.Leer` lo vuelve a guardar como negro.

## Guardar al disco

`Almacen` es lo único que escribe, y todo pasa por `Escribir<T>`:

- Se escribe a un `.tmp` y se mueve encima del archivo: un corte a mitad no
  deja el archivo a medias.
- No se escribe encima de un archivo que no se pudo leer al arrancar.
- Con la sesión congelada no se escribe nada, ni se borran imágenes.

| Archivo | Qué guarda | Cuándo se escribe |
|---|---|---|
| `historial.json` | Lo copiado, con sus fijadas y la huella de cada imagen | 3 s después de una copia (si hay algo pendiente); al momento al fijar, borrar o vaciar; al cerrar |
| `snippets.json` | Carpetas y textos guardados | Al crear, editar, mover o borrar |
| `notas.json` | Los apuntes, lo último tocado primero | Según la tabla de la pizarra |
| `config.json` | Preferencias: tema, acento, atajo, idioma, tamaño... | Al cambiarlas |
| `imagenes/` | Las capturas, en PNG (las viejas, en BMP) | Al copiar una imagen nueva |
| `errores.log` | El registro: arranques, tiempos, fallos | Siempre que haya algo que anotar |

Todo va en `%LOCALAPPDATA%\pastepad`, o en la carpeta de `--datos`. El
programa se instala en `%LOCALAPPDATA%\Programs\pastepad`, aparte, para
que desinstalar no pueda tocar los datos.

**Si una escritura del historial falla**, queda pendiente y se reintenta.
Hasta la 4.17.0 se daba por hecha y esas copias se perdían al cerrar.

## Memoria

- **Al esconder el panel** se sueltan las tarjetas y sus miniaturas.
- **A los 2 minutos sin abrirlo** se vacía el índice del buscador (una
  copia normalizada de cada texto) y se pide al recolector una recogida
  que compacta y devuelve a Windows la memoria libre. Se anota el antes y
  el después.
- No se recorta a la fuerza el conjunto de trabajo: el siguiente atajo
  tendría que recargar el panel desde disco.
- El recolector va sin hilo de fondo (`ConcurrentGarbageCollection` en el
  proyecto).

## Cerrar

Hay tres caminos, y los tres guardan antes:

- **Salir desde la bandeja** → `App.Cerrar`: guarda la pizarra, vuelca el
  historial, suelta los temporizadores, la bandeja y las ventanas nativas.
- **Windows se apaga o un instalador actualiza** → `Cierre` recibe
  `WM_QUERYENDSESSION`, guarda la pizarra y vuelca el historial; con
  `WM_ENDSESSION` termina. Tras una actualización, Windows nos reabre con
  los mismos argumentos.
- **Un fallo sin capturar** → se anota en `errores.log` con su traza.

## Dónde cambiar cada cosa

| Quiero cambiar... | Archivo |
|---|---|
| Qué se ve en una pestaña, el orden, los grupos | `Pastepad.Nucleo/ReglasPanel.cs` (con su prueba) |
| Cuándo una copia cuenta como repetida, el recorte del historial | `Pastepad.Nucleo/Almacen.cs` |
| Cómo se lee o escribe el portapapeles | `Pastepad.App/Sistema/Portapapeles.cs` |
| Qué pasa al copiar | `Pastepad.App/App.Portapapeles.cs` |
| Qué pasa al pegar | `Pastepad.App/App.Pegado.cs` y `Sistema/Foco.cs` |
| La lista, las tarjetas, el menú ⋯ | `Panel.Lista.cs`, `Fila.cs`, `Panel.xaml` |
| Las acciones junto al título, la selección múltiple | `Panel.Acciones.cs` |
| Los apuntes | `Panel.Pizarra.cs` |
| Las teclas | `Panel.Teclado.cs` |
| Una pantalla (Nuevo texto, Apariencia...) | `Dialogos.*.cs` |
| Colores y medidas | `Estilo.cs` y `App.xaml` |
| Un texto de la interfaz | `Pastepad.Nucleo/Textos.cs` (en los cuatro idiomas) |

## Comprobar un cambio

1. Pruebas del núcleo: `dotnet test csharp/Pastepad.Nucleo.Pruebas`.
   Corren también en Linux.
2. Subir a `main` lanza `compilar.yml`: compila en Windows, publica,
   arranca el programa y deja la carpeta publicada como artefacto.
3. Para probar con instalador sin publicar nada: lanzar a mano el flujo
   «Build and release» con una versión. Deja el instalador como artefacto.
4. Publicar es crear la etiqueta `vX.Y.Z` (desde GitHub: Releases → Draft a
   new release). El instalador se adjunta solo a los pocos minutos.

`docs/ESPECIFICACION-UI.md` y las maquetas de `docs/mockups` describen el
diseño anterior a la 4.17.0. El aspecto actual (estilo Win+V, plano) está
en el código y en el `CHANGELOG`.
