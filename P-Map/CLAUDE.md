# Proyecto: generador procedural de mapas (Unity)

Responde en español y de forma breve. El usuario no es experto: explica los pasos de Unity de forma sencilla.

## Qué es
Mapa generado al azar al iniciar cada partida, encajando salas y pasillos prefabricados (módulos) sobre una rejilla, con reglas configurables. Juego en primera persona, cooperativo online estilo R.E.P.O. (un jugador hace de host y los amigos se unen). El online lo hace el socio en otro proyecto; se unificará más adelante.

Fase actual: creación de mapas + gameplay básico + primeras mecánicas. Instalar un first person controller (p. ej. Starter Assets – First Person) para moverse por el mapa.

## Decisiones tomadas
- Módulos prefabricados con conectores (un módulo 1×1 equivale a un bloque).
- Rejilla: celdas de 4 × 4 m, 4 m de altura por piso. La celda no tiene paredes; solo mide y detecta solapes (HashSet<Vector3Int>, sin física).
- Salas de cualquier tamaño en múltiplos de 4 m (también en L).
- Pivote del módulo: centro de la celda origen, a nivel de suelo (Y = 0 = cara superior del suelo).
- Paredes con grosor (20-25 cm), por dentro del borde del módulo, con BoxCollider. Cada módulo es dueño de sus paredes.
- Puertas: hueco de 2 m de ancho centrado en el borde de una celda. El módulo trae solo el hueco; el generador pone marco/puerta en cada conexión y un tapón en los huecos sin usar.
- Pasillos estrechos centrados en la celda. Escaleras: módulo 1×2 (o 1×3) que ocupa dos pisos. Giros solo de 90°.
- 2-3 pisos: escaleras (ida y vuelta) y agujeros (solo bajada; grafo dirigido + validación BFS de alcanzabilidad). Generación piso a piso.
- Generación en tiempo de ejecución, por fases: layout (datos) → validación → poblado (PlacementSlots: spawn, salidas, loot...) → instanciado + NavMesh → inicio.
- Determinismo obligatorio (para el online): el host envía semilla + versión; generador aleatorio propio (PCG/xorshift), nunca UnityEngine.Random; lógica con enteros; nunca iterar Dictionary/HashSet para decidir; ids de módulo estables. Objetos dinámicos (loot, puertas, enemigos) los crea el host por red.
- Culling (más adelante): mostrar módulos a menos de D metros recorriendo puertas + niebla lineal que termina en D. El occlusion culling horneado de Unity no sirve (mapa en runtime). Toda abertura por la que se vea otra sala debe ser un conector; renderers de cada sala bajo su root.
- Modelado: ProBuilder para grey-box; después kit de piezas en Blender (snapping 1 m, FBX con Apply Transform), salas montadas en Unity.
- Versión de Unity: 6000.3.10f1 (Unity 6.3). Proyecto en `Procedural Maps/P-Map`.

## Código existente: paquete `Packages/com.procgen.dungeon` (asmdefs ProcGen.Runtime / ProcGen.Editor)
- Runtime:
  - `ProcGrid` (constantes y utilidades de rejilla), `Connector` (tipos Normal, Large, DropDown, DropLanding, Ladder; tags permitidos/obligatorios), `PlacementSlot`, `Module` (celdas ocupadas, gizmos), `ModuleDefinition` (ScriptableObject con reglas: id, tags, peso, maxCount, minDistanceSameType, forbiddenNeighborTags, allowedFloors).
  - `PcgRandom`: PCG32, el único RNG de la generación. `PcgRandom.Mix(seed, n)` da semillas derivadas.
  - `ModuleSet`: catálogo (startModule + modules, doorPrefab, plugPrefab, `version`). `GetAll()` da una lista estable con el inicial en el índice 0.
  - `LayoutGenerator.Generate(set, settings, seed)` → `Layout` (solo datos: módulos, links, plugs; `ComputeHash` para comparar host y clientes). Pasos: crece desde el inicial eligiendo huecos abiertos al azar → reglas (tags, forbidden, minDistance por saltos de grafo, maxCount, pisos) → `connectLoops` une huecos enfrentados → `pruneDeadEndCorridors` → huecos sin usar = tapón. Si sale por debajo de `minModules`, reintenta con semilla derivada (`attempt`).
    - Varios pisos: se crece solo hacia abajo por los agujeros (nunca desde un DropLanding). Los links DropDown→DropLanding son `oneWay` (A = lado del DropDown). `Validate()` marca `layout.valid` si todo es alcanzable desde el inicio y, con `requireReturnPath`, si desde todo se puede volver. Los inválidos se reintentan. Hay una sobrecarga `Generate(shapes, settings, seed, version)` para tests sin prefabs.
  - `Populator.Plan(layout, shapes, PopulationSettings)` → `PopulationPlan` (solo datos, determinista):
    - spawns = slots Spawn del módulo 0;
    - salidas = salas más lejanas (slot Escape, o pivote si no tienen);
    - loot = slots Loot al azar (máximo N por módulo);
    - enemigos = slots Enemy a ≥ `minEnemyDistance` saltos (si no hay, pivote de salas lejanas).
    - Los objetos dinámicos los creará el host (online). `SlotRef.slot = -1` es el pivote del módulo.
  - `MapBuilder` (MonoBehaviour): `Generate(seed)` instancia los módulos bajo el hijo `Map`, pone un marco de puerta en cada link y un tapón en cada plug (`verticalPlugPrefab` para los verticales), hornea el NavMesh (`NavMeshSurface`, colliders), calcula el plan de poblado y coloca al `player` en el spawn. Expone el evento `Generated`, `GetSpawnPoint(i)`, `SlotTransform(SlotRef)`, `ModuleIndexAt(worldPos)` y gizmos del plan.
  - `MapCulling` (en el GameObject del MapBuilder): cada 0,15 s calcula la distancia recorriendo puertas (Dijkstra) desde la cámara y apaga renderers y luces de los módulos a más de `viewDistance` (32 m). Los colliders y el NavMesh no se tocan. Pone niebla lineal oscura que termina en esa distancia y la cámara en color sólido. Recoge los renderers de cada módulo un frame después de `Generated`, así incluye antorchas y puertas.
  - `SlotType.Torch` añadido (siempre al final del enum).
- Editor:
  - Inspector de `Module`: botones Bake cells y Validate. Avisa también de los slots Torch que no miran en horizontal.
  - Inspector de `MapBuilder`: botones Generar, Semilla nueva y Borrar, y un resumen (validez, pisos, bajadas, plan de poblado; en rojo si no es válido).
  - Menú Tools → ProcGen → Validar todos los módulos: revisa también cada ModuleSet (inicial con Spawn, puerta y tapón).
  - Desde línea de comandos: `-batchmode -nographics -quit -executeMethod ProcGen.EditorTools.ModuleTools.ValidateAll`.
  - El generador avisa si el módulo inicial no tiene conectores o se sale de los pisos.
  - Bake: las losas finas (suelo de -0,2 a 0 y techo de 3,6 a 3,8) cuentan para el piso según su cara superior. El techo debe terminar como mucho en ~3,85.

## Contenido del juego (`Assets/`)
- **LOS MÓDULOS LOS HACE EL USUARIO** (desde el 2026-12-01). No crear ni modificar módulos, definiciones, ModuleSet ni sus materiales. Ya ha editado `Room_Start` (textura de piedra) y `Room_Long`.
- `Assets/Game/Scripts`: `FirstPersonController` (propio, con Input System: WASD, Shift, Espacio, ratón, Esc) y `MapDebugHud` (F5 mapa nuevo, F6 repetir la semilla, F1 ocultar; muestra antorchas encendidas y módulos visibles).
- `Assets/Game/Scripts/Torches`: sistema de antorchas.
  - `WallTorch`: antorcha de pared.
    - Estado `IsLit`, `Id` estable y lista estática `All`.
    - `SetLit(lit, instant)` activa o desactiva el objeto `flame`.
    - Para el online: `IgniteRequest` (por defecto enciende en local; en online debe pedirlo al host) y el evento `LitChanged`.
  - `HandTorch`: hija de la cámara. Con el clic izquierdo mantenido se alza. Enciende las antorchas cuyo fuego esté a ≤ 0,5 m durante 0,3 s, sin pared entre los dos fuegos (Linecast). Se retira si va a atravesar una pared (SphereCast desde la cámara). `Ignite` es estático y testeable.
  - `TorchFlame`: crece al encenderse y parpadea (luz y malla, solo visual).
  - `TorchPlacer` (en el MapBuilder): al generarse el mapa coloca antorchas de forma determinista con `Mix(seed, 2000 + attempt)`.
    - Es `[ExecuteAlways]`, así que también funciona con el botón Generar fuera de Play.
    - `Place` borra antes las anteriores, así que se puede llamar varias veces sin duplicar.
    - `minSpacing`: 2,5 m entre antorchas del mismo módulo.
    - Si el módulo tiene slots `Torch`, los usa todos (forward del slot = hacia fuera de la pared).
    - Si no, busca paredes con rayos desde el centro de cada celda hacia los bordes sin vecino ni puerta, a `mountHeight` 1,6 m.
    - Cantidad: salas `torchesPerRoomCell` 0,5 (mín. 1, máx. 4); pasillos con un 30 % de probabilidad.
    - Las de la sala inicial empiezan encendidas.
  - Prefabs `Prefabs/Parts/PG_WallTorch` (pivote en la superficie de la pared, +Z hacia fuera) y `PG_HandTorch`, creados por `Editor/TorchSetup.cs`:
    - piezas de primitivas sin collider y sin proyectar sombra; material `M_Flame` sin iluminación;
    - `M_TorchWood` y `M_TorchMetal` con una emisión muy tenue, para que las antorchas apagadas se vean con luz ambiente negra.
    - OJO, URP: un material emisivo creado por script necesita `globalIlluminationFlags = RealtimeEmissive`. Si no, URP quita `_EMISSION` al importarlo. Además, guárdalo con `AssetDatabase.SaveAssetIfDirty`.
  - `TorchOnlyLighting` (en el MapBuilder; solo actúa en Play): la única luz son las antorchas.
    - Quita del mapa instanciado las luces de los módulos (primero `UniversalAdditionalLightData` y después `Light`, con DestroyImmediate; los prefabs del usuario no se tocan).
    - Apaga las demás luces de la escena (la direccional).
    - Ambiente negro y reflejos del cielo a 0.
    - Fuera de Play la escena sigue iluminada para poder editar.
  - Las luces de las antorchas tienen sombras suaves para que no atraviesen paredes: tier Low (256) en las de pared y Medium (512) en la de mano.
    - Atlas de sombras de luces adicionales en `PC_RPAsset` subido a 4096 (`TorchSetup.ConfigureShadowAtlas`).
    - Coste: cada antorcha encendida y visible renderiza 6 caras de sombra; el culling apaga las lejanas.
    - Intensidad y alcance: pared 3 / 9 m; mano 2,4 / 9 m.
- `Assets/Game/Editor/ProjectSetup.cs`: setup de proyecto y escena.
  - Los módulos grey-box solo se crean si NO existe `MS_Greybox.asset`. Si existe, no toca módulos, definiciones, set, materiales ni textura.
  - La escena se prepara sin borrar nada: reutiliza MapBuilder y Player y añade lo que falte (TorchPlacer, MapCulling, HandTorch).
  - Menú Tools → ProcGen:
    - 1: preparar;
    - 2: test de 300 semillas (determinismo, solapes, conectores, alcanzabilidad);
    - 3: capturas en `P-Map/Screenshots`, incluidas antorchas encendidas y apagadas.
  - Desde línea de comandos:
    - `-executeMethod ProjectSetup.BatchSetupAndTest [-rebuildParts]` (con `-nographics`). Ejecuta el test de semillas, `MultiFloorTest` (formas sintéticas de 2 pisos con escalera y agujero), el test de escena y `TorchSetup.TestInScene` (antorchas deterministas, encendido por cercanía y culling).
    - `ProjectSetup.BatchCapture -shotDir <dir> -seed <n>` (sin `-nographics`).
- `Assets/ProcGen/`: materiales, `Prefabs/Modules` (Room_Start 2×2 con 4 spawns, Room_Small 1×1 (rara), Room_Large 2×2, Room_Hall 3×3, Room_Wide 3×2, Room_L, Room_Long 1×3, Corridor_Straight / Corner / T / Cross), `Prefabs/Parts` (PG_DoorFrame, PG_Plug), `Definitions` (MD_*), `MS_Greybox.asset`.
  - Reglas actuales: las salas tienen `forbiddenNeighborTags = Room`, así que solo se unen mediante pasillos. Las salas grandes llevan minDistance 3-4.
  - Sensación de agobio (2026-12-01): se bajó el peso de la sala 1×1, se añadieron Hall y Wide y se subió la luz (ambiente 0,58; luz de sala 3,5). El FOV es de 75° vertical (≈106° horizontal) y no era la causa.
- ProBuilder 6.0.9: todas las piezas grey-box son `ProBuilderMesh` (cajas con los vértices en el espacio del módulo y BoxCollider), así que se pueden editar con ProBuilder.
  - Textura `Textures/T_Grid1m.png` (1 tile = 1 m; líneas cada 25 cm, 50 cm y 1 m). Las UV de ProBuilder dan 1 UV = 1 m, así que la rejilla marca metros reales.
  - `M_Grid` es el material por defecto de las piezas nuevas de ProBuilder (preferencia `mesh.userMaterial`, puesta por reflexión en ProjectSetup).
  - Pendiente antes de una build: comprobar que los prefabs con ProBuilderMesh se ven en la build. Si no, exportar las mallas como assets o desactivar "Strip ProBuilder scripts".
  - Medidas grey-box: altura libre 3,6 m, paredes de 0,2, hueco de puerta 2 × 2,5 m, pasillo de 2 m de ancho libre.
- Escena de prueba: `Assets/Scenes/Tests Procedural Maps.unity` (la primera en Build Settings), con MapBuilder (+ MapDebugHud, TorchPlacer, MapCulling, TorchOnlyLighting) y Player (+ CameraPivot/HandTorch). En Play solo hay luz de antorchas.
- Resultados del test (2026-12-01):
  - 300 semillas sin fallos; entre 15 y 34 módulos, 22 de media.
  - Pisos sintéticos: 300/300 válidas, 228 con piso 1.
  - Antorchas: 23 en la semilla 4242. Se prueban además el encendido a través de pared (no debe encender), los duplicados al recolocar, la separación mínima y la colocación por evento.
  - Validación de los módulos del usuario: 0 errores, 0 avisos.
  - Culling: 22/24 módulos visibles desde el spawn.

## Compilar y probar sin abrir el editor (Unity cerrado)
`"C:\Program Files\Unity\Hub\Editor\6000.3.10f1\Editor\Unity.exe" -batchmode -quit -nographics -projectPath <P-Map> -logFile <log>` y buscar `error CS` en el log. Con `-executeMethod` no hace falta `-quit`, porque el método llama a `EditorApplication.Exit`.

## Online
La información sobre cómo será el online está en el chat "Sistema online base-main" del usuario. Hay que consultarla si hay dudas sobre la red, el host, el envío de la semilla, etc.

## Próximos pasos
1. ~~Confirmar versión de Unity.~~ Hecho: 6000.3.10f1.
2. ~~Crear módulos grey-box validados.~~ Hecho (9, generados por código; sustituibles por ProBuilder/Blender).
3. ~~First person controller.~~ Hecho: controlador propio (Starter Assets no hace falta).
4. ~~Generador de layout con botón Generate y semilla.~~ Hecho, determinista y con test.
5. ~~Puertas y tapones automáticos.~~ Hecho (marco fijo; la puerta física con red, más adelante).
6. ~~Varios pisos (código)~~: hecho, con sentido único, validación dirigida y `verticalPlugPrefab`. Faltan los módulos de escalera y agujero (los hace el usuario) y poner `floors` = 2-3 en el MapBuilder.
7. Poblado: el plan de datos está hecho. Falta crear los objetos (loot, salida, enemigos) desde el host.
8. Gameplay básico y primeras mecánicas: primera mecánica hecha, las antorchas. Falta su estado en red (`IgniteRequest`) y ajustar el contacto y el radio jugando.
9. ~~Culling + niebla.~~ Hecho (`MapCulling`).
10. Unificar con el online del socio.
