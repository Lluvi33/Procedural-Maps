# Proyecto: generador procedural de mapas (Unity)

Responde en español y de forma breve. El usuario no es experto: explica los pasos de Unity de forma sencilla.

## Qué es
Mapa generado al azar al iniciar cada partida, encajando salas y pasillos prefabricados (módulos) sobre una rejilla, con reglas configurables. Juego en primera persona, cooperativo online estilo R.E.P.O. (un jugador hace de host y los amigos se unen). El online lo hace el socio en otro proyecto; se unificará más adelante.

Fase actual: creación de mapas + gameplay básico + primeras mecánicas. Instalar un first person controller (p. ej. Starter Assets – First Person) para moverse por el mapa.

## Decisiones tomadas
- Módulos prefabricados con conectores (un módulo 1×1 equivale a un bloque).
- Rejilla (2026-12-14, antes 4 × 4 m y pisos de 4 m): celdas de 0,5 × 0,5 m, 5 m de altura por piso. La celda no tiene paredes; solo mide y detecta solapes (HashSet<Vector3Int>, sin física).
- Módulos rectangulares de medidas en medios metros (5, 6, 8, 12 m...). Se dibujan desde su esquina sur-oeste; el pivote es el centro de la celda 0 (a 0,25 m de la esquina).
- Pivote del módulo: centro de la celda origen, a nivel de suelo (Y = 0 = cara superior del suelo).
- Paredes con grosor (20-25 cm), por dentro del borde del módulo, con BoxCollider. Cada módulo es dueño de sus paredes.
- Conectores en el centro del hueco, en el borde del módulo: siempre cae en una esquina de celda. Su celda dueña es la de dentro a la izquierda del hueco (mirando hacia fuera) y la del vecino es `ProcGrid.Partner(dueña, dir)` = dueña + dir + derecha. Así encajan huecos centrados en lados de 4 y de 5 m.
- Puertas (conector Normal): hueco de 2 × 2,5 m. El módulo trae solo el hueco; el generador pone marco/puerta en cada conexión y un tapón (`plugPrefab`) en los huecos sin usar.
- Uniones de pasillo con pasillo (conector Large): 4 m de ancho, abiertas hasta el techo, sin marco ni puerta; sin usar llevan `largePlugPrefab` (`PG_PlugLarge`, pared de 4 m).
- Pasillos anchos (4 m). Escalera: módulo que ocupa dos pisos. Giros solo de 90°.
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
  - Estilo `Planned` (2026-12-14, por defecto; `GenerationSettings.style`), en `DungeonPlanner.cs`. Queja del usuario con el estilo anterior: "pasillos de lado enganchados a otros pasillos, un montón de dead ends (no me gustan), salas enganchadas a salas sin pasillo, sensación FULL laberinto en vez de mazmorra"; mandó un dibujo: salas en una cuadrícula aproximada, pasillos largos y rectos, bucles, salitas a los lados de los pasillos y salas grandes en los cruces. Reglas de diseño que salen de ahí:
    - Rejilla de nudos común a todos los pisos (separaciones de 18-28 m al azar por columna y fila, × `corridorPercent`; como mucho lo que cubre el pasillo más largo). Cada nudo activo es una sala centrada en él. Los nudos se activan creciendo desde la sala inicial (piso 0) o desde donde llega la escalera, prefiriendo los que tocan a dos salas (forma compacta), los que tendrían pasillo hacia dos lados o más (`LineDirs`) y, en pisos altos, los que tienen sala debajo (salas que se hunden). Después `RepairLeaves` cambia de sitio cada sala que solo podría tener un pasillo.
    - Pasillos de una pieza (`Corridor_Run_*`, tag Run) de puerta a puerta entre salas de la misma fila o columna (pueden cruzar un nudo vacío). Primero un árbol (Kruskal), luego cada sala con una sola salida se une a otra si puede, luego bucles con `loopChance` (0,6). Nunca pasillo con pasillo, nunca sala con sala, nunca pasillo sin salida.
    - Salas de paso (`sideRoomShare` 0,3 de las habitaciones; pequeñas ×3, alguna mediana): en medio de un pasillo (pasillo ≥ 4 m, sala, pasillo ≥ 4 m; se entra por un lado y se sale por el otro), repartidas entre pisos; las que no quepan, en uniones no usadas (más bucles) y, como último recurso, a un lado de un pasillo (salita con una sola puerta), con 2 m libres alrededor. 2026-12-14, tras "mejor pero mucho dead end aún": antes todas eran salitas laterales.
    - Escalera: prefiere salir de una sala que sería un callejón (le da otra salida) y no quitar un pasillo posible.
    - Escalera: de la puerta de una sala al nudo vecino del piso de arriba, directa o con un pasillo de ≥ 4 m; ese tramo queda bloqueado en los dos pisos y no puede partir un piso en dos. Salas que se hunden: un nudo activo en dos pisos seguidos (no la inicial ni los extremos de una escalera).
    - `targetRooms` exacto (con varios pisos, al menos 2 salas de rejilla por piso). Sin piezas Run en el set (`RunPlanned` devuelve -1) usa el estilo `Organic` (el de abajo).
    - Prueba de consola (la de las salas que se hunden, en una carpeta temporal fuera del proyecto, con las piezas nuevas), 300 semillas × (libre, 5, 15, 30, 60 salas) × 1-3 pisos: todo válido y determinista, sin solapes, sin sala-sala, sin pasillo-pasillo, sin pasillos sin salida. 2-9 ms por mapa. Sala que se hunde en el 84 % (2 pisos) y 58 % (3 pisos) de los mapas libres. Salas con una sola puerta: 2 % (1 piso), 9 % (2 pisos), 16 % (3 pisos) en mapas libres; 1-6 % con 30-60 salas; con 5 salas ~50 % (no da para bucles). Antes de las salas de paso, 38-54 %.
  - `LayoutGenerator.Generate(set, settings, seed)` → `Layout` (solo datos: módulos, links, plugs; `ComputeHash` para comparar host y clientes). Estilo `Organic`: crece desde el inicial eligiendo huecos abiertos al azar → reglas (tags, forbidden, minDistance por saltos de grafo, maxCount, pisos) → `connectLoops` une huecos enfrentados → `pruneDeadEndCorridors` → huecos sin usar = tapón. Si sale por debajo de `minModules`, reintenta con semilla derivada (`attempt`).
    - Tamaño por habitaciones (2026-12-03): `targetRooms` > 0 = número exacto de salas (tag `roomTag`), contando la inicial; entonces `targetModules` y `minModules` no se usan. Con 0 (por defecto) funciona como antes.
    - `corridorPercent` multiplica el peso de los pasillos (100 = normal). Con los valores por defecto, las semillas dan los mismos mapas que antes (comprobado en 1500).
    - Online: los ajustes (`targetRooms`, `corridorPercent`...) deben ser iguales en host y clientes. Si cambian por partida, hay que enviarlos junto a la semilla.
    - Reparto entre pisos (2026-12-03), solo con `floors` > 1 y módulos que cambien de piso (`ModuleShape.ChangesFloor`):
      - ningún piso se queda sin habitaciones; con `targetRooms`, cada uno tiene al menos la mitad de las que le tocan (`FloorsOk`, si no se reintenta);
      - cada piso admite como mucho un 25 % más de lo que le toca, así que al llenarse hay que subir;
      - mientras quede un piso vacío, las escaleras pesan ×4 (`SeekFloorBoost`). `corridorPercent` no les afecta.
      - Los módulos más altos que `floors` ni se sortean: los mapas de un piso son los mismos que antes de las escaleras (comprobado en 1000).
    - Varios pisos: se crece solo hacia abajo por los agujeros (nunca desde un DropLanding). Los links DropDown→DropLanding son `oneWay` (A = lado del DropDown). `Validate()` marca `layout.valid` si todo es alcanzable desde el inicio y, con `requireReturnPath`, si desde todo se puede volver. Los inválidos se reintentan. Hay una sobrecarga `Generate(shapes, settings, seed, version)` para tests sin prefabs.
  - `Populator.Plan(layout, shapes, PopulationSettings)` → `PopulationPlan` (solo datos, determinista):
    - spawns = slots Spawn del módulo 0;
    - salidas = salas más lejanas (slot Escape, o pivote si no tienen);
    - loot = slots Loot al azar (máximo N por módulo);
    - enemigos = slots Enemy a ≥ `minEnemyDistance` saltos (si no hay, pivote de salas lejanas).
    - Los objetos dinámicos los creará el host (online). `SlotRef.slot = -1` es el pivote del módulo.
  - `MapBuilder` (MonoBehaviour): `Generate(seed, structureOnly = false)` (con `structureOnly` no lanza `Generated`: sin antorchas, puertas ni barriles) instancia los módulos bajo el hijo `Map`, pone un marco de puerta en cada link y un tapón en cada plug (`verticalPlugPrefab` para los verticales), hornea el NavMesh (`NavMeshSurface`, colliders), calcula el plan de poblado y coloca al `player` en el spawn. Expone el evento `Generated`, `GetSpawnPoint(i)`, `SlotTransform(SlotRef)`, `ModuleIndexAt(worldPos)` y gizmos del plan.
  - `IGeneratedOrder` (2026-12-14): `Generated` avisa en orden fijo, no en el de los componentes de la escena (si no, la misma semilla podría dar cosas distintas en otra escena o equipo): `TorchPlacer` 10, `TorchOnlyLighting` 20, `DoorPlacer` 30, `HangingCagePlacer` 40, `VinePlacer` 50, `PropPlacer` 60; los demás después. Regla: el que va después se aparta de lo ya puesto, nunca al revés. Un colocador nuevo que mire a otros debe implementarlo.
  - Flujos de semilla (`Mix(seed, n + attempt)`): 1000 poblado, 2000 antorchas, 3000 sueltas, 4000 braseros, 5000 puertas, 6000 + 97·entrada objetos, 7000-7200 suelo para líquidos, 8000 suelos frágiles, 8600 jaulas colgadas, 8650 fuentes de agua (bioma), 8700 enredaderas sueltas, 8800 + i forma de cada una, 9000+ contenido de cada objeto, 40000 + 4096·attempt + módulo enredaderas del bioma de cada módulo.
  - `MapBuilder.Built` (2026-12-14): con salas, marcos y tapones montados, antes del NavMesh y de `Generated` (lo usan los suelos frágiles: para todo lo demás son suelo).
  - `MapCulling` (en el GameObject del MapBuilder): cada 0,15 s calcula la distancia recorriendo puertas (Dijkstra) desde la cámara y apaga renderers y luces de los módulos a más de `viewDistance` (32 m). Los colliders y el NavMesh no se tocan. Pone niebla lineal oscura que termina en esa distancia y la cámara en color sólido. Recoge los renderers de cada módulo un frame después de `Generated`, así incluye antorchas y puertas.
  - `SlotType.Torch` añadido (siempre al final del enum).
- Editor:
  - **Generador de mapas** (`MapGeneratorWindow`, menú Tools → ProcGen → Generador de mapas, o el botón del inspector de `MapBuilder`): herramienta para probar la estructura (2026-12-03).
    - Edita directamente los ajustes y la semilla del `MapBuilder` de la escena (no tiene copia propia): lo que se ve es lo que saldrá en Play, si se guarda la escena.
    - Vista previa inmediata del plano, solo con datos (`LayoutPreview.Draw`; las escaleras son los peldaños azules), medidas (`LayoutStats`: también habitaciones por piso y escaleras), «Probar 100 semillas» y «Construir en la escena» (solo estructura y techos ocultos en la vista Scene, opcionales).
  - Inspector de `Module`: botones Bake cells y Validate. Avisa también de los slots Torch que no miran en horizontal.
  - Inspector de `MapBuilder`: botones Generar, Semilla nueva y Borrar, y un resumen (validez, pisos, bajadas, plan de poblado; en rojo si no es válido).
  - Menú Tools → ProcGen → Validar todos los módulos: revisa también cada ModuleSet (inicial con Spawn, puerta y tapón).
  - Desde línea de comandos: `-batchmode -nographics -quit -executeMethod ProcGen.EditorTools.ModuleTools.ValidateAll`.
  - El generador avisa si el módulo inicial no tiene conectores o se sale de los pisos.
  - Bake: las losas finas (suelo de -0,2 a 0 y techo de 3,6 a 3,8 o de 4,6 a 4,8) cuentan para el piso según su cara superior. El techo debe terminar como mucho en ~4,85. Los módulos de `DungeonModulesSetup` ponen sus celdas a mano (no usan Bake).

## Reparto del trabajo (2026-12-04)
- **Usuario (este proyecto):** la mazmorra y todo lo que pasa en ella: el mapa y sus elementos, cómo funciona, y que esté viva e interactiva (fuego, aceite, braseros que caen, puertas, trampas, barriles, luz, mapa del juego).
- **Jordi:** la lógica de gameplay: inventario, estadísticas, poderes y pergaminos, datos, cálculos, guardados y progresión.
- **Monstruos:** dueño por decidir.
- El personaje actual (`Health`, `FirstPersonController`, `HandTorch` con guardar/sacar, `Interactor`, `PhysicsGrabber`) es solo una **base para probar el mapa**: Jordi puede rehacerlo usándolo o no. No hacerlo crecer hasta convertirlo en sistemas de gameplay.
- Frontera entre los dos:
  - Lo que hace un objeto **en el mundo** (arder, derramarse, rodar, explotar) es del mapa. Lo que hace **en la bolsa** (si cabe, cuánto pesa, cuánto vale) es de Jordi.
  - El mapa **avisa** (daño con `DamageInfo`, eventos, interfaces). Las consecuencias en el jugador (vida, estados, Necrosis) son de Jordi.
  - El generador decide **dónde**; Jordi decide **qué**: loot, objeto del encargo, número de dificultad.
  - Poderes de Jordi que afectan al mundo usan la API del mapa: `FireSystem.Burst`, `Hazards.Explosion`, `DungeonMap.RevealAll`...

## Contenido del juego (`Assets/`)
- **LOS MÓDULOS LOS HACE EL USUARIO** (desde el 2026-12-01). No crear ni modificar módulos, definiciones, ModuleSet ni sus materiales salvo que lo pida.
  - 2026-12-14 lo pidió: rehacer la estructura ("ahora parece el laberinto del fauno en vez de una mazmorra hecha para desplazarse por ella"). Se borraron todos los módulos anteriores (también `Room_Start` con su textura de piedra y `Room_Long`, que había editado él) y se crearon los de "Módulos actuales". Los materiales no se tocaron.
- Módulos actuales (2026-12-14, `Assets/Game/Editor/DungeonModulesSetup.cs`; rehechos el mismo día para el estilo Planned). Medidas exteriores ancho × largo × alto (con losas de suelo y techo; paredes de 0,2 por dentro):
  - `Room_Small` 6×6×5 (antes 5: con dos puertas abiertas no quedaba sitio), `Room_Medium` 8×8×5 (también la sala inicial: 4 spawns), `Room_Large` 12×12×5. Altura libre 4,6. Una puerta de 2 m en el centro de cada lado. Loot 1/2/4 en las esquinas. Tags Room, `forbiddenNeighborTags` Room (solo se unen a pasillos o a la escalera). Pesos 0,6 / 1 / 0,8; minDistance 2 / 2 / 4.
  - Pasillos de una pieza `Corridor_Run_2` … `Corridor_Run_40` (4 m de ancho, de 2 a 40 m de largo): puertas Normal en los extremos (sur y norte) y, desde 10 m, puertas laterales cada 6 m centradas (a ≥ 4 m de los extremos) para las salitas. Tags Corridor, Run; peso 1. Altura libre 3,6. Sustituyen a `Corridor_Straight/T/L` (quitados: hacían laberinto).
  - `Corridor_Stairs` (abajo). Al ser pasillos, el generador quita los que no llevan a ningún sitio.
  - Al compilar, si el set aún no tiene `MD_Corridor_Run_10` (antes `MD_Room_Medium`), `DungeonModulesSetup` borra los módulos y definiciones de `Assets/ProcGen` y crea estos (una vez). Menú Tools → ProcGen → 8 para rehacerlos a mano.
  - Pendiente de probar en Unity (se hizo sin abrir el editor, por petición del usuario): que el set se rehaga solo, el aspecto del mapa (que parezca el dibujo), subir y bajar la escalera, braseros, el test de semillas y una partida.
- Salas con agujero de la rejilla de 4 m y sus variantes (Abyss/Half/Bridge): QUITADAS el 2026-12-14. Se borraron `HoleSetup.cs`, `HoleVariantsSetup.cs` y `MultiFloorTest.cs` (están en el historial de git). El código de runtime se queda (`HoleArea`, `VerticalPlug`, `FragileFloor`, `FragileFloorPlacer`, `HolePass`/`FindLanding` del generador, `FragileFloorSetup`).
- Salas cuyo suelo se hunde (2026-12-14, rehechas con la rejilla de 0,5 m en `DungeonModulesSetup`; el usuario: "sí, créalas"):
  - `Room_FragileMedium` 8×8 (zona frágil de 4×4 en el centro, 16 m²) y `Room_FragileLarge` 12×12 (7×7, 49 m²), cada una con su `...Landing` del mismo tamaño y con el techo abierto igual. Puertas en el centro de cada lado, como las demás salas; `forbiddenNeighborTags` Room.
  - `Room_Treasure` 20×20: la del objeto del encargo, una por mapa (ver «Playtest 10»).
  - `HoleArea` en el suelo (y = 0) y, en la de abajo, en el techo (y = 4,6, `ceiling`). `DropDown` a y = 0 con `fragileFloor` y `DropLanding` a y = 5, los dos con `alignLanding`, `requiredTags` cruzados (`FragileMedium` ↔ `FragileMediumLanding`...) y en el centro de la misma celda (lado/2 + 0,25 m desde la esquina): la de abajo sale justo debajo y con el mismo giro.
  - Tags Room, FragileRoom / HoleLanding y el propio. Peso 1 (en `HolePass`, una tirada por piso con otro debajo); minDistance 4 la de arriba y 0 la de abajo. La de abajo nunca sale sola (`LandingOnly`).
  - `Rebuild` las crea; si el set ya estaba rehecho y no existe `MD_Room_FragileMedium`, al compilar se añaden solas (`AddFragileRooms`) sin tocar los demás módulos.
  - Generador: la sala de abajo se une a lo ya puesto por una puerta o con hasta `MaxBridge` 3 pasillos de puente (`FindBridge`). Poda (no cambia ningún mapa, comprobado con las huellas de 1200): en cada pasillo se mira antes lo barato (`AnyExit`: que una salida lleve a un hueco libre o a una celda libre) que si cabe, y `InReach` descarta lo que está más lejos de lo que avanzan los pasillos que quedan (mapa de distancias Manhattan a los huecos libres del piso, rehecho solo al colocar algo). Bajar `MaxBridge` a 2 deja las salas en un 25-35 % de los mapas.
  - Prueba fuera de Unity (consola con `ProcGen.Runtime.dll` y `UnityEngine.CoreModule.dll`, `ModuleDefinition` con `RuntimeHelpers.GetUninitializedObject` y `m_CachedPtr` ≠ 0 para que no cuente como destruido; las mismas medidas que `DungeonModulesSetup` y `StairsSetup`), 300 semillas × (libre / 15 salas) × 1-3 pisos: todo válido y determinista, sin solapes ni vecinos prohibidos, nunca en el piso 0, cada sala de abajo justo debajo y con el mismo giro. Salen en el 66 % de los mapas libres de 2 y 3 pisos, 72 % con 15 salas y 2 pisos, 93 % con 3 pisos (2/3 de 8 m). Tiempo: 27 ms por mapa (libre, 2 pisos; el peor, 146), 48 con 3 pisos y 118 con 15 salas y 3 pisos (el peor, 0,7 s, con reintentos; sin estas salas son 58 ms). Antes de la poda eran 180-410 ms de media y hasta 1,2 s.
  - `WalkCheck`: la zona frágil (cualquier `HoleArea` del suelo) no es pisable aunque esté tapada: al hundirse, los muebles no pueden cerrar el borde entre puertas.
  - F7 (`MapDebugHud.NextFragile`) exige más de 10 m² (antes 20: la de 8 m tiene 16).
- Escalera `Corridor_Stairs` (la crea `DungeonModulesSetup` con `StairsSetup.Build`):
  - 3 × 12 m (2,6 libres), dibujada desde la esquina: entrada llana z 0-2,75 con techo hasta z 3,5 (antes 4,5: al bajar te dabas con la cabeza en el borde y no se podía bajar), 25 peldaños de 20 × 25 cm de z 2,75 a 9 (sube 5 m, 38,7° como antes), salida llana arriba z 9-12. Celdas: piso 0 en z 0-9, piso 1 en z 3,5-12.
  - Se entra por el sur abajo y se sale por el norte un piso más arriba, con conectores Normal (lleva puertas como cualquier pasillo).
  - Tags Corridor y Stairs, peso 0,6, minDistance 6, `forbiddenNeighborTags` Stairs. Materiales de los pasillos y 2 slots Torch.
  - Se pisa una rampa invisible que pasa por el borde de los peldaños (solo visuales). El techo de la entrada acaba en z 3,5, antes del primer metro de peldaños: bajando hay sitio para la cabeza.
  - `StairsSetup.TestInScene`: mapas de 2 y 3 pisos, NavMesh hasta todas las habitaciones, subir y bajar andando y corriendo sin saltitos, y sitio para abrir una puerta en cada extremo.
- `Assets/Game/Scripts`: `FirstPersonController` (propio, con Input System: WASD, Shift, Espacio, ratón, Esc) y `MapDebugHud` (F5 mapa nuevo, F6 repetir la semilla, F1 ocultar; muestra antorchas encendidas y módulos visibles).
- Documento de diseño del juego: "Dungeon Looter.docx" (en Descargas del usuario). Mecánicas del mapa acordadas, por orden:
  1. bases (fuego, coger/lanzar, vida y daño) + antorcha como objeto — HECHO (2026-12-02);
  2. brasero — HECHO;
  3. barril de pólvora — HECHO;
  4. cuerda que se quema → puerta de guillotina (con manivela) — HECHA dentro del sistema de puertas — y jaula suspendida — HECHA (2026-12-14);
  5. placas de presión + conexiones a mecanismos.
  Prioridad del diseño: que fuego, peso, daño y física interactúen entre sí. Todo estado dinámico pasa por un `...Request` (para el online).
- `Assets/Game/Scripts/Fire`: fuego genérico.
  - `Flammable`: algo que arde (antorchas, braseros; después cuerdas y barriles).
    - Campos: `flame` (objeto de la llama, inactivo = apagado), `firePoint`, `startBurning`, `canIgnite` + `igniteTime` (contacto necesario), `spreadsFire` + `spreadRadius`, `burnTime` (<0 = no se consume) y `destroyWhenBurnedOut`.
    - Mientras arde (solo en Play) contagia a lo que tenga a ≤ `spreadRadius` sin pared en medio. El contacto se acumula y se pierde poco a poco.
    - Eventos `Ignited`, `Extinguished`, `BurnedOut` y estático `BurningChanged`. Lista `All` (es `[ExecuteAlways]` solo para registrarse fuera de Play, para los tests).
    - Online: `Flammable.IgniteRequest` (por defecto enciende en local).
    - `lineOfSightIgnore`: jerarquía que no tapa su fuego (el jugador que la lleva).
  - `FireSystem` (estático): `Expose` (contacto por cercanía), `Spread`, `Burst` (encender al momento en un radio: explosiones) y `Clear` (línea de visión ignorando los dos extremos).
- `Assets/Game/Scripts/Combat`: vida y daño ambiental.
  - `Health`: `max`, `Damage(DamageInfo)` (pasa por `Health.DamageRequest` para el online), `ApplyDamage`, `Heal`, `Revive`; eventos `Damaged`, `Died`, `Revived`.
  - `DamageInfo` (cantidad, `DamageType` Generic/Fire/Crush/Explosion/Impact/Fall, punto, fuerza, origen) e `IPushable` (empujar sin Rigidbody: lo implementa `FirstPersonController`).
  - `Hazards` (estático): `Hit`, `Push` y `Explosion` (daño y empuje que bajan con la distancia, solo a lo que se ve desde el centro, prende fuego con `FireSystem.Burst`). Fuego amigo siempre.
- `Assets/Game/Scripts/Doors`: sistema de puertas (2026-12-02).
  - `DoorPlacer` (en el MapBuilder, `[ExecuteAlways]`): al generarse el mapa pone en cada conexión `Normal` una puerta batiente (10 %), una guillotina (4 %) o nada (el usuario pidió menos puertas dos veces: 45/15 % → 20/7 % el 2026-12-04 → 10/4 % el 2026-12-07). `PlannedDoors` da las mismas tiradas sin crear nada (lo usan los que colocan objetos).
    - Flujo `Mix(seed, 5000 + attempt)`; tira siempre un número por conexión, así que una no cambia las demás.
    - Ninguna en las conexiones de la sala inicial (`keepStartRoomOpen`).
    - Si hay un módulo encima de la puerta, en vez de guillotina pone una batiente: la reja subida asomaría en el piso de arriba.
    - Las puertas cuelgan del módulo A (como el marco); `Id` = índice de la conexión.
  - `DoorFitting`: mide el hueco en el mapa montado ANTES de crear la puerta.
    - `WallAbove`: si hay pared encima del hueco y dónde está su centro en Z. Las uniones pasillo-pasillo no tienen pared encima: el final del pasillo es abierto hasta el techo.
    - `CeilingAbove`: altura del techo.
    - `FitBox`: estira una caja de alto.
  - `SwingDoor` (prefab `PG_SwingDoor`): Hinge (Rigidbody cinemático) → Leaf (BoxCollider) + herrajes.
    - F la abre 90° hacia el lado contrario a ti, o la cierra (a motor).
    - Físicas (2026-12-04, petición del usuario: "que se abran con físicas, con un golpe o con un empujón"): `Hit(punto, impulso)` cambia la velocidad angular por el par en la bisagra (ΔL = r × J, inercia m·L²/3, `mass` 35 kg) y la puerta gira libre (`Free`): frena (`damping` 1,6/s + `friction` 40°/s²), rebota en los topes ±90° (`bounce` 0,25) y se para casi en seco si choca con algo.
      - Empujarla andando (`BodyPusher` → `PushBy`): gira para que la hoja vaya a ×1,25 tu velocidad (no te frena) y sigue sola un poco.
      - Objetos que chocan (`SwingDoorContact`, en la bisagra en Awake): su cantidad de movimiento ×1,3. Espada: `Hit`.
      - `IPushable` (explosión): `Hit` en el centro de la hoja con el empuje × `blastScale` 150.
      - Golpear cerca de la bisagra apenas la mueve; en la punta, mucho. F vuelve a ponerla a motor.
    - Se para si la hoja choca con algo fijo o un jugador y aparta los objetos sueltos (`Step` con OverlapBox): todo lo que tiene física (barriles, vasijas, cofres, mesas, braseros...) lo empuja y sigue, nunca se atasca con ello. `SwingDoorContact` solo rebota con lo que viene contra la hoja por sí mismo (su velocidad hacia la hoja ≥ 0,5 m/s), no cuando es la puerta la que llega a algo quieto. Test: cofre y mesa detrás, abriendo con F (llega a 90°) y de un golpe (abre lo mismo que sin nada), y los aparta. No cuenta lo que queda detrás de la hoja según gira (quien la empuja no la frena).
    - `Header`: relleno sobre el marco que solo se activa donde no hay pared encima.
    - Online: `SwingDoor.SetTargetRequest` y `SwingDoor.HitRequest` (estado = ángulo + velocidad angular).
  - `GuillotineDoor` (prefab `PG_Guillotine`): reja (Rigidbody cinemático + BoxCollider de todo el hueco) que empieza subida (`openHeight` 2,35).
    - Dos cuerdas (`Flammable`, prenden en 0,5 s y arden 1,5 s), por la cara interior del poste derecho, una a cada lado. Si se consume cualquiera, la reja cae con aceleración.
    - Al caer aplasta lo que tiene vida (`crushDamage` 70, Crush) y lo empuja. Aparta lo ligero; un objeto suelto de ≥ `jamMass` 15 kg la atasca encima de él.
    - `GuillotineCrank` (dos manivelas en el poste izquierdo, accesibles con la reja bajada): mantener E la sube a 0,3 m/s. Arriba se vuelven a atar las cuerdas.
    - `SetPlaneOffset`: centra todo el mecanismo en la pared de encima.
    - `Housing`: cajón de madera del marco al techo que esconde la reja subida.
    - Online: `DropRequest` / `RaiseRequest`; el host envía `Height` y si cae.
  - Las puertas proyectan sombra: una puerta cerrada corta la luz de las antorchas.
  - Prefabs creados por `Editor/DoorSetup.cs` (`CreateParts`, `SetupScene`, `TestInScene`). Materiales `M_DoorWood`, `M_DoorIron`, `M_Rope`.
  - Tests: colocación determinista en 5 semillas y nunca en la sala inicial; reja dentro del marco.
    - Batiente: abre lejos de ti, cierra, se para con un obstáculo y sigue al quitarlo, una explosión la abre.
    - Guillotina: la antorcha prende la cuerda, cae, aplasta (vida 30/100), la manivela sube 0,3 m en 1 s y la sube del todo, un objeto de 30 kg la atasca a 0,8 m.
  - Pendiente: monstruos y puertas (NavMesh: las puertas se ponen después de hornear), cerraduras (ganzúas del vendedor de equipamiento), estado en red, y probar jugando los tiempos (cuerda, caída, manivela).
- `Assets/Game/Scripts/Hazards`: barril de pólvora (2026-12-02).
  - `PowderBarrel` (prefab `PG_PowderBarrel`, 18 kg: Rigidbody + MeshCollider convexo + `Flammable` + `Health` 20 + `Grabbable`).
    - Se lleva manteniendo F, lento por el peso.
    - Su `Flammable` tiene el `firePoint` en el centro: se prende acercando un fuego a cualquier parte, a ≤ 0,5 m del centro.
    - La mecha es el `burnTime` (2,5 s). Al consumirse llama a `ExplodeRequest` (online).
    - Si su `Health` muere (otra explosión, aplastado por una guillotina, golpes), revienta a los `chainDelay` 0,15 s: reacción en cadena.
    - `Explode`: `Hazards.Explosion` (radio 4,5, daño 90, fuerza 12, prende fuego en 2,5 m), temblor de cámara (`FirstPersonController.Shake`) y `ExplosionFx` (bola + destello, solo visual).
  - `BarrelPlacer` (en el MapBuilder, `[ExecuteAlways]`): 5 en salas al azar + 1 en la sala inicial a ≥ 2,5 m del spawn (`oneInStartRoom`, para probar).
    - Usa slots `Barrel` (`SlotType.Barrel`, añadido al final) si la sala los tiene.
    - Flujo `Mix(seed, 6000 + attempt)`; evita sitios ocupados por cosas del mapa.
  - Interacciones que salen solas:
    - abre puertas batientes y quema las cuerdas de la guillotina;
    - un barril debajo de una guillotina la atasca (≥ 15 kg)… y el aplastamiento lo hace explotar.
  - Prefab creado por `Editor/HazardSetup.cs` (material `M_PowderRed` para las bandas).
  - Test: colocación determinista; la mecha no se prende a 0,9 m y sí a 0,38 m; al explotar daña a 2,5 m (50/100), prende una antorcha, prepara al barril de al lado y no toca al de 9 m.
- `Assets/Game/Scripts/Map/DungeonMap` (en el MapBuilder): mapa de la mazmorra en el juego (2026-12-02).
  - Controles: mantén Tab para verlo; F2 lo descubre todo (pruebas). Muestra la planta en la que estás, con el norte arriba.
  - Se descubre por módulos: el módulo en el que estás (`ModuleIndexAt`) queda visitado. `Visit(m)` y el evento `Discovered` sirven para compartirlo en el online; `RevealAll` valdría para un futuro pergamino de revelación.
  - Dibujo (`Texture2D` por planta, 12 px/m, se rehace solo al descubrir algo):
    - salas = celdas enteras; pasillos = 2 m de ancho (centro + brazos hacia sus salidas);
    - huecos de puerta de 2 m; hacia lo no explorado se ve un trozo abierto;
    - paredes = borde entre módulos distintos o con la nada, salvo en los huecos;
    - huecos pequeños (≤ 2×2 m) totalmente encerrados = roca maciza;
    - escaleras = peldaños que se estrechan hacia arriba (`PaintStairs`), en las dos plantas.
  - Ventana: centrada, el 65 % del alto de la pantalla (`screenFraction`), para que sobre espacio alrededor.
    - Escala fija: caben `metersVisible` = 44 m de alto.
    - En cada eje: si el dibujo cabe, se centra; si no, la vista sigue al jugador (suavizado) sin pasar del borde del dibujo.
    - Al abrirlo empieza ya centrada en el jugador.
  - En pantalla (OnGUI, sobre un pergamino generado):
    - flecha roja del jugador, puntos naranjas de los fuegos encendidos (también antorchas sueltas, no las que se llevan en la mano), puntos rojos de los barriles y una barra en las guillotinas bajadas;
    - solo lo de los módulos descubiertos.
  - `ComposePreview(floor, marker)`: imagen del mapa para capturas (`MapSetup.Capture` → `map_<seed>_dungeonmap_partial/all.png`).
  - `Editor/MapSetup.cs`: lo añade a la escena (lo recrea para coger los valores por defecto) y lo testea.
    - Sin explorar no se ve nada.
    - Tras visitar la sala inicial se ve ella y no una lejana.
    - La puerta se dibuja como hueco y la pared sin puerta como pared.
    - Con F2 (`RevealAll`) se ve todo.
- Mazmorra viva (2026-12-04), en `Assets/Game/Scripts/Fire`:
  - Fuego en superficies: `Flammable.catchRadius` (> 0 = disco en el suelo).
    - `FireSystem.Gap` mide entre bordes en horizontal y la altura entera en vertical: el aceite prende con fuego a ras de suelo (antorcha tirada, brasas, explosión, otro charco, alguien en llamas), no con la antorcha en la mano a 1,3 m.
  - `FirePatch` (prefabs `PG_OilPuddle` y `PG_Embers`): disco que arde.
    - Contagia (spreadRadius 0,6) y quema lo que tiene vida encima: 15 dps de tipo Fire, y lo deja en llamas 3 s.
    - Se consume y desaparece (aceite 9 s, brasas 10 s).
    - `SpawnOnFloor` lo pone en el suelo bajo un punto.
    - Llamitas animadas (`OnFireFx` con `fillArea`) y luz con sombras Low.
  - `TippingBrazier`: el brasero (`PG_Brazier`) ahora es un Rigidbody de 20 kg con el centro de masas alto y Grabbable.
    - Cae con golpes, empujones, puertas o explosiones.
    - Si se inclina más de 55° ardiendo, se apaga, vacía el cuenco (oculta "Coals") y suelta 16 carbones (`Ember`, prefab `PG_Ember`) con `EmberGroup.Scatter`:
      salen del cuenco con la velocidad del cuenco al caer (`GetPointVelocity`) + cono ±40° hacia donde se vuelca a 0,5-2,4 m/s + algo hacia arriba; ignoran las colisiones con el brasero.
    - `Ember`: Rigidbody pequeño (2 formas: redondo que rueda / trozo que da tumbos, `PM_Ember`), brillo por MaterialPropertyBlock (`M_Ember` emisivo), llamita vertical, `Flammable` (prende aceite, barriles...), arde ~10 s ±30 %, se apaga en el último 40 %, se queda negro 4 s y desaparece.
    - `EmberGroup`: una luz (sombras) en el centro de los encendidos, quema a quien pisa uno (10 dps, OnFire 2 s), se destruye sin carbones. Sustituye al disco de brasas (`PG_Embers`, borrado).
    - Test: 16 carbones con `Physics.Simulate` 3 s: se reparten (~0,9 m de media, hasta ~5 m), todos hacia donde cae, en el suelo; queman al que pisa, prenden aceite, se consumen.
    - Online: `SpillRequest`.
  - `OilJar` (`PG_OilJar`, 4 kg, Health 5, Grabbable): se rompe con un choque a ≥ 6 m/s (lanzarla sí, soltarla no), con daño o aplastada, y derrama un charco.
    - Si se rompe por fuego o explosión, el charco sale ardiendo.
    - Online: `BreakRequest`.
  - `OnFire` ("en llamas"): efecto para cualquier objeto, con `OnFire.Apply(go, segundos)`.
    - Muestra llamitas alrededor (prefab `Resources/OnFireFx`) y luz.
    - Contagia desde abajo: prende el aceite que pisa y la mecha de su propio barril.
    - Daña su Health: 6 dps, tipo Fire.
    - El jugador no ve sus propias llamas: ve un borde naranja en la pantalla.
    - Lo ponen los charcos y brasas ardiendo (3 s), las explosiones cercanas (4 s) y el barril con la mecha encendida (visual, sin daño).
    - Eventos `Started` / `Ended` para el gameplay de Jordi; online: `ApplyRequest`.
  - `PropPlacer` (sustituye a `BarrelPlacer`, mismo GUID de script): lista de entradas (prefab, cantidad, una en la sala inicial, tipo de slot, radio libre).
    - Flujo `Mix(seed, 6000 + 97·entrada + attempt)`.
    - Ahora: 5 barriles + 1 y 7 vasijas + 1. `SlotType.OilJar` añadido al final.
  - Tests (`HazardSetup.TestLivingDungeon`), todos sobre un suelo de prueba:
    - la vasija rota deja un charco apagado;
    - el charco no prende con la antorcha en la mano y sí con una antorcha tirada al lado;
    - quema a quien está encima, no al de fuera, y lo deja en llamas;
    - contagia al charco de al lado y prende un barril encima, que se ve en llamas;
    - una explosión convierte una vasija en charco ardiendo;
    - el brasero de pie no vuelca y tumbado deja brasas;
    - alguien en llamas recibe daño y prende el aceite que pisa;
    - una vasija en llamas acaba en un charco ardiendo.
  - Aceite derramado (`OilSpill`, prefab `PG_OilSpill`). Historia: v1-v4 (2026-12-04) eran regueros dibujados (trozos/cintas); el usuario mandó fotos de simulaciones reales de agua sobre suelo irregular (charcos de borde fractal con islas y gotas, lenguas alargadas cuesta abajo con 2,6-5,5 % de pendiente, salpicaduras) y se rehízo como líquido.
    - v5 (2026-12-04): rejilla de 4 cm (`cellSize`) alineada con el mundo; el aceite moja celdas.
      - Avance tipo "invasión": siempre moja la celda del borde que menos cuesta (montículo determinista). Coste = altura del suelo (`FloorSlope.Height`) + lo que cuesta mojar ese punto (`wetting` 7 mm × Perlin a 45/16/7 cm + grano por celda) + manchas difíciles (`drySpots`) − golpe al caer (`impact`, radio `splashRadius` 0,34 m) + resistencia por alejarse (`flowResistance` 0,031 m/m + 0,003 m/m²).
      - La resistencia lineal está justo por encima de la pendiente (3-3,5 %): se alarga cuesta abajo (largo/ancho ~1,5) sin irse en un hilo; sin ella corría en un hilo hasta el borde de la rejilla, con mucha salía redondo. La cuadrática lo frena lejos.
      - `Repels`: manchas que no se mojan (Perlin 30 cm > 0,7 dentro de una máscara a 70 cm) → agujeros dentro del charco.
      - Volumen: `unitVolume` 0,08 l por unidad (vasija 45 ≈ 3,6 l), cada celda gasta `averageDepth` 1,6 mm → ~2,3 m². Rejilla de ±(1,6 + 1,3·√área) m, máx. `maxReach` 4.
      - Regueros largos (`Runners`, tras probarlo el usuario: "que se extienda más con algún reguero más largo, uno o dos casi en la misma dirección"): `runnerShare` 17 % (×0,75-1,25) del aceite se reserva; 1 reguero (40 %) o 2 (60 %, el 2.º a 10-25° del 1.º, 62/38 del aceite). Salen del borde del charco cuesta abajo (±20°), siguen la pendiente con inercia (7°/celda) y serpenteo Perlin ±25°, rodean obstáculos (±25/50/75°), se afinan de 1,4-2,3 a 0,55 celdas de radio y se paran a 4 celdas del final de la rejilla (si no, la recorrían por el borde). Lo que no lleven vuelve al charco. Rejilla +0,8 m para ellos (`maxReach` 4).
      - Salpicaduras (`Splatter`, tras extenderse): 10-24 gotas (1-3 celdas) y regueritos (cápsulas que se afinan) a 4-36 cm más allá del borde, más hacia la velocidad con la que cayó (`Begin(..., inertia)`; la vasija pasa su `linearVelocity`). No saltan paredes (rayo a 5 cm). Van justo detrás de la primera celda en el orden (en Play se ven a la vez que cae).
      - Espesor: distancia al borde (chamfer) → 0,8 mm en el borde a 4 mm dentro (±30 % Perlin). Arde más lo grueso.
      - Celdas: `Free` (suelo a ±6 cm de donde cayó, nada encima: OverlapBox a 2-8 cm; no cuentan jugadores ni objetos sueltos de < 10 kg) se mira la primera vez y se guarda. Si cae encima de algo, empieza en el hueco libre más cercano (`NearestFree`).
      - Malla: celdas mojadas → suavizado 1-2-1 dos veces → marching squares (iso 0,2) → contorno suave; altura = suelo + 2 mm + espesor; normales de la pendiente del espesor (brillo en bordes). UInt32.
      - En Play (vasija): el derrame se calcula entero al momento y se "revela" en orden (frente a 1,5 × lo que falta por segundo, mín. 45 celdas/s: deprisa y frenando); cada celda aparece en 0,35 s.
      - `AddOil(cantidad, dónde)`: la vasija que vierte; el chorro moja donde cae (golpe pequeño) y sigue extendiéndose. `Covers(p)`: dentro de la rejilla (margen 35 cm) → mismo derrame; si no, otro.
    - Fuego por celdas: `IgniteRequest(spill, celda de la rejilla)` → `IgniteCell`. Programa las de alrededor (hasta `fireJump` 22 cm, saltos a gotas ×1,8 más lentos) a `fireRunSpeed` 1,3 m/s con ±25 %; montículo de tiempos.
      - Arde `burnTime` 7 s × (0,45-1 según espesor); se consume (desaparece de la malla al final).
      - Llamas por bloques de 5×5 celdas (esferas con `flameMaterial`, tamaño según lo que arde), luz por bloque de 32 celdas.
      - Fuera: `FireSystem.Expose` desde el centro de cada bloque ardiendo +30 cm (prende el barril de al lado). Daño 15 dps y OnFire a quien tenga aceite ardiendo debajo (±15 cm).
      - Entrante (`Expose`): contacto acumulado del derrame; a `igniteTime` prende la celda más cercana. `Burst`: una celda por bloque al alcance.
    - `FireSystem.Expose` y `Burst` exponen también todos los `OilSpill.All` cuando los objetivos son `Flammable.All`.
    - Derrames del mapa: entrada `OilSpill` del PropPlacer (3 por mapa, `placedAmount` 38-62), hechos al momento con la semilla (`IPlacedProp.OnPlaced`), deterministas. Si caen junto al punto bajo, usan la inclinación general.
    - Vasija rota: `OilJar.SpillAt`. La semilla sale de la posición. Online: el derrame se genera igual en todos con la misma semilla.
    - Consultas para tests: `CellCount`, `CellPosition/Burning/Burnt/Depth/Index(k)`, `WetArea`, `EdgeCellCount`, `HoleCells`, `DropletCells`, `BlockInfo`.
    - Ojo: los valores por defecto viven en el prefab; al cambiarlos en el código hay que usar `-rebuildParts`.
  - `FloorSlope` (estático): suelo invisible para los líquidos (`Height(p, low, tiltDir)`; `Downhill` = menos su gradiente).
    - Cada módulo tiene un punto bajo; por defecto, un sitio al azar con la semilla.
    - `PropPlacer.Entry.attractsOil` (barriles 0,25): a veces el barril es el punto bajo de su sala y el aceite le llega.
    - Cono hacia el punto bajo (`pull` 0,035, redondeado en 0,6 m); sin punto bajo, plano inclinado (`tilt` 0,03, dirección `Mix(seed, 7200 + módulo)`). El derrame fija punto bajo e inclinación al caer (sin saltos entre módulos).
    - Encima: `bumps` 0,03 a 2,6 m, `fineBumps` 0,008 a 0,8 m y `roughness` 4 mm a 22 cm + 2,4 mm a 9 cm. `TestLowPoint` / `TestTilt` para los tests. Lo configura `PropPlacer.Place`.
  - Vasija que vierte (`OilJar`, 2026-12-04): lleva `Oil` (= `spillLength` 100; 45 hasta el 2026-12-16, "aumenta x2 al menos el área del aceite de las vasijas y que esté más tiempo sacando aceite"). Inclinada ≥ `pourAngle` 55° vierte por la boca (`mouth`) a 2,5-8/s (antes 3-14) según lo boca abajo que esté (`Pour(dt)`, en Update): tumbada ~25 s, boca abajo ~13 s. Charco medido en el mapa (semilla 4242, 16 sitios): 45 → 2,4 m², 100 → 5,2 m². La rejilla se hace para `OilSpill.minGridAmount` 100 como mínimo (antes 45 fijo).
    - Ojo en los tests: lejos del mapa (x ≈ 3000) hay puntos donde el aceite se queda encerrado con cualquier cantidad (~0,5 m²; el Perlin pierde precisión); en el mapa no pasa.
    - Echa chorritos de ~2 con `AddOil(cantidad, boca)` al mismo derrame mientras la boca siga dentro de su rejilla; si no, otro. Al romperse derrama lo que le quede. Online: `PourRequest`.
  - `BodyPusher` (Interaction, en el jugador junto al CharacterController; lo añade `TorchSetup.SetupScene`): al chocar andando empuja lo que tiene física (`OnControllerColliderHit`), hasta 320 N, a 0,8 m de los pies, así que lo alto se vuelca. Lo agarrado no.
  - PropPlacer: `inCorridors` (salas y pasillos; desde el 2026-12-14 solo vale para los derrames, ver «Colocación con sentido»). `SlotType.OilSpill` añadido al final.
  - Tests del aceite (`TestLivingDungeon` y `TestInScene`):
    - vasija rota: ≥ 300 celdas, llega a ≥ 1,2 m, su centro se desplaza hacia el punto bajo, algo cuesta arriba, borde ≥ 1,4× el de un círculo, con gotas, por el suelo;
    - forma (suelo aparte en x 1100, 3 % hacia +z): 6 vertidos alargados cuesta abajo, también algo cuesta arriba, borde irregular, con islas y gotas;
    - vasija de pie no vierte, tumbada sí y por la boca, y movida el chorro moja donde cae;
    - empujón (`BodyPusher.PushBody` + `Physics.Simulate` con `SimulationMode.Script`, se restaura): vuelca una vasija y luego vierte;
    - no prende con la antorcha en la mano y sí con una tirada;
    - el fuego cubre ≥ 90 % del aceite (las gotas lejanas pueden quedarse), y tarda ≥ 1 s;
    - aceite hacia un barril (punto bajo) llega a él y le prende la mecha;
    - no atraviesa una pared (y llega a ella);
    - el mismo derrame sale igual;
    - los derrames del mapa tienen ≥ 200 celdas y son deterministas;
    - nada cierra el paso (ver «Paso libre» en Cofres y mesas).
  - Ideas siguientes: el aceite resbala (tocaría el controlador del jugador: hablarlo con Jordi), puertas y cajas de madera que arden, humo.
- Colocación con sentido (2026-12-14, petición: "los objetos solo en las habitaciones, nunca en pasillos, arrimados a las paredes, nunca en medio; los braseros sí hacia el centro, y en un pasillo pegados a la pared"):
  - `PropPlacer.solidsOnlyInRooms` y `solidsAgainstWalls` (los dos activados): todo lo que tiene collider sólido va solo en salas y pegado a una pared (aunque su entrada diga `inCorridors`); si no cabe, no se pone. Los derrames de aceite siguen saliendo en cualquier sitio. La separación con la pared es `wallGap` o, si es 0, la de su tamaño.
  - `WallSpots` (Hazards): busca sitios junto a una pared con un rayo desde una celda al azar. Solo cuenta la estructura del mapa: ni objetos con Rigidbody (tampoco hojas de puerta) ni jugadores. `IsMapFire` = antorchas de pared (aun apagadas) y lo que arda en el mapa; las de los jugadores no.
  - `TorchPlacer`: braseros de sala en la parte central (`brazierCenterShare` 0,5) y `corridorBraziers` (1) contra la pared; si no cabe en un módulo prueba en otro. Antorchas sueltas tumbadas junto a la pared.
  - Lo alto (jaula de suelo) no tapa una antorcha de pared ni la cornamusa de una jaula colgada (`PropPlacer.CoversWall`).
- Jaulas (2026-12-14, petición). Prefabs, materiales y escena en `Editor/CageVineSetup.cs`:
  - De suelo: `PG_Cage` (2 × 1,4 × 2 m de alto, 180 kg: no se agarra; antes 1,4 × 1 × 1,6 y 120 kg), entrada "Cage" del PropPlacer, 0-1 por sala.
  - Colgada: `HangingCage` (`PG_HangingCage`, 1,4 × 1,1 × 1,65 m, 220 kg; antes 1 × 0,8 × 1,5 y 150 kg), 3 por mapa en salas que no son la inicial (`HangingCagePlacer`). Más alta no cabe: `ropeToCeiling` 0,65 (antes 0,7) y 2,2 m libres debajo en salas de 4,6, y la cuerda diagonal tiene que pasar por encima de su esquina (`wallMargin` 1,5). Cuerda en diagonal de la polea del techo a la cornamusa de la pared (1,7 m de alto); prueba todas las paredes desde las que no roza la jaula, de la más cercana a la más lejana, hasta una sin puerta ni fuego al lado y con la cuerda libre. Se pasa por debajo (2,4 m libres) y no cuelga delante de una puerta (al caer cerraría el paso).
    - Salas cuyo suelo se hunde: aparte de las 3, con `fragileRoomChance` 0,9 (antes 0,6; 2026-12-16, "que las que cuelgan tengan mayor probabilidad de estar en una sala con suelo rompible") (una tirada por sala, en orden de módulo, mismo flujo 8600) una jaula entera encima de la zona frágil (10 cm de margen) y sin brasero ni fuego del mapa debajo (a < media jaula + 0,5 m); al caer puede hundir el suelo. Las demás salas frágiles y las salas de abajo no llevan.
  - La cuerda es un `Flammable` (prende en 0,5 s, arde 2,5 s). Al consumirse cae con física: aplasta (Crush, 90 como mucho) y empuja una vez a cada cosa, y rompe un `FragileFloor` si choca a ≥ 3 m/s. Nunca empieza ardiendo: la cornamusa queda a ≥ 1,4 m de cualquier fuego del mapa. Online: `HangingCage.DropRequest`.
- Enredaderas (2026-12-14, petición): `Vine` (Fire), 10 sueltas por mapa en salas y pasillos (`VinePlacer`), trepando o colgando (30 %), solo en trozos de pared enteros y lejos de antorchas, braseros y cornamusas. Malla marrón sin collider.
  - Bioma (2026-12-16, petición: "más enredaderas y que en algunas habitaciones cubran todo, estilo bioma; una sala con una fuente de agua saliendo de la pared con mucha enredadera y en las adyacentes que vaya disminuyendo"): `VinePlacer` pone antes 1 fuente (`PG_WaterFountain`, `WaterFountain`: caño a 1,9 m, chorro, pilón de 1,3 × 0,8 m, el único collider) por cada `roomsPerFountain` 7 salas (máx. 3, separadas ≥ 4 módulos, nunca en la inicial ni junto a puertas o fuegos). Densidad por módulo = `falloff` 0,6 ^ módulos hasta la fuente (por debajo de 0,12, nada). Desde 0,85 (la sala de la fuente) cubren todas las paredes del suelo al techo, con una segunda capa colgando, el techo (losetas de ~1,3 × 2,4 m) y franjas del suelo junto a las paredes; desde 0,5 algo de techo; con menos, ese tanto por uno de las paredes. `Vine.Build(..., thickness)`: más tallos y hojas en las espesas. `WallRuns` recorre los lados de cada módulo cada 25 cm (rayos a 1 y 2,3 m) para sacar los trozos de pared entera. Las del techo y el suelo son la misma `Vine` girada (Z local hacia fuera de la superficie); las del suelo queman a quien las pisa. Semilla 4242: ~265 enredaderas, ~50 000 nudos, 0,3 s.
  - Arden por nudos: `spreadSpeed` 0,22 m/s (el aceite 1,3) y 9 s cada nudo; lo quemado queda negro y sin hojas. Contagian a lo de al lado (0,5 m) y queman (8 dps). No es un `Flammable`: `FireSystem.Expose` / `Burst` la exponen aparte, como al aceite. Online: `Vine.IgniteRequest`.
- `CageVineSetup` es `[InitializeOnLoad]`: al compilar crea lo que falte y añade los colocadores a la escena abierta una vez ("[Setup] Jaulas y enredaderas añadidas..."). Si luego se quita la entrada "Cage" o uno de los dos colocadores, no vuelve solo.
- Pendiente de probar en Unity (2026-12-14, hecho sin abrir el editor por petición del usuario; solo se ha comprobado que compila): colocación, jaulas, enredaderas, la F de los cofres y las salas cuyo suelo se hunde (que se creen solas, el suelo frágil encima, F7, la jaula encima). Jaulas y enredaderas aún no tienen test propio.
- Compilar sin Unity (2026-12-14, petición del usuario: no abrir Unity ni el proyecto): `dotnet.exe` de `Editor\Data\NetCoreRuntime` + `Editor\Data\DotNetSdkRoslyn\csc.dll`, `-noconfig -langversion:9.0 -nostdlib+`, referencias (HintPath, las relativas desde P-Map) y defines de los .csproj, fuentes de las carpetas (no de las listas de los .csproj), salida en una carpeta temporal. Orden: ProcGen.Runtime, ProcGen.Editor, Assembly-CSharp (Assets sin carpetas Editor), Assembly-CSharp-Editor, cada uno con las dll recién compiladas.
- `IHoldInteractable` (en Interactor.cs): interacción manteniendo F (manivelas).
- `Assets/Game/Scripts/Interaction`:
  - Una pulsación de F hace una sola cosa (2026-12-14, queja: "me ha costado mucho coger un pergamino o un objeto en un cofre... se lía"; antes la misma F abría o cogía y además agarraba el cofre): toque = usar, abrir o coger; mantener 0,2 s (`PhysicsGrabber.holdToGrab`) = agarrar. `Interactor.PressUsed`: si esa pulsación ya ha servido, no se agarra nada hasta soltarla.
  - `IInteractable` + `Interactor` (en CameraPivot): F usa lo que miras a ≤ 2,5 m; dibuja punto de mira y "[F] ...".
    - `IPickup` (botín, pergaminos, antorchas sueltas): ayuda de puntería de 15 cm (`pickupAssist`), con prioridad sobre el mueble o el suelo en el que está, si está a la vista.
    - `IInteractHint`: aviso cuando algo no se puede usar ("Cofre vacío").
  - `Grabbable` (necesita Rigidbody) + `PhysicsGrabber` (en CameraPivot): agarre físico estilo R.E.P.O.
    - Mantén F (0,2 s) para sujetar; rueda para acercar o alejar; clic izquierdo lanza; soltar la F lo deja caer.
    - Si lo que miras se usa con F (antorcha suelta, manivela...), la F es para eso y no se agarra.
    - Lo pesado va más lento (`comfortableMass` 5 kg, `maxMass` 60 kg). Se suelta si se atasca a más de 1,6 m del punto de agarre.
    - Un `Grabbable` que choca a más de 6 m/s daña la `Health` de lo que golpea y lo empuja; no daña durante 0,4 s a quien lo lanzó.
- `FirstPersonController`: agacharse con Ctrl (2026-12-16, petición): `crouchHeight` 1,1 m (la cabeza y la cámara bajan 0,7), `crouchSpeed` 2 m/s, sin correr ni saltar, `crouchTime` 0,18 s; encoge el CharacterController por arriba y no se levanta si hay algo encima (`CanStand`). `IsCrouching` para el gameplay. Ojo: en el editor, Ctrl + tecla puede lanzar atajos de Unity. `fieldOfView` (2026-12-07, petición del usuario: FOV ajustable; vertical, 40-120, por defecto 75) se aplica a la cámara del CameraPivot al empezar, al cambiarlo en el inspector y en Play. Se puede empujar (`IPushable`) y expone `Velocity`. Al bajar rampas y escaleras se pega al suelo (`SlopeStick`), sin cambiar la caída desde un borde. Si su `Health` muere, deja de moverse y la cámara cae al suelo (hasta que haya fantasmas). `MapDebugHud` muestra la vida y, al morir, un aviso grande con la causa (último daño: fuego, espadazo...) y la escribe en la consola ("[Jugador] Muerto por ..."); Intro levanta al jugador ahí mismo (apagado), F5/F6 en un mapa nuevo.
  - Rescate: si cae 25 m (`rescueDrop`) por debajo del último suelo firme (guardado cada 0,25 s), vuelve allí y avisa en la consola ("[Jugador] Se ha salido del mapa"). `Teleport(pos)` mueve al jugador con el CharacterController.
  - 2026-12-04 el usuario dijo "me caigo de golpe y ya no puedo jugar más" sin saber por qué: lo más probable es la muerte (la cámara cae al suelo) sin aviso. Con el aviso y el log ya se verá la causa; si es otra cosa (salirse del mapa), queda el rescate.
- `Assets/Game/Scripts/Torches`: sistema de antorchas.
  - `WallTorch`: antorcha de pared; el fuego es su `Flammable` (radio 0,5, 0,3 s). Tiene `IsLit`, `SetLit`, `Fire`, `Flame`, `Id` estable y lista `All`.
  - `TorchItem` (prefab `PG_Torch`: Rigidbody 1 kg + CapsuleCollider + Flammable + Grabbable): estados World / Held / Stored.
    - En la mano va sin física ni colisión.
    - Guardada se apaga y se oculta.
    - Se recoge con F.
    - `staysLitWhenThrown` (por defecto true; el diseño lo tiene pendiente de validar).
  - `HandTorch`: la mano derecha (CameraPivot/HandTorch) que sujeta un `TorchItem`; `startingTorch` es una PG_Torch hija.
    - Controles: mantén clic derecho alzar (no mientras agarras algo), Q lanzar, G soltar, R guardar/sacar.
    - Coger otra con una en la mano suelta la que llevas.
    - Al morir se cae la antorcha. En un mapa nuevo recupera la suya encendida (`recoverOnNewMap`, para pruebas).
    - Se retira si va a atravesar una pared (SphereCast; ignora al jugador y los objetos sueltos).
    - El encendido lo hace el `Flammable` de la antorcha: acércala a una apagada, o la tuya apagada a un fuego.
  - `TorchFlame`: crece al encenderse y parpadea (solo visual).
    - Fuego de partículas (2026-12-09, el usuario añadió el paquete Free Fire VFX URP de Vefects en `Assets/Vefects`): `fx` = copia desempaquetada de `VFX_Fire_01_Small` (antorchas de pared ×0,38 y objeto ×0,28) o `VFX_Fire_01_Medium` (brasero ×0,55), sin sus luces de partículas ni su sonido; la de la mano sin distorsión de calor. Siempre derecho (el fuego sube aunque la antorcha se incline). Simula en local con escala de la jerarquía (en espacio mundo Unity encoge el tamaño pero no la velocidad: salía una columna de motas; y en la mano se quedaría atrás al andar). Materiales: copias en `ProcGen/Materials/FireFx` (los del paquete no se tocan) con `_DepthFade` 0,08 (el 1 m del paquete borra las llamas a menos de 1 m de la pared), brillo ×0,25 (`_EmissionIntensity` 20-42 está pensado para bloom: sin él el naranja se satura y sale amarillo verdoso) y en las llamas `_OpacityBoost` 3. El setup solo reajusta lo que siga con valores de pruebas anteriores. `TorchSetup.AddFx`; los prefabs ya creados se pasan solos (`UpgradeFlames`). Sin el paquete queda la llama de malla. Cuerdas de la guillotina (×0,18) y mecha del barril (×0,12) usan `VFX_Fire_01_Small_Simple` (solo llamas; `TorchSetup.UpgradeFlameFx` pasa los prefabs ya creados).
    - Resto del fuego con partículas (2026-12-09, "sí, ponlo"; rehecho el mismo día tras la queja "el fuego queda raro... usas mucho fuego con escalado pequeño; si fuese más grande, menos fuegos, quedaría mejor"): muchas llamitas `Small` pequeñas parecían pelillos amarillos (además el material es aditivo: al solaparse se satura en amarillo). Ahora pocas y grandes con el fuego ancho `TorchSetup.WideFx` (`VFX_Fire_01_Medium_Simple`; escala 1 ≈ 1,1 m de alto y 45 cm de ancho):
      - aceite (`OilSpill.flamePrefab` = `PG_FireFx`): un fuego por zona de `fxBlock` 12 celdas (48 cm), en el centro de lo que arde en ella, escala (0,22 + 0,42·√parte ardiendo) ±15 % (zona entera ≈ 70 cm de llama). El contagio sigue por bloques de 5 celdas; las zonas son solo visuales. Al consumirse deja de echar llamas y se apaga en 1,2 s;
      - "en llamas" (`OnFireFx` con `particles`, prefab con 3 llamas): 1 por cada 70 cm de contorno (1-3), pegadas a la superficie desde 1/4 de la altura (más abajo o dentro, el objeto las tapa); una sola (lo pequeño) en el centro desde media altura. Alto ≈ 0,6 × el del objeto + 0,2 (0,35-1). `ActiveFlames` dice cuántas;
      - charco (`PG_OilPuddle`, 5 llamas): ~1 por cada 0,5 m²;
      - carbones (`PG_Ember`): llama ancha ×0,17 solo en los de tamaño ≥ `flameMinSize` 1,05 (~6 de 16; los demás solo brillan, el fuego sigue igual) y brillo más naranja (`hot` 1/0,36/0,06 × `glow` 2,2; antes ×4 salía amarillo limón).
      - Los prefabs hechos por código se rehacen solos si siguen con lo de antes (`TorchSetup.FxFlameSize` < 1 = hecho con el Small). `PG_FireFx` se rehace en el mismo sitio (conserva el GUID). Las cuerdas de la guillotina y la mecha siguen con su llama pequeña. La bola de fuego del hechizo y la explosión siguen como estaban.
      - Laboratorio de fuego (`Editor/FireLab.cs`, solo capturas): `-executeMethod FireLab.BatchCapture -shotDir <dir>` (sin `-nographics`) monta una escena vacía con suelo y pared de piedra y fotografía aceite, barril, vasija y mesa en llamas, charco y carbones (`lab_ours*.png`). Mucho más rápido que las capturas del mapa para ajustar el fuego. Se probaron también los materiales originales del paquete con y sin bloom: todos salían amarillos; lo que arregla el aspecto es el tamaño.
    - Luz natural cerca de paredes (2026-12-09, queja: "luz tan fuerte y blanca en el centro cuando lo acercas a una pared... como un foco/bombilla"): la luz se aparta de paredes y objetos hasta `minSurfaceDistance` 0,45 m (máx. `maxOffset` 0,6; el fuego visible no se mueve). La de pared, a 0,8 m (`WallSurfaceDistance`). La antorcha objeto además baja su luz si aun así ilumina demasiado lo más cercano (`maxSurfaceLight` 2 = intensidad / d²).
  - Marcas de carbón (2026-12-09, petición: "dibujar con la antorcha en negro... solo poder hacer marcas para orientarse, nada más"; no quiere un sistema más complejo):
    - `TorchMarker` (en CameraPivot/HandTorch, lo añade `CreateHandRig`): con la antorcha en la mano (encendida o no), al alzarla (clic derecho, `HandTorch.RaiseHeld`) contra lo que miras a ≤ `reach` 2 m la antorcha lo toca y dibuja (llega al suelo hasta 1,2 m de los pies); alzada al aire solo alumbra. Antes era mantener C; el usuario lo cambió (2026-12-09: "se me hace raro tener que presionar C... y no sea al estirarla con el botón derecho"). Ojo: alzarla cerca de una pared para alumbrar también pinta; si molesta, bajar `reach`. Puntos cada 1,5 cm; entre frames comprueba con rayos que sigue habiendo superficie. Una esquina (> 25°), un escalón, un hueco o un salto > 0,4 m empiezan otro trazo. Un toque = un puntito. No dibuja en lo que tiene Rigidbody (puertas, objetos sueltos), muerto, agarrando algo ni con la antorcha guardada. La cabeza de la antorcha va al punto (`PoseHand`, en LateUpdate tras HandTorch): el palo apunta del `shoulder` al punto, así no cruza la cámara. Encendida, la llama toca la superficie: en el suelo puede prender aceite o una mecha.
    - `TorchMarks` (en el MapBuilder, `[ExecuteAlways]`, material `M_TorchMark` casi negro Lit): cinta de malla de `width` 3 cm (ancho Perlin ±25 %, puntas afinadas) a `lift` 3 mm de la superficie. Trazos terminados → una malla por módulo (1 draw call por sala con marcas), oculta con su módulo (`MapCulling.IsVisible`). El trazo en curso va en una malla aparte (máx. `maxStrokePoints` 300, sigue en otro). Tope `maxPoints` 60 000 (≈ 900 m de línea, ~4 MB): borra los trazos más viejos. Un mapa nuevo las borra. Fuera de Play sus objetos son `DontSave`.
    - Online: solo visual, no lo decide el host; cada uno dibuja en su equipo y manda sus trazos (`Begin`/`Add`/`End`, ~8 bytes por punto). Quien entra tarde recibe los que haya.
    - Test (`TorchSetup.TestMarks`): raya pegada a la pared y de cara, malla = 2 vértices por punto, la antorcha toca el punto sin cruzar la cámara (también con la pared a 0,4 m), esquina pared-suelo en trazos separados, nada en objeto suelto / fuera de alcance / antorcha guardada, trazo largo partido sin hueco, tope, mapa nuevo las borra, malla del módulo oculta con él. Captura `map_<seed>_marks.png` (flecha en la pared más cercana al spawn). También: alzada contra la pared dibuja, sin alzar o alzada al aire no.
  - Braseros: prefab `PG_Brazier` (pie y cuenco con collider, `Flammable` siempre encendido, radio 0,7, luz 6,5 / 18 m con sombras Low).
  - `TorchPlacer` (en el MapBuilder): al generarse el mapa coloca antorchas de forma determinista con `Mix(seed, 2000 + attempt)`.
    - Es `[ExecuteAlways]`, así que también funciona con el botón Generar fuera de Play.
    - `Place` borra antes las anteriores, así que se puede llamar varias veces sin duplicar.
    - `minSpacing`: 2,5 m entre antorchas del mismo módulo.
    - Si el módulo tiene slots `Torch`, los usa todos (forward del slot = hacia fuera de la pared).
    - Si no, busca paredes con rayos desde el centro de cada celda hacia los bordes sin vecino ni puerta, a `mountHeight` 1,6 m.
    - Cantidad: salas `torchesPerRoomCell` 0,5 (mín. 1, máx. 4); pasillos una cada `corridorTorchSpacing` 12 m de largo (lo que sobra, a suerte; antes un 30 % por pasillo).
    - Las de la sala inicial empiezan encendidas.
    - Braseros (`brazierPrefab`, `braziers` = 2): como mucho uno por sala, nunca en la inicial ni en salas de lado < `minBrazierRoomSide` 7,5 m (queja: un brasero en la sala enana entre dos puertas), en un slot `Brazier` si la sala lo tiene o hacia el centro de la sala. Flujo `Mix(seed, 4000 + attempt)`. Más 1 en un pasillo (ver «Colocación con sentido»).
    - Antorchas sueltas (`looseTorchPrefab`, `looseTorches` = 4 + 1 en la sala inicial): tumbadas junto a una pared y apagadas, en salas al azar, con flujo `Mix(seed, 3000 + attempt)` para no cambiar las de pared.
      - Evita caer encima de algo del mapa; puede salir alguna menos.
      - Online: son objetos dinámicos, los crearía el host.
    - Al recolocar borra también sueltas y braseros, salvo las que lleva un jugador, y las antorchas tiradas fuera del mapa que ya no son de nadie.
  - `SlotType.Brazier` añadido al final del enum.
  - `MapCulling` ya no oculta lo que ha salido de su módulo (una antorcha que el jugador se lleva).
  - Prefabs `Prefabs/Parts/PG_WallTorch` (pivote en la superficie de la pared, +Z hacia fuera), `PG_Torch` (base del palo en el origen) y `PG_Brazier` (pivote en el suelo), creados por `Editor/TorchSetup.cs`. `PG_HandTorch` ya no existe: el setup lo borra y quita su instancia de la escena.
    - piezas de primitivas sin collider y sin proyectar sombra; material `M_Flame` sin iluminación;
    - `M_TorchWood` y `M_TorchMetal` con una emisión muy tenue, para que las antorchas apagadas se vean con luz ambiente negra.
    - OJO, URP: un material emisivo creado por script necesita `globalIlluminationFlags = RealtimeEmissive`. Si no, URP quita `_EMISSION` al importarlo. Además, guárdalo con `AssetDatabase.SaveAssetIfDirty`.
  - `TorchOnlyLighting` (en el MapBuilder; solo actúa en Play): la única luz son las antorchas.
    - Quita del mapa instanciado las luces de los módulos (primero `UniversalAdditionalLightData` y después `Light`, con DestroyImmediate; los prefabs del usuario no se tocan).
    - Apaga las demás luces de la escena (la direccional).
    - Luz base (2026-12-09, petición: "un mínimo de luz base... que no sea 100 % oscura... un 5 %"): `baseLight` 0,05 (energía lineal) con `baseTint` algo frío; reflejos del cielo a 0. 2026-12-16 ("reduce la oscuridad general"): 0,12, y la niebla del `MapCulling` empieza al 50 % de la distancia de vista (antes 35 %).
    - Tonemapping Neutral (2026-12-09): perfil `Assets/Settings/VP_Dungeon.asset` + objeto "Postproceso" (Volume global) + postproceso en la cámara (`TorchSetup.SetupPostProcessing`). Antes no había: lo muy iluminado se quemaba en blanco. Se compararon sin / Neutral / ACES: ACES es más oscuro y se come la luz base.
    - Fuera de Play la escena sigue iluminada para poder editar.
  - Visibilidad estilo R.E.P.O. (2026-12-16, petición con especificación: antorcha omnidireccional + oscuridad + niebla radial 10-18 m del mod BetterFog), en `Assets/Game/Scripts/Visibility`. Probada en Play con capturas (ver «Oscuridad de verdad» abajo):
    - `TorchLighting` (en CameraPivot/HandTorch): a la antorcha que lleva el jugador le pone intensidad 4, alcance 7 m (URP cae a 0 en el alcance: útil ≈ 6), color cálido y fuerza de sombra 1; al soltarla le devuelve sus valores. Escribe `ambientLighting` 0,06 en `TorchOnlyLighting.baseLight` (antes 0,12). Las antorchas de pared y braseros no cambian.
    - `DistanceFog` (en el MapBuilder) + `DistanceFog.shader` (`Hidden/ProcGen/DistanceFog`): pase de RenderGraph metido por script (`beginCameraRendering` + `EnqueuePass`, sin tocar `PC_Renderer`) antes de los transparentes: profundidad → posición en espacio de cámara → distancia radial → mezcla con `fogColor`. Transparentes y partículas: niebla lineal de Unity con los mismos valores, puesta solo mientras se pintan (`unity_FogParams` por pase; en `RenderSettings` queda a 100 km para que los opacos no la lleven dos veces). Pone `MapCulling.externalFog` (MapCulling solo ajusta el plano lejano). La distorsión de calor lee la copia de opacos sin niebla.
    - `Editor/VisibilitySetup.cs`: los añade a la escena una vez al compilar/abrirla; menú Tools → ProcGen → 12.
    - Lejos se pierde definición (añadido al probarla): el shader desenfoca un poco (4 muestras, hasta ~2,5 px; `distanceSoftening` 0,6) y desatura (`distanceDesaturation` 0,5) según la niebla. `clipBeyondFog`: plano lejano de la cámara a fin de niebla + 1 m (las partículas del fuego no usan la niebla de Unity y brillaban a lo lejos).
    - Oscuridad de verdad (2026-12-16 tarde, el usuario tras jugar: "la visibilidad es una mierda, se ve casi todo y las antorchas no sirven; quizás las paredes blancas no ayudan"; luego: "a paredes, suelo y techo aplica el material de ladrillos que puse, elige"). `VisibilitySetup.Tune` (al compilar; solo lo que siga con lo de antes):
      - Texturas del usuario en `Assets/ProcGen/Materials/<carpeta>` (color, normales, oclusión; una repetición cada 2 m): paredes y tapones `rock-slab-wall1-unity`, techo `damp-block-wall-unity`, suelo de salas `stone-block-wall-unity`, de pasillos `thick-mortar-stonework-unity`. Sin usar: `gray-bricks`, `harshbricks-Unity`. Marco de puerta madera oscura.
      - Luz ambiente (`TorchLighting.ambientLighting`) 0,03 (antes 0,06; y 0,12 por la mañana). Luces fijas cortas: antorcha de pared 2,5/8 m, brasero 5/12, lámpara 4/10 (antes 4,2/15, 9/26, 5,5/16).
      - Prueba: `-executeMethod VisibilitySetup.PlayShots -shotDir dir` (sin `-nographics`): entra en Play, semilla 4242, fotos con la cámara del jugador y cuánta pantalla se ve (luminancia > 0,08): sala inicial 21 %, pasillo de 17 m 46 % (se funde a negro), sala sin fuegos con antorcha 14 %, sin antorcha 3 %.
  - Las luces de las antorchas tienen sombras suaves para que no atraviesen paredes: tier Low (256) en las de pared y Medium (512) en la de mano.
    - Atlas de sombras de luces adicionales en `PC_RPAsset` subido a 4096 (`TorchSetup.ConfigureShadowAtlas`).
    - Coste: cada antorcha encendida y visible renderiza 6 caras de sombra; el culling apaga las lejanas.
    - Intensidad y alcance (2026-12-09, petición: más área, el brasero más): pared 3,6 / 13 m; mano 2,8 / 12 m; brasero 6,5 / 18 m (antes 3/9, 2,4/9 y 4/11). 2026-12-16 ("aumenta el área de iluminación de los calderos"): pared 4,2 / 15, mano 3,2 / 14, brasero 9 / 26. Valores en `TorchSetup.WallLight/HandLight/BrazierLight`; `UpgradeFlames` pasa los prefabs que sigan con cualquiera de los valores anteriores.
- `Assets/Game/Editor/ProjectSetup.cs`: setup de proyecto y escena.
  - Los módulos grey-box solo se crean si NO existe `MS_Greybox.asset`. Si existe, no toca módulos, definiciones, set, materiales ni textura.
  - La escena se prepara sin borrar nada: reutiliza MapBuilder y Player y añade lo que falte (TorchPlacer, MapCulling, HandTorch).
  - Menú Tools → ProcGen:
    - 1: preparar;
    - 2: test de 300 semillas (determinismo, solapes, conectores, alcanzabilidad) y `RunRoomCountTest` (salen justo las habitaciones pedidas: 5, 15, 30 y 60);
      - `ProjectSetup.Check` (lo usan también las escaleras): cada conexión tiene que casar según `Connector.AreCompatible` (mismo tipo, o `DropDown` con `DropLanding`) y la bajada por un agujero va de A (el agujero) a B con `oneWay`. Hasta el 2026-12-16 exigía el mismo tipo, y el test de escaleras fallaba en casi todos los mapas de varios pisos con salas cuyo suelo se hunde ("conexión de tipos distintos"); el generador estaba bien. Con el arreglo, `BatchSetupAndTest` da BATCH OK.
    - 3: capturas en `P-Map/Screenshots`, incluidas antorchas encendidas y apagadas;
    - 6: suelos frágiles (preparar y probar; con las salas Room_Fragile* de 2 pisos o más);
    - 8: rehacer los módulos (`DungeonModulesSetup`: borra los de `Assets/ProcGen` y crea los actuales, con la escalera);
    - 9: jaulas y enredaderas (`CageVineSetup`: rehace sus prefabs y las añade a la escena abierta).
  - Desde línea de comandos:
    - `-executeMethod ProjectSetup.BatchSetupAndTest [-rebuildParts]` (con `-nographics`). Ejecuta el test de semillas, `MultiFloorTest` (formas sintéticas de 2 pisos con escalera y agujero), el test de escena y `TorchSetup.TestInScene` (antorchas deterministas, encendido por cercanía y culling).
    - `ProjectSetup.BatchCapture -shotDir <dir> -seed <n> [-tonemap none|neutral|aces]` (sin `-nographics`; `-tonemap` prueba otro solo en esas capturas). Simula 1,5 s las partículas antes de cada foto. Incluye `fire_close` (antorcha de cerca) y `dark_base` (zona sin fuego: luz base).
- `Assets/ProcGen/`: materiales, `Prefabs/Modules` (ver "Módulos actuales"), `Prefabs/Parts` (PG_DoorFrame, PG_Plug, PG_PlugLarge), `Definitions` (MD_*), `MS_Greybox.asset`.
  - Sensación de agobio (2026-12-01): se bajó el peso de la sala 1×1, se añadieron Hall y Wide y se subió la luz (ambiente 0,58; luz de sala 3,5). El FOV es de 75° vertical (≈106° horizontal) y no era la causa.
- ProBuilder 6.0.9: todas las piezas grey-box son `ProBuilderMesh` (cajas con los vértices en el espacio del módulo y BoxCollider), así que se pueden editar con ProBuilder.
  - Textura `Textures/T_Grid1m.png` (1 tile = 1 m; líneas cada 25 cm, 50 cm y 1 m). Las UV de ProBuilder dan 1 UV = 1 m, así que la rejilla marca metros reales.
  - `M_Grid` es el material por defecto de las piezas nuevas de ProBuilder (preferencia `mesh.userMaterial`, puesta por reflexión en ProjectSetup).
  - Pendiente antes de una build: comprobar que los prefabs con ProBuilderMesh se ven en la build. Si no, exportar las mallas como assets o desactivar "Strip ProBuilder scripts".
  - Medidas grey-box: altura libre 4,6 m en salas y 3,6 en pasillos, paredes de 0,2, hueco de puerta 2 × 2,5 m, pasillos de 4 m (3,6 libres).
- Cofres y mesas (2026-12-04, petición: "cofres repartidos por el mapa (dentro del spawn que tenemos) con un 25 % de item; mesas también con 25 %, pueden aparecer varias por habitación"). Prefabs y test en `Editor/LootSetup.cs`; los coloca `PropPlacer`.
  - `LootChest` (`PG_Chest`, 0,8 × 0,5 m, hueco con paja dentro): en cada punto de loot del plan de poblado (`atLootSlots`, ~10 por mapa) + uno en la sala inicial para probar. Girado a 90° con el módulo y de espaldas a la pared más cercana (`wallGap` 0,3 m) si cabe.
    - Lo que lleva sale de la semilla al colocarlo (`OnPlaced`, `itemChance` 0,25). F abre la tapa (105°; abierta no choca con nada) y, si lleva algo, aparece encima de la paja; otra F lo coge mirando al objeto o a cualquier parte del cofre. Abierto no se cierra.
    - Enganches: `LootChest.OpenRequest` (online: lo decide el host) y `LootChest.Opened`.
  - Con física (2026-12-09, petición: "que todos los objetos, cofres, mesas, etc. tengan físicas; si abro una puerta y hay algo detrás que se empuje, nunca que una puerta quede atrancada"): cofre 30 kg y mesa 22 kg con Rigidbody + `Grabbable` (`LootSetup.Physical`; el setup rehace el cofre si no tiene Rigidbody). Se empujan andando, las apartan puertas y explosiones; el cofre abierto y vacío se puede agarrar manteniendo F (cerrado, la F lo abre). Lo de dentro o encima cuelga del módulo, no del mueble (dos Rigidbody anidados se llevan mal); la mesa borra su objeto al quitarla fuera de Play.
  - `LootTable` (`PG_Table`, 1,4 × 0,8 m, tablero a 0,8 m): entre 0 y 2 por sala (`perRoom`), + una en la sala inicial. Con `itemChance` 0,25 tiene un objeto encima en un sitio al azar del tablero.
  - `LootPool` (`Assets/Game/Loot/LP_Default.asset`, pesos): bolsa de oro 40, poción 25, gema 20, pergamino Bola de fuego 8 (14 desde el gameplay básico), corona 6 (el Empujón se quitó el 2026-12-22), espada 6, báculo 5. Se crea si no existe y no se pisa (los tres últimos se añaden si faltan). Qué objetos hay y su valor es de Jordi.
    - 2026-12-16 ("aumenta el tamaño de los objetos y añade una corona, una espada y un báculo, low-poly solo para testear; coloca algunos items más"): objetos ~1,8 veces más grandes; `PG_Loot_Crown/Sword/Staff` (espada 0,7 m, báculo 1,3 m, tumbados a lo largo de su X). `Pick/Roll(..., maxLength)` + `LootPool.Length(prefab)` (BoxCollider de la raíz): el báculo no sale en cofres (`LootChest.maxItemLength` 0,7) y lo largo va recto en el cofre y a lo largo del tablero. Cofres `itemChance` 0,4 y mesas 0,35 (antes 0,25). Botín suelto: entrada "Loot" del PropPlacer (`PG_LootSpot` + `LootSpot`: saca un objeto de la tabla al colocarse, arrimado a una pared y a lo largo de ella), 8 por mapa + 1 en la sala inicial.
  - `LootItem` (`PG_Loot_Gold/Gem/Potion`): objeto de relleno con Rigidbody; F lo coge → `LootItem.PickedUp` (para el inventario de Jordi) y desaparece. `PickupRequest` para online. Los pergaminos (`PG_Scroll_*`) son `SpellPickup`.
  - `PropPlacer.Entry` nuevos: `atLootSlots`, `perRoom`, `snapRotation`, `wallGap`, `clearBox` (hueco libre como caja girada, para muebles anchos).
  - `Supported`: los muebles con `clearBox` necesitan suelo del módulo bajo las 4 esquinas (no al borde de un agujero).
  - Paso libre (2026-12-07, queja del usuario: "por el placement de los objetos has jodido la jugabilidad: bloquean zonas, no permiten abrir puertas"). Vale para todo lo que tiene collider sólido (no para los derrames de aceite) y para los braseros del `TorchPlacer`:
    - Zonas de puerta (`WalkCheck.NearDoor`, solo conexiones usadas): hueco libre |x| ≤ 1,1 y |z| ≤ 1,3 m (+ radio del objeto) en los ejes del conector; con puerta (según `DoorPlacer.PlannedDoors`) |x| ≤ 1,2 y |z| ≤ 2,2 m, lo que barre la hoja hacia cualquier lado. Se mira también tras arrimarlo a la pared.
    - Arreglado el 2026-12-14: la rejilla se creaba después de poner el primer objeto de cada módulo, así que ese no se comprobaba (podía quedar un barril en medio de un pasillo).
    - `WalkCheck`: rejilla de 25 cm por módulo de un piso; un punto es pisable si cabe el jugador (cápsula r 0,35 de 0,4 a 1,7 m) con suelo del módulo debajo. No cuentan puertas, triggers ni objetos sueltos de < 5 kg. Al poner cada objeto: las puertas usadas, el spawn y el punto de caída de un agujero siguen unidos, y se llega a él (punto pisable a ≤ 1,2 m). Si no, se quita.
    - En módulos de más de un piso (escaleras) no se pone nada que estorbe; en pasillos casi nada cabe fuera de las zonas de puerta.
    - Test (`HazardSetup.TestInScene`, sustituye al de "objetos en pasillos"): 12 mapas, en cada módulo nada aislado con todo puesto (`BuildWalk(...).Separated == 0`) y ningún objeto ni brasero en una zona de puerta. Resultado: 228 módulos, ~26 objetos que estorban por mapa; cofres 128 en 127 puntos de loot, mesas 76 en 12 mapas (antes 97).
  - `PropPlacer` ya no apila objetos: el suelo se busca ignorando lo ya colocado (antes una mesa podía quedar encima de una vasija).
  - Test (`LootSetup.TestInScene`, 12 mapas): cofres en ≥ 70 % de los puntos de loot y en el suelo; ~2/3 contra la pared; mesas en todos los mapas y salas con 2; nada se solapa; llevan algo el 23 % (esperado 15-35 %) con variedad; determinista; abrir (tapa, sale dentro, se alcanza con el rayo de la mano, no se reabre), coger, cofre vacío no saca nada.
- Controles (2026-12-04; CAMBIADOS el 2026-12-23, ver «Playtest 8»). Decisión: todos llevan espada siempre y encuentran hechizos por el mapa; tiene que ser ágil, así que nada de cambiar de objeto para pelear. El usuario dejó elegir ("tú haz; si no me gusta te tocará currar").
  - Esquema elegido por el usuario (2026-12-04, "espada en el clic izquierdo antorcha en el derecho"; yo había propuesto hechizos en el clic derecho):
  - Clic izquierdo: espada. Clic derecho (mantener): alzar la antorcha. E: lanzar el hechizo elegido. Rueda / 1-9: elegir hechizo. Alzar la antorcha contra una pared o el suelo cercano: marcas de carbón.
  - Manos (2026-12-04, "espada en la izquierda antorcha en la derecha"): espada a la izquierda de la pantalla (barre de izquierda a derecha), antorcha a la derecha. Antorcha: clic derecho alzar, Q lanzar, G soltar, R guardar. F: usar/abrir (pulsar) y agarrar con físicas (mantener; clic izquierdo lanza lo agarrado, la rueda lo acerca/aleja).
  - Reparto: esto es la capa de prueba (entrada + cómo toca el mundo). Qué hechizos hay, daño, maná, combos y loot son de Jordi; enganches: `HandSword.SwingRequest` / `HitDone`, `SpellBar.CastRequest` / `Changed` / `Casted`, `Spell` (heredar), `SpellPickup`.
- `Assets/Game/Scripts/Player/HandSword` (CameraPivot/HandSword, la crea `Editor/PlayerSetup.cs` con cubos):
  - Espadazo de 0,28 s que golpea a los 0,09 s; espera 0,38 s entre golpes.
  - Golpea en un arco de ±55° a ≤ 1,9 m, una vez por objeto y sin atravesar paredes: daño 20 (`DamageType.Slash`), empuje 7 N·s a lo suelto, `SwingDoor.Hit` 70 N·s, `IPushable`.
  - Con algo agarrado no golpea (el clic izquierdo lo lanza).
- `Assets/Game/Scripts/Spells`:
  - `Spell` (ScriptableObject abstracto: nombre, color, `cooldown`, `Cast(SpellCaster)`) y `SpellBar` (en CameraPivot): 9 ranuras, `Add` (sin repetir, primera libre), `Select`, `Cycle` (salta las vacías), espera por ranura, ranuras dibujadas abajo con el tiempo de espera. Con algo agarrado la rueda no cambia de hechizo.
  - Hechizos de prueba en `Assets/Game/Spells` (se crean si no existen; no se pisan): `SP_Firebolt` (`FireboltSpell` + `Firebolt`: bola a 18 m/s que avanza con SphereCast; al chocar `FireSystem.Burst` 0,7 m, daño 10 de fuego y `OnFire` 3 s). `SP_Push` (`PushSpell`) QUITADO el 2026-12-22 (el usuario: "el pergamino de empujar me lo quitas, es una mierda"): borrados script, asset, prefab `PG_Scroll_Push`, material y su entrada en la tabla; los setups ya no lo crean. No volver a meterlo.
  - `SpellPickup`: hechizo tirado por el mapa; F lo mete en la barra. Sale en cofres y mesas (`LootPool`). Si ya lo tienes no se coge y lo avisa.
  - El personaje de prueba empieza con los dos (`startingSpells`): para probar a coger pergaminos hay que quitarle alguno.
 (la primera en Build Settings).
  - MapBuilder (+ MapDebugHud, TorchPlacer, MapCulling, TorchOnlyLighting).
  - Player (+ Health, CameraPivot con Interactor, PhysicsGrabber y SpellBar, CameraPivot/HandTorch/Torch, CameraPivot/HandSword).
  - En Play solo hay luz de fuego (antorchas y braseros; `TorchOnlyLighting.IsTorchLight` = cualquier luz bajo un `Flammable` o la mano).
- Tests de `TorchSetup.TestInScene` (2026-12-02), además de los de antorchas:
  - Antorcha objeto: sueltas y braseros deterministas; E detecta la suelta; en la mano / guardar / sacar apagada / reencender en antorcha de pared y en brasero (a 0,6 m) / encender una de pared / lanzar / recoger / cambiar de antorcha.
  - Daño: vida, muerte, revivir; explosión que daña lo de delante (67/100) y no lo de detrás de la pared, y prende una antorcha.
  - No se prueba jugando (necesita simulación): golpes de objetos lanzados, el agarre físico y la sensación de los controles.
- Tests de `PlayerSetup.TestInScene` (2026-12-04): la espada daña lo de delante y no lo de detrás ni tras una pared, empuja, espera entre golpes y abre una puerta; la barra añade sin repetir, recoge un `SpellPickup`, la rueda salta ranuras vacías; el Empujón abre una puerta y lanza un objeto ligero, y espera su tiempo; la bola de fuego prende una antorcha apagada, quema lo que tiene vida y desaparece. Las puertas (`DoorSetup`): empujada andando a 4 m/s se abre ~90° sin frenarte; golpe flojo / fuerte / junto a la bisagra; desde el otro lado al revés; F vuelve a motor.
- Resultados del test (2026-12-01):
  - 300 semillas sin fallos; entre 15 y 34 módulos, 22 de media.
  - Pisos sintéticos: 300/300 válidas, 228 con piso 1.
  - Antorchas: 23 en la semilla 4242. Se prueban además el encendido a través de pared (no debe encender), los duplicados al recolocar, la separación mínima y la colocación por evento.
  - Validación de los módulos del usuario: 0 errores, 0 avisos.
  - Culling: 22/24 módulos visibles desde el spawn.

## Ajustes de prueba (2026-12-16)
Antes del gameplay básico el usuario pidió una tanda de cambios "temporales y para testing" (las mecánicas que gusten se pasarán a la versión final con la estructura que se decida): jaulas más grandes, objetos más grandes + corona, espada y báculo, bioma de enredaderas con fuentes de agua, menos oscuridad y braseros con más alcance, más botín, agacharse con Ctrl y vasijas con el doble de aceite. Detalles en cada apartado (Jaulas, Enredaderas, Cofres y mesas, luz, vasija, FirstPersonController).
- `Editor/TestTweaksSetup.cs` (`[InitializeOnLoad]`): al compilar y al abrir una escena pasa prefabs y escena a los valores nuevos solo donde siguen con los de antes (las jaulas se rehacen si tienen otras medidas, mismo GUID). Menú Tools → ProcGen → 10.
- Test: `-batchmode -executeMethod TestTweaksSetup.BatchTest [-shotDir dir]` (sin `-nographics` para las capturas de la sala de la fuente, los objetos nuevos y la luz del juego). 8 mapas: fuentes en todos, el bioma baja al alejarse, jaula en 6/7 salas que se hunden, botín suelto, nada que no quepa en un cofre, determinista, agacharse (y no levantarse bajo un techo a 1,35 m), charco ×2,2 y tiempo vertiendo. Generar un mapa: ~0,6 s de media (el peor 0,8).

## Gameplay básico (2026-12-16)
Petición: puertas más grandes para que pasen monstruos; barra con la espada en el primer hueco y pergaminos de un solo uso apilados; un enemigo simple (golem de `Assets/Game/Enemies/golem.fbx`); lámparas de techo (`Assets/Game/chandelier.fbx`). Setup en `Editor/GameplaySetup.cs` (`[InitializeOnLoad]`, menú Tools → ProcGen → 11).
- Puertas 2,6 × 3,2 m (`ProcGen.DoorSize`, antes 2 × 2,5): módulos (se rehacen solos si el dintel de `Room_Medium` es de otra medida), marco y tapón (`ProjectSetup.RebuildDoorParts`), batiente (hoja 2,5 m, 20 kg) y guillotina (`openHeight` 3,05), `WalkCheck.NearDoor`, `DoorFitting.WallAbove`, `Connector.HalfWidth`. Los conectores no se mueven: mismos mapas. La guillotina bajada (< 2,4 m) pone un `NavMeshObstacle` que corta el paso a los monstruos.
- Barra (`SpellBar`): hueco 1 = espada; 2-9 = montones de pergaminos con su cantidad; clic izquierdo usa lo elegido; al gastar el último el hueco desaparece. Se empieza sin pergaminos (F8 da uno de cada, `testScrolls`). `HandSword` baja la espada si hay un pergamino elegido.
- Ruido (`Scripts/Enemies/Noise`): `PlayerNoise` (pasos de pie, no agachado; caídas; espadazos y pergaminos), `ImpactNoise` (objetos que chocan a ≥ 2,2 m/s; en Grabbable, LootItem, SpellPickup y la jaula), explosiones (2,5), guillotina al caer.
- `MonsterAI` (Wander / Investigate / Chase / Attack / GiveUp / Dead): vista 3 m 120°, oído 15 m × fuerza del ruido, persecución 10 s como mucho (luego 4 s sin hacer caso), la deja si no te ve 3 s; empuja puertas batientes. `MonsterRig`: clip "Armature|Run" al moverse, postura de reposo parado, golpe y caída por código, brazos recogidos (calculado con el esqueleto; el signo de `SignedAngle` va al revés que `AngleAxis`). `MonsterSpawner` (orden 70, `Mix(seed, 8900 + attempt)`), F9 lo trae. Punto rojo en el mapa (`DungeonMap.showMonsters`, quitar fuera de pruebas).
- Golem `PG_Golem`: 2 m de alto (`GameplaySetup.GolemHeight`; 2,4 al principio: con sus hombros macizos medía 3,2 m de ancho; `FitGolemHeight` lo escala sin rehacerlo, así siguen bien Cinder y Sentinel, que son variantes suyas). Con los brazos recogidos 2,49 × 1,25 m. Materiales propios (cuerpo de piedra, contorno de malla invertida, que en el FBX ya viene del revés: `_Cull` 2, nunca 1, ojos que brillan), quitada la `Icosphere` del FBX.
- Lámparas (`ChandelierPlacer`, orden 35, `Mix(seed, 8500 + attempt)`): en salas de lado ≥ 10 m con 70 %, encendidas 50 %; 12 velas, una luz, `Flammable` de disco (bola de fuego o antorcha lanzada las encienden). Escala 0,6: el aro a ~2,8 m del suelo.
- Tests: `GameplaySetup.BatchTest [-shotDir]` (puertas, monstruos en el NavMesh y llegan a la sala inicial, lámparas, pasos, golem cabe por la puerta) y `GameplaySetup.PlayTest` (entra en Play: merodea, oye a 10 m y no a 25, ve y golpea, lo deja al perderte de vista, se rinde a los 10 s, va a ver una bolsa que cae, pasa una batiente, muere). Los dos OK (2026-12-16 tarde), y `BatchSetupAndTest` BATCH OK.

## Monstruos de luz y sonido (2026-12-16)
Petición: "mete alguna cosa más del documento que tenga sentido; no me metas progresión". Elegidos tres de la lista de monstruos de la guía que juegan con la oscuridad y el ruido recién montados. Variantes del golem (`Editor/MonstersSetup.cs`, `[InitializeOnLoad]`, menú Tools → ProcGen → 15), en `MonsterSpawner.extraPrefabs`. Desde el 2026-12-16 salen solo 2 monstruos al azar por mapa (`randomTotal`, ver «Bolsa, benditos/malditos y stamina»). F11 trae el siguiente extra cada vez.
- `MonsterAI` nuevo: `Steered` (un rasgo lleva el agente con `MoveTo` / `MoveAway`; la IA no decide ni oye), `hearingIsSight` (oír a quien persigue cuenta como verle), `touchRange` (nota a quien tiene pegado), `ResumeWander`.
- Gloom (`PG_Gloom`, `GloomTraits`; negro, ojos claros, 0,8 de escala): huye de cualquier fuego encendido (también tu antorcha y el orbe de Luz, `LightOrb.All`) a < 5,5 m y a la vista; a oscuras ve a 9 m/200° y persigue a 5,2. Con la antorcha te ronda en el borde de la luz; si la guardas o la tiras, ataca.
- Snuffer (`PG_Snuffer`, `SnufferTraits`; gris azulado): cuando no persigue, va al fuego encendido más cercano (antorcha de pared o tirada, brasero, lámpara; no las que llevan los jugadores ni el Cinder) a < 25 m y lo apaga; su golpe apaga la antorcha de tu mano. La mazmorra se oscurece por donde pasa.
- Listener (`PG_Listener`, sin script propio: vista 0, `hearingIsSight`, `touchRange` 1,3, oído 16 m (22 hasta el playtest 4), golpe 20, vida 100): ciego; agachado y quieto no te encuentra.
- Prueba `-executeMethod MonstersSetup.PlayTest` (Play, semilla 4242): Snuffer apaga una antorcha a 6 m en 2 s; Gloom huye de una antorcha tirada (6,8 m en 3 s), a oscuras ataca, con tu antorcha encendida huye y no ataca; Listener no nota al jugador quieto y callado a 5 m, con pasos le golpea en 3 s. OK. `GameplaySetup.PlayTest` ahora deja solo al golem (los demás estorbaban). `BatchSetupAndTest` BATCH OK.

## Bolsa, benditos/malditos y stamina (2026-12-16)
Peticiones: "que aparezcan random 2 [monstruos]... no, solo 2 monstruos al azar de los que hay"; "mira si hay otra mecánica como los items bendecidos o malditos + el sistema de inventario — añádelo"; "mete stamina limitada y un item bendecido que te dé más durabilidad de stamina". Andamio de pruebas (la versión de verdad, del inventario y las estadísticas, es de Jordi).
- `MonsterSpawner.randomTotal` 2: en cada mapa solo 2 monstruos, de tipos distintos al azar entre todos (golem, Cinder, Sentinel, Gloom, Snuffer, Listener). 0 = como antes. F9/F10/F11 crean el tipo si no ha salido.
- `Inventory` (Scripts/Player, en el jugador; `Editor/InventorySetup.cs`, menú Tools → ProcGen → 16): 12 huecos; cada objeto ocupa por su tamaño (< 0,3 m = 1, < 0,6 = 2, < 1 = 3, más = 4); si no cabe no se coge (`LootItem.CanTake`). Más de 6 kg frena 2,5 %/kg (máx. −35 %). I abre la bolsa, ↑/↓, X suelta (vuelve al mundo: se guarda una copia desactivada). La bolsa de la expedición (`Expedition`) es esta (valor, entrega, muerte).
- Benditos y malditos (`ItemEffects`, `LootItem.effect`): al aparecer en Play, 12 % bendito y 12 % maldito (tirada con la posición: igual en todos los equipos); brillan dorado o violeta (luz pequeña sin sombra). Actúan en la bolsa, acumulables con topes. Benditos: Ligereza, Vitalidad, Visión, Sigilo, Fortaleza, Regeneración, Protección, Salvación, Vigor. Malditos (valen más: +50 a +150 %): Pesadez, Confusión, Oscuridad, Atracción, Avaricia (no se suelta), Fragilidad, Torpeza (se te caen cosas). Ganchos nuevos: `FirstPersonController.speedMultiplier/invertMovement`, `Health.modifyIncoming/preventDeath`, `PlayerNoise.loudnessMultiplier`, `TorchLighting.rangeBonus/ambientMultiplier`.
- Stamina (`FirstPersonController`): 100; correr gasta 20/s (5 s), saltar 15; recupera 7/s tras 1,5 s sin correr (18/s y 0,8 s hasta el 2026-12-22); al vaciarse no corres hasta tener 35 y soltar Shift (barra roja). Barra encima de la barra de objetos (solo si no está llena). Vigor: gasto ×0,6 y recuperación ×1,25 por objeto.
- Prueba `-executeMethod InventorySetup.PlayTest` (Play): coger oro y una gema maldita (Pesadez frena, vale más), soltarla, Avaricia no se suelta, Fortaleza (20 → 15), Salvación evita la muerte y se gasta, stamina (5 s la vacían; con Vigor queda 40), bolsa llena no coge un báculo. `GameplaySetup.PlayTest` crea su propio golem (invulnerable hasta el final: uno murió en una trampa merodeando).

## Expedición de prueba (2026-12-16)
Petición: "coge lo más básico de la guía + algunos elementos, SUPER simple, mínimo código, solo testeo". Validado por el usuario: bucle entrar/lootear/salir/entregar/volver (sin subir dificultad por expedición), pergaminos Luz, Revelación y Rayo 3 s (Retorno descartado), objetos un poco más grandes, Cinder. Todo es andamio de pruebas (la versión de verdad es de Jordi). Hecho sin abrir Unity: solo compila; pendiente de probar jugando.
- `Scripts/Test/Expedition.cs` (en el MapBuilder, orden 65): cada mapa = expedición. `LootItem.PickedUp` → bolsa con valor por itemId (oro 10, gema 25, poción 15, corona 60, espada 40, báculo 50); la poción cura 30 si falta vida. En la sala inicial pone `GuildChest` (quitado el 2026-12-22, ver «Base de la mazmorra») y `ExpeditionExit` (F dos veces: sale; lo que llevas encima cuenta). `QuestItem` = cáliz de 14 kg con destello, en la sala de un piso más lejana (por saltos), se lleva agarrado. Morir = pierdes la bolsa. Resumen en pantalla; Intro = mapa nuevo. Oro del gremio solo durante el Play. Todo hecho con primitivas en runtime (sin prefabs), bajo MapRoot, flujo `Mix(seed, 9500 + attempt)`.
- Pergaminos (`Scripts/Spells`): `LightSpell`/`LightOrb` (orbe 30 s, 7 m, luz fría con sombras), `RevealSpell`/`RevealMarkers` (descubre el mapa y marca 15 s monstruos, cáliz y botín a ≤ 30 m), `LightningSpell`/`LightningBeam` (rayo 3 s, 20 m, 30 daño/s Magic, prende lo inflamable donde pega, ruido, fuego amigo). Assets `Assets/Game/Spells/SP_Light/Reveal/Lightning`, prefabs `PG_Scroll_Light/Reveal/Lightning` en la tabla de botín (10/8/10). F8 da uno de cada.
- Objetos: `LootSetup.ItemScale` 1,35 para los pequeños y los pergaminos (espada y báculo igual: la espada dejaría de caber en cofres). `ItemsOutdated` rehace los prefabs de botín si son de antes.
- Cinder (`PG_Cinder`, variante del golem; `CinderTraits`): naranja, luz propia con sombras, siempre en llamas sin daño (`Health.immuneToFire`), cada 0,4 s `FireSystem.Burst` a los pies (0,8) y al cuerpo (0,9), su golpe deja en llamas 3 s (daño 18). Merodea a 2,1, persigue a 4,4, oye 12 m, vida 100. `MonsterSpawner.secondPrefab`/`secondCount` (después del golem: no cambia dónde sale). F10 lo trae.
- Registro (`PlaytestLog` + `PlaytestLogger` en el MapBuilder): un archivo por Play en `P-Map/Playtest/` (fuera de git). Categorías MAPA, BUCLE, MONSTRUO (cambios de estado con `MonsterAI.Reason`, golpes con `Swung`, puertas con `DoorPushed`, daño), PERSECUCIÓN (duración, golpes, cómo acaba, primera vez que te encuentra), ATASCO (3 s sin avanzar queriendo), FOTO (cada 2 s: estado, vida, distancia recta y andando), JUGADOR, SALA, PERGAMINO, RENDIMIENTO (cada 10 s), RESUMEN (al salir de Play).
- `Editor/ExpeditionSetup.cs` (`[InitializeOnLoad]`, menú Tools → ProcGen → 13): crea hechizos, Cinder y lo añade a la escena.
- Playtest 1 (2026-12-16, log `playtest_20261216_115123`; el usuario: "los items del gremio se quedaban a media pared" y "los enemigos se han matado entre sí"). Arreglado:
  - El golpe de un monstruo ya no daña a otro monstruo (solo lo aparta).
  - Fuego: un monstruo que se quema se aparta 5 m (`FleeFire`). Antes, el daño de fuego sin jugador le hacía *investigar* el punto: el golem fue a las brasas de un brasero volcado y se quemó 8 s hasta morir.
  - Ruidos: no investiga golpes (`Impact`) a < 3 m ni de lo que él mismo empujó en los últimos 6 s (el Cinder volcaba braseros/objetos y luego investigaba sus propios golpes en bucle; con eso nunca encontró al jugador).
  - `MonsterSpawner.minDistanceFromStart` 30 m (recto, centro a centro): el golem salía a 21 m, oyó pasos a 13 m y estaba en la sala inicial a los 8 s; su golpe reventó el barril de la sala inicial (58 de daño) y el jugador murió quemado a los 12 s.
  - Cofre y salida: altura del NavMesh y caja libre de todo (paredes incluidas, `Physics.CheckBox`), 80 intentos, `Physics.SyncTransforms` antes.
  - Registro: el resumen iba a otro archivo (se cerraba en `Application.quitting` antes del resumen); etiquetas con el mapa; en una muerte por fuego dice el último golpe anterior; fuego/rayo a monstruos sumado cada 2 s; RENDIMIENTO con físicas despiertas y fuegos encendidos.
  - 7 FPS de media 10 s (y un frame de > 2 s) al hundirse el suelo de `Room_FragileMedium` (confirmado por el usuario). Causa probable: espiral de física (Maximum Allowed Timestep 0,333 = hasta ~16 pasos por frame) con ~44 trozos convexos + 17 piedrecitas + los muebles y la jaula cayendo. Arreglo: `PhysicsBudget` (Scripts/Test) pone `Time.maximumDeltaTime` 0,1 al arrancar (no se tocó Project Settings); `FragileFloor.pieceBudget` 24 y `gravelBudget` 8 (campos nuevos: valen también para los prefabs ya hechos; en la sala de 16 m² los trozos pasan de ~0,6 a ~0,8 m). El registro apunta ahora cada frame de > 0,25 s (PICO, con físicas despiertas y fuegos) y cada suelo que se hunde (SUELO). Pendiente de comprobar con el próximo registro.

## Mecanismos de la mazmorra (2026-12-16)
Petición: "no quiero progresión ni mecánicas del juego, sino mecánicas de la dungeon y lo que ocurre en ella"; el usuario aceptó la recomendación: placas + trampas, jaula con botín, agua contra fuego, madera que arde, Mimic y Sentinel. Hecho sin abrir Unity: solo compila; pendiente de probar jugando. Todo con primitivas en runtime (sin prefabs), salvo el cántaro y el Sentinel.
- `Scripts/Mechanisms/DungeonMechanics` (en el MapBuilder, `IGeneratedOrder` 62, solo en Play). Flujos `Mix(seed, 9600 / 9620 / 9640 + attempt)`:
  - `trapCount` 7 placas (`PressurePlate`): en el camino entre dos puertas de una sala o pasillo de un piso (no escaleras ni salas que se hunden), a ≥ 1,6 m de las puertas, ≥ 3 m entre placas, sin objetos encima ni suelo frágil. Peso: masa de lo que tiene física (lo agarrado no), jugador 80 kg, monstruo 250 kg; pisada con ≥ 15 kg. 25 % se disparan al levantar el pie (un objeto pesado encima la deja armada). Rearme 2,5 s.
  - Trampa de cada placa (`IMechanism`): pinchos 40 % (`SpikeTrap`, 1,8 × 1,8 m alrededor de la placa, avisan 0,35 s, 25 de daño (35 hasta el playtest 4) `DamageType.Pierce` (nuevo, al final del enum) a todo lo que tiene vida, lanzan lo suelto; escondidos no se dibujan para no asomar por el techo de abajo), dardos 30 % (`DartTrap` + `Dart` en la pared perpendicular a 2,5-7 m, a 1,1 m de alto, ráfaga de 3, 15 de daño) o fuego 30 % (`FireJet` en la pared a 1,8-4 m, a 0,9 m, avisa 0,4 s, 2,5 s de chorro con `PG_FireFx`, 20 de daño/s + en llamas 3 s, prende lo inflamable). Sin pared válida → pinchos.
  - Jaulas colgadas: 60 % con botín (`CageLoot`: copia solo visual dentro; al caer y pararse sale el objeto de verdad por un lado), 35 % con placa justo debajo y 35 % con palanca (`Lever`, F, una vez) en una pared de su sala; las dos sueltan la jaula (`CageDrop`).
  - `WaterZone` en el pilón de cada `WaterFountain` (apaga lo que entra: agachado con la antorcha, en llamas, el Cinder).
  - `BurnableWood` en puertas batientes (la hoja), cofres y mesas (no junto a fuegos del mapa): `Flammable` en el centro (prende con 2,5 s de fuego al lado; disco de contacto = lado corto + 25 cm), en llamas (`OnFire` sin daño), se ennegrece y a los 14 s se rompe en tablas: la puerta desaparece (paso abierto), el cofre suelta su contenido, la mesa deja caer lo de encima.
  - Mimics (`Scripts/Enemies/Mimic`): cofres fuera de la sala inicial con un 12 % (uno seguro si hay ≥ 4). `Mimic.HookOpen` envuelve `LootChest.OpenRequest`: al abrirlo muerde (25) al jugador más cercano, le salen dientes y lengua y pasa a `MonsterAI` (NavMeshAgent en runtime; vista 7 m/220°, persigue a 4,6, muerde 18, vida 60). Pista: con alguien a < 3,5 m la tapa "respira". Al morir suelta lo que llevaba (o algo de la tabla).
- Agua (`Scripts/Fire/Water`): `Water.Douse(centro, radio)` apaga `Flammable` (antorchas también la tuya, braseros, mechas, cuerdas, carbones), lava el aceite (`OilSpill.Douse`: celdas a consumidas), apaga enredaderas (`Vine.Douse`, solo si arde algo), quita `OnFire` y moja al Cinder (`CinderTraits.Douse`: 8 s apagado sin prender nada y 25 de daño). `WaterJar` (`PG_WaterJar`, cántaro azul de 5 kg, se rompe como la vasija: golpe ≥ 6 m/s, daño o aplastado) apaga en 1,8 m y deja un `WaterPuddle` de 1,2 m que apaga lo que entra durante 20 s. Entrada "WaterJar" del PropPlacer (copia de la de la vasija, 4 + 1 en la sala inicial).
- Sentinel (`PG_Sentinel`, variante del golem en acero con ojos rojos; `SentinelTraits`): si algún jugador lo tiene en pantalla (pecho o cabeza, margen 4 %, sin pared en medio y a menos del final de la niebla) se congela (`MonsterAI.Frozen`, nuevo: ni piensa ni anda; animación parada). Si no, corre a 6,5 (vista 10 m/160°, persigue 30 s, golpe 35, vida 200). `MonsterSpawner.extraPrefabs` (nuevo, uno de cada, después del golem y el Cinder), F11 lo trae.
- Registro: categorías nuevas TRAMPA, AGUA, FUEGO y MECANISMOS (resumen por mapa).
- `Editor/DungeonMechanicsSetup.cs` (`[InitializeOnLoad]`, menú Tools → ProcGen → 14).
- Playtest 2 (2026-12-16, `playtest_20261216_131845`, 2 min):
  - Bucle mortal: la placa hace clic (ruido 0,35) → el monstruo lo investigaba a 1 m → la volvía a pisar → pinchos. Golem y Sentinel murieron así a los 37 y 43 s en la misma placa sin buscar al jugador; el Sentinel además salió encima de una placa (la pisó en el segundo 0). Arreglos: un monstruo no investiga ningún ruido sin jugador a < 3 m de él (antes solo Impact); si una trampa (`IMechanism`) le hace daño recuerda el sitio 90 s (`MonsterAI.DangerMemory`), se aparta y no investiga ruidos sin jugador a < 3 m de él; `MonsterSpawner` aparta a los monstruos ≥ 2,5 m de las placas (`PressurePlate.All`).
  - Placas al soltar: 4 disparos del jugador, 0 daño (al saltar ya había pasado). Ahora solo pinchos, de 3 × 3 m y con 0,12 s de aviso.
  - Funcionó: pinchos al pisar (35 al jugador), dardos (al Cinder), madera ardiendo por el Cinder y por una explosión (mesa y cofre rotos a los 14 s), cántaro, Rayo (mató al Cinder: 90 de daño en 1,2 s). El Sentinel no llegó a congelarse (murió antes); Mimic, palanca y jaula con botín sin probar.
  - Dos frames de 2,4 y 3,2 s justo al salir de Play (0 físicas despiertas): seguramente el editor. El registro apunta ahora cuándo la ventana pierde el foco (FOCO); el resumen usa la hora real (salía a 0).

## Base de la mazmorra (2026-12-22)
Petición: "la base de la mazmorra: entrar a por un objeto que aparezca random; lotear objetos con bendiciones o maldiciones y pergaminos al inventario; el objeto final no va al inventario, es más grande, se lleva a mano y te hace ir más lento porque pesa; el objetivo es salir de la dungeon con o sin el objeto". Después solo se trabajará la mazmorra para que sea divertida de explorar. Hecho sin abrir Unity (petición: "no abras Unity durante todo el proceso"): compila (csc por fuera, juego y editor), pendiente de probar jugando.
- `QuestItem` rehecho: cada mapa sortea uno de 6 objetos (Ídolo de oro 30 kg ×0,55, Gran cáliz 22 kg ×0,65, Relicario 34 kg ×0,5, Busto del rey 36 kg ×0,5, Orbe arcano 20 kg ×0,65, Ánfora sellada 24 kg ×0,6), de primitivas, ~0,9-1 m, con destello. Sala al azar entre las de un piso a ≥ 60 % de los saltos de la más lejana (`Expedition.minFarShare`), en un sitio libre a ≥ 2,5 m de las puertas. Mismo flujo `Mix(seed, 9500 + attempt)` (ya no gasta tiradas en la salida).
- Llevarlo: se agarra (mantén F). Mientras: `FirstPersonController.carrySpeedMultiplier` (× la del objeto, se multiplica con la del inventario) y `carryHeavy` (sin saltar; desde el playtest 10 sí se corre). `Grabbable.handlingMass` (8 kg): la mano lo sigue como si pesara eso (si no, con 30 kg se quedaba atrás y se soltaba); para el mundo pesa lo de verdad (placas, puertas) y se lanza según su masa real.
- Quitado el cofre del gremio (`GuildChest` borrado, también `Secured`/`Deliver`). Salida (`ExpeditionExit`) = donde empiezas (petición: "que la salida sea el mismo sitio donde empiezas"): círculo que brilla en el suelo, sin collider, centrado en los puntos de aparición (radio `exitRadius` 1,8 m o lo que abarque los spawns + 0,8). Entrar en él con el objeto en brazos te saca; dentro, sin mirar nada usable, F dos veces (aviso en pantalla). Con el objeto en brazos o dejado en el círculo (+0,5 m) = encargo completado (bolsa + `questReward` 200); sin él = retirada (solo la bolsa); morir = pierdes la bolsa. HUD: objetivo y dónde está (piso), bolsa, acumulado. El pergamino de Revelación marca el objetivo con su nombre.
- Bolsa y pergaminos como estaban: `LootItem` (benditos/malditos) a `Inventory`, pergaminos a la barra.
- Test `PlayerSetup.TestInScene`: lo del Empujón pasa a hacerse con el pergamino de Luz.

## Eventos de la mazmorra (2026-12-22)
Petición (tras proponerle opciones para que la mazmorra se sienta "viva"; "este es el estilo de interacción que me gusta"): ráfaga de viento en línea recta que abre puertas y apaga antorchas y calderos (no en toda la dungeon); salas trampa ("habitaciones básicamente, donde la puerta se cierra y te encuentras con la situación": buscar una piedra en la pared que abre, mientras se inunda, avanzan pinchos o se llena de aceite con una mecha bajando por la pared), "detectables de formas sutiles, si no nunca entrarán"; gas en salas concretas con preaviso de la antorcha; altar; coger el objeto enfada a su guardián; biblioteca con más pergaminos; un monstruo que al verte de cerca grita y caen las guillotinas. "Sonidos placeholder, ni te preocupes". Hecho sin abrir Unity (petición): compila (csc por fuera), pendiente de probar jugando.
- `Scripts/Mechanisms/DungeonEvents` (orden 75, solo Play): se añade solo al MapBuilder al entrar en Play (`RuntimeInitializeOnLoadMethod`; si se quiere tocar en el inspector, añadirlo a mano). Elige salas (Room, un piso, ≥ `minHops` 2, no la inicial ni la del objetivo) con `Mix(seed, 9700 + attempt)`: 1-2 salas trampa (`trapRooms`, al azar) de tipos distintos (solo en salas sin puerta propia en sus huecos; trampas y gas separados ≥ `dangerSpacing` 4 módulos), 1 con gas, 1 altar, 1 biblioteca, guardián y Screamer (sobre `MonsterSpawner.prefab`, sin prefab propio: color por MaterialPropertyBlock). Resumen en el registro (EVENTOS). F3: ráfaga de viento ya, en el pasillo más cercano.
- `RoomArea`: caja interior de una sala en el mundo, sus puertas usadas y `WallSpot` (sitio en una pared lejos de puertas). `Motes`: partículas de cubitos (chispas, polvo, gas). `SoundFX`: sonidos de relleno generados por código (clac, chisporroteo, viento, grito, agua, piedra, campana...); para poner los de verdad, asignar el AudioClip a `SoundFX.X`.
- `WindGust`: recorre un `Corridor_Run` de punta a punta + 4 m dentro de las salas de cada lado, a 13 m/s, franja de 3,8 m. Cada 45-90 s, en un pasillo a ≤ 30 m del jugador y en su piso (`windEvery`, `windNear`). Apaga los `Flammable` (también tu antorcha, salvo agachado), abre batientes (`SwingDoor.Hit` 90), empuja lo ligero y un poco a los jugadores. Aviso ~1,5 s: sonido, chispas de los fuegos de delante y polvo.
- `TrapRoom`: al entrar 1,4 m, caen rejas (`TrapGate`) en todos los huecos (cortan también el NavMesh). `TrapButton` (piedra algo más clara en una pared, siempre con sitio libre delante y, con los pinchos, en la mitad lejana de la sala; F solo con la trampa en marcha; si no cabe, esa sala no lleva trampa) las sube y para la trampa. Tipos: inundación (45 s hasta 3,2 m, a los ~22 s te cubre; frena con `FirstPersonController.envSpeedMultiplier`, ahoga por encima de los ojos 15/s, apaga lo que queda bajo el agua; al escapar baja), pinchos (muro que avanza a 0,22 m/s hasta casi la pared de enfrente, 25 de daño cada 0,8 s; la piedra nunca está en su pared) y aceite + mecha (sale aceite de grietas cada 1,5 s, `OilJar.SpillAt`/`AddOil`; la mecha baja en 40 s y prende el suelo). La del aceite no tiene piedra (2026-12-22, petición: "jarrones con agua para apagar la mecha en vez del botón"): hay 3 cántaros (`waterJars`) y al apagar la mecha con cualquier agua se abren las puertas; si llega al suelo, se abren a los 3 s (`openAfterFire`). Es un `Flammable`: enciende antorchas y enredaderas, y apagada se puede volver a encender. Pistas sutiles: "clac clac" muy flojo cerca, arañazos y huesos junto a una pared, y según el tipo marca de humedad en las paredes, agujeros en la pared de los pinchos o manchas de aceite y la mecha.
- `GasRoom`: va por proximidad, no por tiempo (rehecho el 2026-12-22; petición: "te vas acercando y lo vas notando progresivamente en la antorcha hasta que es demasiado tarde: pasas de una distancia donde ya hace conexión con el resto del gas y explota"). Fuga en una pared, lo más lejos posible de las puertas (`Leak`; grieta y motas verdosas). `Closeness` 0 en `Outer` (se nota ya llegando a la puerta; por fuera la distancia va por la puerta) → 1 en `Core` (1,2-2,2 m). La antorcha brilla cada vez más (hasta ×1,8) y desde `sputterFrom` 0,4 chisporrotea, más cuanto más cerca; a `Core` explota toda la sala (60 en la fuga, menos lejos, + llamas). Quieto no pasa nada: se puede rodear o entrar a oscuras. Igual con cualquier fuego (antorcha tirada, madera, Cinder); una bola de fuego a < `Core` + 0,8 m o una explosión dentro también. Los fuegos del mapa de la sala empiezan apagados. Los apuntes de los playtests 3-5 sobre segundos de gas son del sistema anterior.
- `Altar`: 3 usos. F mirando al altar pone encima el objeto elegido en la bolsa (`Inventory.Selected`; también los de Avaricia: es la forma de quitárselos). Un `LootItem` quieto encima 1,5 s se consagra (una vez hasta que se quita): 55 % bendito, 45 % maldito, efecto distinto al que tenía.
- Biblioteca (`DungeonEvents.Library`): 1-3 estanterías contra las paredes (`BurnableWood`: arden y sueltan lo de encima) con `libraryScrolls` 4 pergaminos de la tabla de botín.
- `GuardianTraits`: golem dorado junto al objetivo, no se aleja > 5 m; al cogerlo ruge y persigue a quien lo lleva (40 s, no se rinde mientras lo lleve) a `angrySpeed` 2,9 m/s: más rápido que tú con el objeto (2-2,6), más lento que tú sin él (4). `ScreamerTraits` (golem pálido ×0,85, 60 de vida, golpe 10): al verte a ≤ 7 m se para 0,9 s abriendo la boca (aviso) y grita: caen las guillotinas abiertas a ≤ 30 m, se cierran las batientes a ≤ 14 m, y ruido enorme que atrae monstruos; 25 s de espera. Como solo el 4 % de las conexiones llevan guillotina (el usuario pidió menos puertas dos veces), se ponen hasta `screamerGuillotines` 3, subidas, en las puertas cercanas a su sala (`DoorPlacer.TryAddGuillotine`) sin tocar el % general; no caben donde hay un módulo encima.

## Registro de los eventos (2026-12-22)
Petición: "añade logs para cuando haga el test, puedas rectificar y pulir cosas". `Scripts/Test/EventsLogger` (orden 80; lo añade `DungeonEvents` al entrar en Play) escribe en el mismo archivo de `P-Map/Playtest/`. Al analizar un playtest, mirar en este orden:
1. `ERROR`: excepciones y errores de Unity con traza (los eventos se hicieron sin probarlos: es lo primero). Si falla la colocación, `DungeonEvents.Build` lo apunta y la partida sigue.
2. `EXPEDICIÓN`: resumen de cada mapa (resultado, minutos, módulos vistos, vida mínima, % sin antorcha, objeto: cuándo lo coge, metros y veces que se suelta; trampas, gas, viento, altar).
3. `MARCA`: lo que el usuario señaló con F4 (contexto + captura `..._marca_NN.png` al lado). Dirá "en la marca 2...".
4. `EVENTOS` (qué salió, dónde, a cuántos metros andando; «Descartado» = lo que no cupo y por qué) y `AJUSTES` (valores con los que jugó).
5. `TRAMPA`: pases por la puerta sin entrar y clacs sonados (¿pistas demasiado obvias?), estado cada 3 s, piedra a la vista frente a pulsada (¿se encuentra?, ¿da tiempo?), daño y desenlace. `GAS`: exposición máxima al salir y si llegó a chisporrotear. `VIENTO`: si le pilla y si pierde la antorcha.
6. `BUCLE`: por qué se suelta el objeto («SE ATASCA» = problema del agarre, no del jugador; `PhysicsGrabber.LastRelease`) y a qué velocidad real va. Guardián y Screamer: en MONSTRUO / PERSECUCIÓN como los demás.

## Playtest 3 (2026-12-22, `playtest_20261222_125246`, 2,2 min, semilla 1852032572)
El usuario: "sensación general bastante buena". Sin errores de Unity. Murió en la sala con gas; vio 14 de 32 módulos. Funcionaron las dos salas trampa (pinchos: sale a los 14 s; inundación: a los 18 s) y el viento (le apagó la antorcha). Arreglado (compila, pendiente de probar):
- Los 4 monstruos (Sentinel, golem, guardián y Screamer) murieron solos antes de los 71 s, sin una sola persecución: placas de pinchos (35 cada vez) y brasas de braseros que volcaban al pasar. Ahora las placas solo los notan si van a por alguien (`MonsterAI.Hunting`); rodean braseros de pie y brasas encendidas (`NavMeshObstacle` en `TippingBrazier` y `EmberGroup`; volcar un brasero les corta el paso ~10 s); tras apartarse de un fuego no hacen caso a ruidos 3 s.
- Guardián: a los 50 s estaba en otra sala. `guardHearing` 6 m y `wanderRadius` 4 hasta que se enfada.
- Gas: 91 + 27 de daño de golpe con 98 de vida (y un maldito de Fragilidad). Quitada la segunda explosión, daño 80 → 50, aviso más claro y 1 s más.
- Inundación floja (agua a 0,8 m al salir): 70 → 45 s. El clac clac no llegaba a oírse (0-1 veces antes de entrar): suena nada más acercarse y cada 2-4 s.
- Viento: salía en pasillos de 4 m o a 28 m, y se coló en la sala trampa cerrada. Prefiere pasillos ≥ 8 m y cercanos, y las rejas bajadas lo cortan (`DungeonEvents.WindReach`).
- Screamer sin guillotinas (+0): se elige la sala donde más caben (`DoorPlacer.CanAddGuillotine`).
- Registro: `EXPEDICIÓN` dice de cada monstruo si te encontró y si murió «SOLO».
- Sin probar aún: objeto final, guardián, altar, biblioteca, Screamer, sala de aceite y mecha.

## Playtest 4 (2026-12-22, `playtest_20261222_130159`, 4,4 min, 4 mapas, 3 muertes: a los 26, 97 y 122 s)
Sin errores de Unity. El usuario confirma que notó el aviso del gas en el playtest 3 (chisporroteo): dejarlo como está; en este entró dos veces y salió a tiempo. Funcionaron: aceite y mecha (salió a los 33 s con la mecha al 83 %), altar, biblioteca, Screamer (3 guillotinas, una aplastó al guardián), viento. Nunca ha llegado a coger el objeto final: muere antes. Arreglado (compila, pendiente de probar):
- FPS de 54 a 16 en la sala del aceite: 4 derrames rehaciendo su malla en cada fotograma. `OilSpill` la rehace como mucho cada 0,06-0,25 s según su tamaño y la sala para en el 55 % del suelo (`TrapRoom.oilMaxShare`). El registro da los FPS cada 3 s dentro de la trampa.
- Daño recibido 380: Listener 150, Mimic 86, pinchos de placa 70. Listener más flojo (arriba; prefab y `MonstersSetup`), mordisco del Mimic 25 → 15, pinchos 35 → 25, cada monstruo en una sala distinta (`MonsterSpawner`).
- Mimic dentro de una sala trampa: muerto a los 2 s. En ellas pasa a cofre normal. El muro de pinchos no hiere los 2 primeros segundos.
- Los braseros seguían cayendo: `MonsterAI.PushDoors` empuja a 1,8 m por delante. Merodeando ya no empuja braseros, barriles, vasijas ni el objeto del encargo (que además tiene `NavMeshObstacle` en el suelo).
- Guardián: se fue tras pasos del piso de abajo y tardó ~1 min en volver. De un piso a otro se oye como 12 m más lejos; vuelve a 3 m/s.
- Viento a ≤ 22 m (`windNear`, antes 30).
- Los picos de 1-8 s del registro coinciden con cambios de ventana (FOCO) o con generar el mapa (~1,1 s).

## Ritmo y dificultad (2026-12-22, tras el playtest 4)
El usuario: "ya me gusta que sea complejo" (no bajar más la dificultad: en pruebas revive con Intro); "los pinchos a medio pasillo por la cara" le parecen sin sentido; "me gusta que se creen situaciones, pero tampoco tienes que estar todo el rato preocupado... el ritmo es más casual, ir looteando y te vas encontrando habitaciones trampa de forma aleatoria"; "reduce un poco el % de trampas"; "si corres infinito no tiene tanta gracia"; "haz más lento el jugador". Hecho (compila, pendiente de probar):
- Sin placas sueltas (`DungeonMechanics.trapCount` 0, también en la escena). Quedan las de debajo de las jaulas colgadas. Dardos y chorro de fuego ya no salen (código intacto, por si sirven en una situación con sentido).
- 1-2 salas trampa por mapa y al menos una sala tranquila entre dos peligrosas.
- Jugador 3,2 andando / 5,4 corriendo / 1,6 agachado (antes 4 / 7 / 2). Todos los monstruos ×0,8 (`MonsterAI.SpeedScale`) para conservar la relación. Con el objeto en brazos, casi como antes en m/s (2-2,4: multiplicadores ×0,62-0,75). Las cifras de velocidad de monstruos de otros apartados son sin el ×0,8. `GameplaySetup.PlayTest` y `MonstersSetup.PlayTest` no se han vuelto a pasar con esto.
- El registro apunta el % de tiempo corriendo y las veces que se agota.

## Agua y fuego (2026-12-22)
Petición: "que estas físicas interaccionen todas entre sí. Mecha encendida = fuego. Agua → apaga fuego", también con "hechizo de agua". Regla: todo fuego es `Flammable`, `OilSpill`, `Vine` u `OnFire`; toda agua llama a `Water.Douse(centro, radio)` o `Water.Flood(caja, altura)`, sin casos especiales. `Water.Douse` apaga también las bolas de fuego en vuelo.
- Pergamino de Agua (`WaterSpell` / `WaterJet`; "sí, créalo"): chorro de 3 s con caída (~10 m), sin daño; moja 0,8 m donde da y 0,35 m a lo largo (desde 1,5 m, para no apagar siempre tu antorcha; pegado a una pared sí), empuja muy poco y deja charcos de 10 s. `SP_Water`, `M_SpellWater`, `PG_Scroll_Water` (cinta azul) y su entrada en el botín (peso 10) los crean `ExpeditionSetup` y `LootSetup` al abrir Unity; F8 también lo da. Hecho sin abrir Unity: comprobar que se crean.
- `Water.Flood` (sala que se inunda): bajo el agua se apaga todo (antes solo los `Flammable`): aceite, enredaderas, quien esté en llamas, el Cinder y las bolas de fuego.
- El charco de un cántaro roto en alto (contra una pared) cae al suelo; antes se quedaba en el aire o a la altura del propio cántaro.

## Muebles para registrar (2026-12-22)
Petición: "más cofres sin items en las salas, que el jugador tenga que buscar un poco; algunos juntos u otro tipo de muebles que lo contengan". Compila (csc por fuera), pendiente de probar jugando.
- `DungeonEvents.Furnish` (flujo `Mix(seed, 9800 + attempt)`; después de elegir las salas especiales, que así no pierden sitio; no en la inicial, la biblioteca ni las salas trampa). Cada sala saca un carácter: casi vacía (`bareRooms` 15 %), normal o almacén (`storeRooms` 25 %). Coloca con `PropPlacer.PlaceOne`: mismas reglas de pared, puertas y paso libre.
- Cofres casi siempre vacíos (`extraChestChance` 15 %; los del mapa siguen al 40 %), a veces 2-3 juntos; no son Mimics. Cajas (`Furniture.crate`, 15 %): se rompen con la espada, lanzándolas (≥ 5 m/s) o con una explosión; a veces dos juntas o apiladas. Cómoda con 3 cajones (10 % cada uno) y armario de dos puertas (30 %): se abren con F (`SearchSpot`); lo de dentro se coge como en el cofre. Abrir hace algo de ruido.
- Plantillas de primitivas en runtime (`Furniture.Templates`). Con física y de madera: arden (`DungeonMechanics.AddWood`) y sueltan lo que llevaban.
- Registro: REGISTRO (cada cosa que se abre) y, en EXPEDICIÓN, cuántas, cuántas con algo y por minuto: para ajustar las probabilidades.

## Llaves, secretos, tres monstruos, hielo y caídas (2026-12-22)
Tras proponerle lo que quedaba del documento: "empieza con lo que quieras, dale gas a todo". Compila (csc por fuera), sin abrir Unity y sin jugar: todo pendiente de probar.
- Salas selladas (`SealedDoor`; `DungeonEvents.Seal`): por mapa, una con llave y una secreta, elegidas entre las que se pueden cerrar sin cortar el resto del mapa (`CanSeal`: a todo lo demás se llega andando, sin contar caídas por agujeros), sin puertas propias ni monstruos dentro. Todas sus puertas se abren a la vez. Dentro: pedestal con un objeto valioso bendito y 3 cofres llenos (`Treasure`).
  - Llave: puerta de hierro. `KeyItem` (contador `Held`, no ocupa bolsa), escondida en un cajón, armario o caja vacíos de otra sala (`HideKey`).
  - Secreta: pared falsa con el material de la pared de al lado que tapa hueco y marco (sobresale ~7 cm). Pistas: polvo que cae, suena hueca con la espada, un pasillo que no lleva a nada. Se abre con una piedra suelta cercana (`HiddenStone`). El mapa (Tab) no dibuja su hueco hasta abrirla (`DungeonMap.HiddenDoors`).
  - Las dos se rompen con una explosión o si el Brutus se estrella contra ellas.
- Especiales sobre el golem en runtime, 2 al azar por mapa (`specialMonsters`) entre Screamer, Brutus, Dozer y Boomer. `MonsterSpawner.randomTotal` baja de 2 a 1 (también en la escena): siguen siendo 4 por mapa con el guardián. F12 los trae de uno en uno.
  - Brutus: bufa 1 s y carga recto (9,5 m/s, hasta 15 m): 35 de daño y al suelo, rompe cajas, aparta muebles; contra una pared, aturdido 2,6 s.
  - Dozer: anda dormido y ronca. El ruido cerca le acumula `Stir`; a medias gruñe (aviso), a tope despierta: 5,9 m/s y golpe de 40. Agachado no haces ruido. Se vuelve a dormir.
  - Boomer: se hincha 1 s y suelta una onda de 7 m (< 3,6 m te tira): vuelca braseros, rompe vasijas, mueve cajas. Otra al morir.
- Caídas: `FirstPersonController.KnockDown` (1,3 s en el suelo; `IsDown`, `CanAct`): cualquier `Push` ≥ 9 m/s (explosión cercana, Brutus, Boomer).
- Pergamino de Hielo (`FreezeSpell`): cono de 9 m; congela monstruos 6 s (`MonsterAI.Freeze`; el fuego los descongela), apaga fuegos (también la mecha) y para 15 s el agua de la inundación. Assets y prefab, al abrir Unity (como el de Agua).
- Registro: SELLADA; en EXPEDICIÓN, salas selladas, cuándo aparece la llave y caídas.
- Del documento, aún sin hacer en la parte de la mazmorra: Grudge, Doppel (con el online), apertura, telequinesis, levitación, polimorfia, petrificación, invisibilidad; ropa que se quema.

## Playtest 5 (2026-12-22, `playtest_20261222_150939`, 11,4 min, 5 mapas)
Sin errores de Unity, ~115 FPS. Partidas de 2,8-4,6 min y hasta 25 de 34 módulos (antes 0,4-2). Funcionaron: llave (encontrada en 3 de 3, sala abierta 2 veces), muebles (4-5,5 por minuto, ~40 % con algo contando los del tesoro), altar, agua, hielo, Boomer, gas. Primera vez que coge el objeto final (con 28 de vida: el guardián le mató). Pidió: "rayo no afecta a agua" e "intro no revive en el sitio". Arreglado (compila, pendiente de probar):
- Rayo + agua (`Electric.Conduct`): inundación, charcos y fuentes conducen; 70 % del daño a los monstruos (paralizados 0,6 s: `MonsterAI.Stun`), 40 % al jugador si está dentro. Un monstruo mojado (`WetUntil`, 6 s) recibe ×1,5. El agua helada no conduce.
- Morir en pruebas: Intro levanta en el sitio con la bolsa y 3 s sin daño; la expedición sigue (antes `Expedition` generaba otro mapa con la misma tecla). F5 = mapa nuevo.
- Lo mojado no vuelve a prender en 8 s (antorchas, 1,5): un cofre entre un charco y un fuego se encendía y apagaba 20 veces en 5 s (`Flammable.Wet`).
- Viento: apagó a través de la pared la mecha de una sala cerrada; ahora tiene que verse desde el centro de la ráfaga.
- Se ahogó con la piedra delante 15 s: ahora tiene una rendija oscura, se apunta mejor y a los 6 s suelta polvo y hace clic.
- Salió de la mazmorra sin querer a los 4 s (F dos veces al coger algo): hay que haberse alejado y mantener F 1,2 s.
- Registro: muertes, segundos junto a la pared falsa (en 3 mapas no encontró ninguna; aún no se sabe si pasó cerca).
- Aún sin ver: sala secreta, Brutus, Dozer despertado por ruido, volver con el objeto.

## Ocultación (2026-12-22, `Scripts/Stealth`)
Petición: "no existe mecánica de ocultación, ni por los elementos del mapa (meterte debajo de una mesa) ni por parte de los enemigos (que les cueste más detectarte o te pierdan de vista)"; pegó una especificación basada en R.E.P.O. (valores de la comunidad, no oficiales). Compila (csc por fuera), sin jugar. Sustituye a lo que otros apartados dicen de la vista (cono de 3 m, detección al instante).
- Detección progresiva (`MonsterAI.Sense`, 10 veces/s, un acumulador por jugador): 5 rayos al cuerpo × postura × luz × distancia × sensibilidad × lo que tape el escondite; con contacto real, 20 s como mucho. 25 % → `Suspicious` (gruñe, se para y mira), 60 % → va a mirar, 100 % → persigue. Se olvida 0,25/s.
- Posturas (`StealthSettings`; de pie / agachado / tumbado / escondido): alcance ×1 / 0,8 / 0,6 / 0,4; 1 / 2,5 / 3,5 / 5 s; proximidad 3,5 / 2 / 1,4 / 0,8 m (la de escondido es menor que los 2 m de la referencia: si no, quien pasa al lado siempre te encuentra; por la espalda ×0,6). Luz: oscuridad ×0,15 … luz ×1, antorcha propia ×1,3 y además anula casi toda la ventaja de la postura.
- `PlayerVisibility` (se añade solo al jugador): postura, escondite, luz (luces encendidas de la escena con rayo; ojo online: `MapCulling` apaga las lejanas a la cámara local) y aviso en pantalla. Golpear o usar un pergamino rompe el escondite 1,5 s.
- Memoria: persigue hasta donde te vio u oyó, nunca a tu posición real (salvo el guardián mientras llevas el objeto, a propósito). Al perderte, `Search` (8-14 s) y, con `inspectChance`, `Inspect` de los escondites a < 8 m (se asoma 1,3 s). Si te ve meterte (o te vio hace < 0,8 s) sabe dónde estás. Ruido dentro de un escondite: va a mirarlo.
- Sentidos por monstruo: `PerceptionProfile` (`Resources/Stealth/PP_*`; los crea `Editor/StealthSetup` al abrir Unity, y si faltan valen los del código). El radio de oído y los tiempos de persecución siguen en `MonsterAI`; la vista del Dozer, en `DozerTraits`.
- Tumbarse: C, o agachado andando contra un hueco bajo (se tumba solo); C, espacio o Shift lo quitan. 0,5 m de alto, 0,9 m/s. Escondites (`HidingSpot`): mesas, cama y armario grande (`Closet`: F entra, F abre). `DungeonEvents.hidingRooms` 55 % de las salas, además de las mesas. Son de madera: con la antorcha encendida dentro acaban ardiendo.
- Ruido: andar 0,4 y correr 0,85 (× el oído de cada uno, 15 m: ~6 y ~13 m; antes 15 los dos); con pared en medio, menos. Agachado sigue sin hacer ruido.
- V: vista de sentidos (conos, oído, rayos, última posición conocida, % de detección). Registro: OCULTACIÓN y su línea en EXPEDICIÓN.
- Pendiente: probar jugando (alcances, si esconderse es demasiado fácil, si caben bien camas y armarios, meterse bajo la mesa); voz por proximidad (con el online); las pruebas en Play de `GameplaySetup` y `MonstersSetup` no se han vuelto a pasar.

## Movimiento del jugador (2026-12-22)
Petición: "quiero que lo dejes de PUTA MADRE, que sea como en R.E.P.O., que me dé la sensación de que el personaje soy yo... basta de movimiento robótico, notar el movimiento en mi cuerpo". La versión del 2026-12-18 (3,4 pasitos/s, balanceo de seno perfecto, las dos manos iguales) no le gustó: no volver a eso. Compila y simulado en consola; pendiente de probar jugando.
- `Scripts/Player/BodyMotion`: el cuerpo. C# sin llamadas al motor (solo `Vector3`/`Mathf`), así se simula fuera de Unity (30/60/144 FPS dan lo mismo: muelles a ≤ 1/240 s). `FirstPersonController.Feel` le pasa lo que ha pasado de verdad (velocidad real, no la tecla) y aplica `HeadPosition` / `HeadEuler` / `EyeDrop` a la cámara.
  - Pisadas: zancada 0,75 + 0,24·v m (~2 pasos/s andando, ~2,5 corriendo); la cabeza cae al apoyar, el peso va de una pierna a otra, cada paso sale ±16 % distinto y un pie pisa algo más fuerte. Al parar, el pie termina su paso (nunca saltar la fase con `_gait` > 0: se ve un tirón).
  - Inercia al arrancar, frenar, girar y chocar; piernas que absorben aterrizajes, escalones y el agacharse; respiración (solo movimiento, sin sonido) que se agita al cansarse. La mirada compensa el balanceo: lo del centro casi no se mueve.
  - Manos (`ViewSway.Get(lado, suelta)`): cada brazo al revés que su pierna, con retraso al mirar; sujetas al alzar la antorcha o dar un espadazo.
- Control: `BodyMotion.Accelerate` (90 % de la velocidad andando en 0,2 s, corriendo 0,4 s; frena en 0,25 s; en el aire conserva el impulso). Atrás ×0,82, de lado ×0,94. Salto con margen (`jumpGrace` 0,12 s), corto si se suelta Espacio, la caída pesa ×1,25; aterrizar frena algo. Contra una pared se pierde la carrera.
- Deslizarse: Ctrl corriendo (~2,8 m, 8 de stamina, `slideDrag` 0 lo quita). Hace ruido como correr.
- Peso en las manos (`PhysicsGrabber.HeldWeight`, 5-35 kg): cuesta girarse, arrancar y frenar, y se pisa más fuerte. Lo agarrado se interpola (antes temblaba).
- `cameraMotion` (0-1,5) en el jugador: intensidad; bajarlo si marea. FOV +6 corriendo (`runFov`).
- Eventos: `Footstep(pie, fuerza)`, `Landed`, `Breathed`, `SlideStarted`. `Kick(arriba, derecha)`: golpe de cámara.

## Sonido (2026-12-18)
Petición: "sí, el sonido" (no había ni un sonido). Hecho sin abrir Unity: solo compila; pendiente de oírlo jugando. Muestras en `P-Map/Playtest/sonidos/` (fuera de git): un WAV por sonido y `_demo_reel.wav` con todos.
- `Scripts/Audio/SfxSynth.cs`: efectos sintetizados en C# puro (sin Unity; se prueba en consola), mono 44,1 kHz, 1-5 variantes por sonido (no repite la misma dos veces seguidas), deterministas. `SfxId` (añadir siempre al final): pasos (normal, agachado, aterrizaje), pasos de monstruo, espadazo y golpe, impacto, metal, explosión, encendido, bucles de fuego y de mecha, placa, pinchos, dardo, chorro de fuego, palanca, puerta (crujido y golpe), manivela, cuerda, cofre, monedas, coger, vasija rota, chapoteo, siseo, suelo que se hunde, gruñido / rugido / dolor / muerte, mordisco, daño al jugador, hechizos (lanzar, rayo, campanilla), ambiente (zumbido en bucle, gotas con eco, retumbos, cadenas, viento). Todo pasa al final por un filtro 35 Hz-11 kHz. Generar todos: ~1 s, en otro hilo al empezar.
- `DungeonAudio` (se crea solo al entrar en Play con `RuntimeInitializeOnLoadMethod`; la escena no se toca; `DungeonAudio.AutoCreate = false` lo quita): 28 voces 3D con caída propia (`maxDistance` 30 m; explosiones 70), oclusión (una pared fija entre el sonido y la cámara → filtro a 900 Hz y ×0,5), reverberación `Stoneroom` en el AudioListener, volúmenes `master` / `effects` / `ambience` / `footsteps`. API: `DungeonAudio.Play(id, pos, ...)` y `Play2D`.
  - Escucha lo que ya existía: `Noise.Heard` (suena según quién lo emite: placa (al pisar y más grave al soltar), pinchos (tras su aviso), dardos (ráfaga de 3), chorro, palanca, cántaro, guillotina al caer, Mimic, Snuffer), `Hazards.Exploded`, `Flammable.BurningChanged` (encendidos; si se encienden más de 3 en un frame es el mapa generándose y no suenan), `OnFire`, `FragileFloor.AnyBroken`, `HangingCage.AnyDropped`, `LootChest.Opened`, `LootItem.PickedUp` (oro = monedas), `HandSword.HitDone`, `SpellBar.Casted` (sonido por hechizo; el rayo dura lo que el hechizo), la `Health` del jugador y, de cada monstruo, `StateChanged` (rugido al perseguir, gruñido al investigar o rendirse, muerte), `Swung` y su `Health`.
  - Pasos: `FirstPersonController.Footstep` (justo al pisar, al ritmo del balanceo de cámara; agachado suena más suave, corriendo más fuerte) y `Landed`. `PlayerNoise` (ruido para monstruos) no se tocó.
  - Eventos nuevos (mínimos): `ImpactNoise.Bumped` (desde `soundSpeed` 0,9 m/s, aparte del ruido para monstruos; tono según la masa, jaulas = metal, oro = monedas), `OilJar.AnyBroken`, `Water.Doused`.
  - Sin evento, mirando cada frame: puertas batientes (crujido según la velocidad de giro, golpe al pararse de golpe o al cerrarse), guillotinas (cuerda y cadenas al empezar a caer, carraca mientras sube con la manivela), pasos de monstruo por distancia recorrida (zancada según su escala; el Sentinel congelado no suena), gruñidos sueltos al merodear.
  - Fuego: los 6 fuegos más cercanos a < 16 m crepitan en bucle (brasero fuerte, antorcha de pared flojo, la de la mano más flojo; aceite, enredaderas, carbones y lo que está en llamas); la mecha del barril sisea.
  - Tono por monstruo: Gloom agudo, Sentinel grave, Mimic muy agudo, el resto según su escala.
  - Ambiente: zumbido grave en bucle y cada 3-9 s una gota (55 %), retumbo, cadenas lejanas o viento.
  - Durante 1,5 s tras generarse un mapa no suenan encendidos, golpes ni puertas (todo se asienta).
- Grabaciones de verdad: `SfxLibrary` (Tools → ProcGen → 17 crea `Assets/Resources/SfxLibrary.asset` con un hueco por sonido; los vacíos siguen sintetizados; volumen por sonido). Tools → ProcGen → 18 exporta los sintetizados a `Assets/Audio/Synth` como WAV.
- 2026-12-22: la actualización de los eventos trajo además `Mechanisms/SoundFX` (sonidos de relleno propios): conviven dos sistemas, sin unificar. Añadido `Slide` (`BreathIn`/`BreathOut` ya no suenan: el usuario lo odió) (ver «Movimiento del jugador»); la fuerza de cada pisada decide su volumen.
- Pendiente: oírlo jugando y ajustar volúmenes; madera que se rompe (`BurnableWood`), botín que se suelta de la bolsa, interfaz (barra de hechizos, bolsa).

## Luz, materiales, enemigos, viento, bolsa y mano (2026-12-22, tras el playtest 6 `playtest_20261222_222234`)
Queja: respiración "horriblemente molesta"; "los enemigos al ser todos iguales no sé cuál es cuál"; los vientos "random y sin sentido, tienen que salir de algún sitio lógico, igual que el gas (trampas antiguas averiadas)"; "casi no puedes llevar items"; "no se ve el poder que vas a lanzar en la mano"; "la luz de las antorchas y del poder es casi inútil... una pequeña fuente de luz en un sitio tan oscuro se tendría que notar más"; "si una mesa es madera y la madera quema, ¿por qué un cofre no?". Hecho sin abrir Unity: compila; pendiente de probar jugando. Lo de aquí sustituye a lo que digan otros apartados.
- Respiración: quitada (el evento `Breathed` sigue, sin sonido). No volver a ponerla.
- Luz (`Visibility/RoomGlow`, se añade solo): lo que rebota. Cada sala o tramo de pasillo de 9 m con algo ardiendo lleva una luz más, alta, con sombras, según lo que arde y el tamaño (máx. 8). Los techos van en la capa de luz 2 para que no salga un foco blanco. Antorcha en mano 6/18 m, pared 3,5/14, brasero 6/18, lámpara 5/16, orbe 5/16; ambiente 0,018 (más oscuro); niebla hasta 31 m. La causa de "la antorcha no sirve": `TorchFlame` la bajaba casi a cero junto a suelo y paredes (`maxSurfaceLight` 2 → `surfaceLight` 5, y nunca por debajo de `minDim` 0,35). `PlayerVisibility` mide la luz en escala logarítmica.
- Materiales (`Fire/Matter`): de qué es un objeto lo dice el nombre del material que más ocupa (`Names`), y lo que hace, la tabla `Get`: arder, romperse, conducir, ruido. Regla: nunca decidirlo por objeto. Un mueble nuevo solo necesita el material adecuado; un material nuevo, su nombre en la tabla.
  - Madera, tela, papel y plantas arden (`BurnableWood`, lo pone `Matter.Apply`): puertas, cofres, mesas, camas, armarios, cajas, estanterías, pergaminos y báculo, también junto a fuegos del mapa (esos no los prenden: `Flammable.harmless`; cualquier otro sí). Única excepción: el objeto del encargo.
  - El contacto se mide a la caja del objeto (`contactBox`), no al centro: a un cofre no se llegaba con la antorcha. Alzar la antorcha (clic derecho) contra él lo toca y prende en ~1,2 s; pasar al lado, no.
  - Los muebles de madera se rompen a golpes (70 de vida; puertas 140) y sueltan lo que llevan. El Mimic se despierta si le pegas o le quemas, y el fuego le hace daño.
  - Metal (jaula, reja, Sentinel, guardián): conduce el rayo a lo que lo toca. Cada material suena y hace ruido a lo suyo.
- Enemigos (`Enemies/MonsterLook`, lo pone `MonsterRig` en Start según `MonsterAI.KindName`): mismo golem, vestido con piezas en sus huesos, proporciones, color y ojos que brillan (se apagan al morir; el Dozer, dormido). Golem peñascos; guardián dorado con corona y disco; Cinder púas al rojo; Sentinel yelmo, escudo y lanza; Gloom manto negro flotante; Snuffer apagavelas; Listener orejas enormes sin ojos; Screamer cabeza-boca con pelo; Brutus toro; Dozer gorro de dormir; Boomer bola con grietas verdes. Medidas en metros sobre el golem de 2 m. Se previsualizó en Blender con el FBX.
- Viento (`Mechanisms/WindVent`): solo sale de respiraderos rotos fijos (`windVents` 3), en la pared de una sala enfrente de un pasillo sin puerta en ese lado. Trapos que ondean, polvo y silbido; coge aire 2,2 s y sopla siempre en la misma línea, cada 22-34 s fijos. Los fuegos de su camino empiezan apagados. F3 hace soplar el más cercano. Quitadas las ráfagas al azar (`windEvery`).
- Gas: sale de la tubería rajada de un lanzallamas viejo (`GasRoom.OldTrap`: tubería oxidada, boquilla colgando, placa rota, hollín, huesos; se oye sisear). La mecánica no cambia.
- Bolsa: 40 huecos (12), < 0,45 m ocupa 1, < 0,8 = 2, < 1,1 = 3, más = 4; cómodo hasta 15 kg (6) y 2 % por kg.
- Mano (`Player/HandScroll`, se añade solo a la barra): el pergamino elegido se ve abierto en la mano izquierda con su dibujo brillando; la espada baja. Nombre en color sobre la barra. Al gastar el último de un tipo se vuelve a la espada (antes quedaba elegido el de al lado).

## Playtest 7 (2026-12-23, `playtest_20261223_001100`, 16,3 min, 2 mapas, 6 muertes)
Sin errores de Unity. Primera vez que saca el objeto (encargo completado en 6,4 min). Llave y salas selladas, muebles, bolsa, materiales, gas y esconderse funcionan. Las dos marcas eran el Sentinel parado. Arreglado (compila con csc por fuera, pendiente de probar jugando):
- Los monstruos se veían casi negros: el contorno (`M_GolemOutline`) se dibujaba con `_Cull` 1 y, como la malla ya viene invertida, tapaba el cuerpo entero. Desde siempre: los colores de cada monstruo no se habían visto nunca. Ahora `_Cull` 2 (material y `GameplaySetup`).
- Atascos de minutos (Dozer, Screamer, guardián): `HidingSpot` ponía un obstáculo que no recortaba el NavMesh. Ahora recorta, y `MonsterAI.Unstick` actúa a los 1,5 s sin avanzar: aparta muebles, deja 2 s de esquivar a otros y, si sigue igual y no caza, cambia de destino. Efecto a vigilar: un mueble en un paso estrecho puede cortar el camino a un monstruo.
- Sentinel: quien está escondido no lo para; parado, espadazos y golpes le entran al 30 % y se suelta 1,8 s (cada 6 s como mucho).
- Golpes de objetos junto a un monstruo o empujados por cualquiera de ellos: ninguno los investiga (se juntaban tres en la misma sala).
- Objeto del encargo: se soltaba con un roce. Ahora tiene que estar 0,8 s a > 1,6 m de la mano (`breakTime`), y mientras tira hacia arriba.
- Hielo: basta con pillar una parte del cuerpo, y a < 2,4 m por delante siempre acierta (fallaba a 1 m).
- Antorcha sin alzar: prende muebles 10 veces más despacio (~12 s; antes 1 s al esconderse con ella). Alzada, igual que antes.
- Tumbado no podías levantarte con un monstruo pegado: ya no cuentan como techo.
- Sombras: las luces creadas en Play nacían a 1024 y desbordaban el atlas (1400 avisos). `RoomGlow.LowShadows` las pasa a 256.
- El aviso de escondido sube por encima del nombre del pergamino; pergamino más claro; la espada bajada no se dibuja.

## Playtest 8 (2026-12-23, `playtest_20261223_100515`): manos, gas, viento, monstruos y bolsa
Compilado por fuera; sin probar jugando todavía.
- Manos: ver «Playtest 9» (el antorchazo de esta tanda se quitó). La antorcha se tapa (`HandTorch.Ember`) agachado, tumbado, en un armario cerrado o con R: casi no alumbra, no delata, no prende ni explota el gas. Sin apretarla no prende muebles (`FireSystem.Expose`), aceite y mechas sí. `SpellBar.swordMode` (casilla en la cámara) vuelve al reparto con espada; el test de `PlayerSetup` la usa. Las posiciones de la escena son de la mano de antes: se ponen en espejo por código (`HandTorch.Mirror`).
- Antorchas de pared (petición): F las coge tal como estén; si la tuya está apagada, se cambian. Sin collider: `WallTorch.Aimed`. El objeto que sale es `TorchPlacer.looseTorchPrefab`.
- Braseros (petición: "sube un 20 % la chance de braseros encendidos"): ya salían siempre encendidos, así que hay más: `extraBrazierChance` 0,6 = de 3 a 3,6 por mapa. Las lámparas de techo encendidas pasan del 50 % al 60 % (`ChandelierPlacer.litShare`, antes `litChance`; renombrado para que la escena no mantenga el 0,5).
- Gas: ya no va por distancia a la fuga. Se nota desde medio camino a la siguiente sala (`GasRoom.FindWays`, por los pasillos, 4-9 m) y explota con cualquier llama dentro. Se desactiva con la válvula roja de la tubería (`GasValve`, mantener F 2,5 s; el gas tarda 4 s en irse) entrando con la antorcha tapada, o volándola desde fuera.
- Viento: el respiradero sopla siempre en sus primeros 7 m (`WindVent.draft`): apaga la antorcha en 0,6 s; agachado aguanta. Las ráfagas, igual que antes.
- Monstruos (queja: "hay mucho enemigo y no sé ni qué hacen"): por mapa, el guardián y uno solo; 45 % de que sea un especial en vez de uno del spawner (`DungeonEvents.specialShare`). `MonsterCards`: ficha con qué hace y cómo tratarlo la primera vez que ves cada tipo.
- Bolsa (`UI/BagScreen`, con `Inventory` solo como datos y reglas): cuadrícula con iconos, montones, detalle, efectos, ordenar, arrastrar, soltar. Sin pergaminos ni pociones: van en la barra de acción.
  - El proyecto usa solo el Input System nuevo: `OnGUI` no recibe clics. Las pantallas leen el ratón en Update. `FirstPersonController.UiOpen` evita que un clic recapture el ratón.
  - Iconos: `UI/IconPainter`, dibujados por código (C# puro, se puede sacar a PNG por fuera); `ItemIcons.Overrides` para poner imágenes.
  - `UI/Ui`: piezas comunes y escala. `Ui.Size` (1,18) agranda toda la interfaz; los textos sueltos usan `Ui.Font`.

## Playtest 9 (2026-12-23, `playtest_20261223_104002`): preparar, quemar y lanzar
Elegido por el usuario entre tres propuestas. Compilado por fuera; sin probar jugando todavía.
- Mano derecha vacía por defecto. Mantener clic derecho saca lo elegido (`SpellBar.Drawn`), soltar lo guarda gratis, y clic izquierdo con ello en la mano lo usa. Un clic suelto nunca gasta nada (la queja: "los presiono sin querer").
- El pergamino se quema para soltar su poder (`Spell.NeedsFire`; Luz no, para poder salir de la oscuridad). Petición: "una antorcha o fuente de fuego muy cerca, que no se queme solo; animación de la antorcha acercándose, no vale usarla para otra cosa mientras".
  - Fuego: tu antorcha encendida (tapada se destapa mientras) u otro a ≤ `fireReach` 1,4 m y delante. Llega en `touchTime` 0,3 s y arde `UseTime` 0,45 s. Si se apaga a medias, no se gasta.
  - La llama va al papel con `TorchMarker.PoseHand` (`HandTorch.Feeding`, `HandScroll.BurnAt`). Con otro fuego, es el papel el que va hacia él.
- Pociones: `PotionSpell`, en la misma barra, no en la bolsa. Se beben en 0,75 s, sin ruido y sin fuego. No se venden ni salen benditas o malditas.
- Barra: los huecos no se corren al gastarse; el elegido se queda vacío (mano vacía).
- Antorcha: sin golpes. Mantener clic izquierdo la aprieta (`SpellBar.TorchPress`): pinta, quema muebles, hace sonar hueca la pared falsa (`SealedDoor.Tap`) y a un monstruo lo quema 1,2 s y lo espanta, cada 7 s (`TorchMarker.Scorch`). Los muebles ya no se rompen a golpes.
- Oscuridad: `TorchLighting.darkLighting` 0,09 solo cuando al jugador no le llega ninguna fuente de luz (`PlayerVisibility.Light`), en 1,5 s. Con luz sigue `ambientLighting` 0,018. Ojo: el usuario se refería SOLO a sin luz.

## Playtest 10 (2026-12-23, `playtest_20261223_112241`): monstruos, tesoro, stamina y aire
- **Bodyblock**: `Scripts/Player/BodySlip` (se añade solo; lo usa `FirstPersonController` antes de `Move`). El `CharacterController` ya no choca con los monstruos (`Physics.IgnoreCollision`, se repite cada 0,2 s): el paso se desvía por el lado donde cabes y el monstruo cede; si no cabes por ninguno (esquina, puerta), pasas apretado a ×0,55. Los colliders siguen para rayos, hechizos y aire.
- **Monstruos**: el Boomer ya no sale (el código sigue). `DungeonEvents.specialShare` 0,8: Brutus o Dozer; si no, uno del `MonsterSpawner` (nunca en la sala del tesoro). Guardián, Brutus y Dozer a ≥ `treasureDistance` 26 m andando del tesoro (`GuardRoom`, mejor si no es paso obligado). Al coger el objeto el guardián va a la sala y cada 11 s (`trailEvery`) nota por dónde vas; ya no lo sabe siempre. Brutus: `OpenLane` (los muebles no le impiden cargar) y `smashDamage` 400 (rompe también puertas de madera).
- **Sala del tesoro**: módulo `Room_Treasure` 20×20 con cuatro columnas (tags Room, Treasure; `DungeonModulesSetup.BuildTreasure`; se añade solo si falta). Una por mapa: `DungeonPlanner.PlanTreasure`, en un nudo de los más lejanos, nunca pie ni final de escalera. 400 semillas: siempre sale y el mapa es válido al primer intento. `Mechanisms/TreasureRoom` monta en `Built` (antes del NavMesh) estrado, altar, retablo y dos braseros encendidos contra una pared sin puerta, y reserva el sitio hasta que `DungeonEvents` acaba (`Release`). Para medir distancias al tesoro, `Approach` (a la tapa del altar no se llega andando).
- **Objeto en brazos**: se corre a × `carrySpeed` (3,3-4 m/s), sin saltar ni deslizarse (`carryHeavy`). El guardián enfadado va a 2,6: más que tú andando, menos que corriendo. En brazos no choca con quien lo lleva y sigue su velocidad (si no, al correr se quedaba atrás y frenaba).
- **Stamina**: sin estado de agotado. `RegenRate` exponencial entre `regenEmpty` 2,5/s y `regenFull` 25/s: de 0 a la mitad 12 s, de la mitad a llena 3,7 s. Si se vacía con Shift pulsado hay que volver a pulsarlo.
- **Aire**: `Mechanisms/Airflow`: rayos desde la llama hacia el viento; si algo los tapa a ≤ 2,5 m (tu cuerpo, puerta, mueble, monstruo), aguanta. Lo usan `WindVent` y `WindGust` para todos los fuegos; agacharse ya no protege por sí solo. Regla del usuario: calcular la colisión, no programar "aire = apaga antorcha".
- Probado en Play en una copia del proyecto (fuera del repo) con teclado simulado: 0 fallos. Sin jugar a mano.

## Hacia abajo, puertas con corriente y suelo que cede (2026-12-23, después del playtest 10)
- **Mazmorra hacia abajo** (petición: "siempre una entrada con unas escaleras que bajen al primer piso, monstruos a partir del segundo, cada piso más, y el objeto en el nivel bajo"). `GenerationSettings.depth` 3 (pisos sin contar la entrada) y `entrance` true; `floors` ya no se guarda: es una propiedad con los niveles en total (ponerla a 1 = un piso sin entrada). En `DungeonPlanner` `f` es la profundidad (0 = entrada) y `WorldY(f)` la altura real (`cell.y` sigue ≥ 0, la entrada es la más alta). Para saber el piso de un módulo: `Layout.Depth(m)` / `MaxDepth()`, nunca `cell.y`. Lo que más arriba habla de "piso 0 = inicial" o "piso de arriba" es de antes de esto.
  - La entrada es una sala sola con una escalera. Sala del tesoro siempre en el piso más bajo. 400 semillas: todas válidas al primer intento y deterministas; salas por nivel 1 / 4,6 / 6,1 / 5,3 (mínimo 3).
- **Monstruos por piso**: `MonsterSpawner.firstFloor` 2 y `morePerFloor` 1 (piso 2: 1; piso 3: 2; el guardián cuenta en el suyo). `DungeonEvents.FloorMonsters` cambia los que tocan por Brutus/Dozer y los reparte lejos del tesoro. `randomTotal` y `specialMonsters` solo mandan en mapas de un piso. En los pisos sin monstruos tampoco hay Mimics.
- **Ronda** (petición: "hacen un roam un poco raro"): `Enemies/RoamMap` (salas y vecinas por pasillos del mismo piso). `MonsterAI.Patrol`: a la sala vecina a la que hace más que no va, a un punto despejado; siempre en su piso (si acaba en otro, vuelve). Con `wanderRadius` < 15 (guardián, Dozer), `RoamNear`: por su zona. En los giros cerrados frena; parado mira hacia los lados con espacio (`LookAround`) en vez de girar como una peonza.
- **Corriente en puertas** (petición: "lo imaginaba más al abrir una puerta... una ráfaga breve"): `Mechanisms/DoorDraft` en el 70 % de las puertas batientes (`draftyDoors`, al menos una). Al abrirse, 1 s de aire a través del hueco, siempre en el mismo sentido; apaga las llamas en las que choca (`Airflow`) en 0,35 s. Avisa cerrada: silbido y polvo por debajo hacia donde soplará. Vuelve a cargarse con 20 s cerrada. Respiraderos de pared fuera (`windVents` 0; el código sigue). F3 hace soplar la puerta más cercana.
- **El borde también cede** (petición: "al estar la cuerda pegada a la pared, cuando se rompe el suelo nunca le ocurre nada al jugador"): `Hazards/LedgeFall`, al romperse un `FragileFloor` de sala. Cae el trozo de borde bajo el jugador (o el de la cuerda, si no hay nadie), del agujero hacia la pared, entre 0,7 y 1,5 s después, con grietas y polvo. Delante de las puertas en uso aguanta y solo cede un tramo entre dos puertas: nunca corta el paso. Cambia las losas `Floor*` del módulo y `Ceiling*` del de abajo por lo que queda.

## Playtest 11 (2026-12-23, `playtest_20261223_133539`, 11,7 min, encargo completado, 2 muertes)
Sin errores de Unity. Las 4 marcas (F4) eran del Sentinel o de la sala con enredaderas. No salió ningún suelo roto: el borde que cede sigue sin jugarse.
- **Sentinel** (petición: "mientras esté en el campo de visión no se mueva, no solo si lo miras fijamente"): quieto con que se vea cualquier parte de su cuerpo en la pantalla, bordes incluidos (`SentinelTraits.Body`, 12 puntos). Mientras se le ve, nada lo suelta, tampoco el daño (quitado `looseTime`). Desde un escondite no se le para.
- Dos monstruos salían en el mismo sitio (Brutus encima del guardián, «en -1» en EVENTOS): si no queda sala tranquila, otra del piso sin trampa ni gas.
- Gas: explotando desde el umbral no hacía daño (la esquina tapaba el centro). Ahora la llamarada alcanza hasta 1,2 m fuera de la sala.
- Jaula caída: `NavMeshObstacle` al pararse (el Sentinel la atravesaba).
- Enredaderas: como mucho 8 luces a la vez (`Vine.MaxLights`); con ~50 bajaba a 24-32 FPS.
- Golpes de objetos (40 de daño salidos de la nada en la biblioteca): cuenta la velocidad del objeto, no la tuya, y lo encajado sale despacio. El registro dice qué te golpea.
- Corriente: el aire va siempre hacia la entrada (de cara a quien llega). A los 4 s sin nadie cerca, la puerta se cierra sola y a los 6 s vuelve a cargarse: 5 de 8 ráfagas las gastaban los monstruos.
- Objeto del encargo: enganchado en un marco o un peldaño, atraviesa hasta la mano si la mano está a la vista (`PhysicsGrabber.Ghost`).
- Antorcha tapada: la brasa flotaba encima de la copa; ahora va dentro.
- Sin explicar: 4 tirones de 0,4-1 s seguidos al acercarse al gas por primera vez.

## Fuego con volumen, muebles nuevos, menos botín y gas invisible (2026-12-23, después del playtest 11)
Sustituye a lo que digan otros apartados de camas, cómoda de 3 cajones, armario vacío, `hidingRooms`, `storeRooms`, `itemChance` y motas de gas.
- **Fuego, regla base** (queja: "la cuerda de las jaulas se quema con la antorcha, pero con el fuego de la mesa no... volvemos a lo de los mecanismos base"). Causa: el fuego de un mueble era un punto en su centro y la cuerda, otro punto. Ahora `FireSystem.ExposeFlames(caja de llamas, radio...)`: lo que arde contagia con todo su volumen más lo que suben las llamas (`FlameRise`, 0,35-0,9 m), más despacio cuanto más lejos. Lo usan `OnFire`, `OilSpill` y `Flammable` con `flameHeight` (`FirePatch`). Vale para todo lo que arda: no añadir casos por objeto.
  - Lo que recibe: las cuerdas prenden por cualquier tramo y arden por ahí (`Flammable.strands`: jaula y guillotina); los muebles se miden a sus colliders (`contactSolids`), no a la caja que los encierra (`contactBox` queda para las llamas).
  - `FireSystem.IgnoreMapFires`: los fuegos que ya estaban al lado al montar el mapa no prenden lo colocado (muebles y cuerdas).
- **Sentinel**: armadura expuesta (`Enemies/SentinelBody`: cuerpo propio, delgado y humano; ya no es el golem vestido). Espera quieto en su peana contra la pared de una sala (`DungeonEvents.PoseStatues`), se mueve solo cuando no lo miras y vuelve a la peana si te pierde.
- **Muebles** (queja: "muy mal hecho, los cofres se salvan"): `Loot/FurnitureMesh` (tablas de cantos rebajados y piezas torneadas en una malla por material, veta y tela generadas por código) y `Loot/FurnitureTemplates`. El nombre del material sigue diciendo de qué es (`Matter`).
  - Cómoda de un cajón (se ve lo de dentro), con balda abierta. Armario: baldas con lo que haya a un lado y sitio para esconderse al otro. Todo con F en su `SearchSpot`: abrir, coger si lo miras, si no meterse; dentro, abrir. `Closet` ya no responde a la F.
  - Nuevos: escritorio (cajón y hueco debajo), mesa larga con mantel (esconderse), estantería de despensa, sacos (registrar), taburetes, velas y candelabros (apagados; se encienden con la antorcha, y volcados prenden). Fuera las camas (el usuario: "mierdón sin sentido"): no volver a ponerlas.
  - Salas por tipo (`DungeonEvents.Themes`: comedor, estudio, vestidor, despensa, almacén, taller), con `roomFurniture` 4 / 6 / 10 muebles según tamaño y 8 % casi vacías.
- **Menos botín** (queja: "demasiados items", "demasiado pergamino"): `fillChance` en `LootChest` 0,3, `LootTable` 0,12 y `LootSpot` 0,2 (antes `itemChance`; renombrado porque los prefabs tenían guardado el valor viejo); `LootPool.scrollPercent` 40 (peso de los pergaminos); biblioteca con 2 pergaminos y tesoro con 2 cofres.
- **Gas**: no se ve nada en el aire; se oye y se nota en la llama, más sutil (brillo hasta ×1,4, algún temblor y alguna chispa).
- **Destellos en los muebles** (queja: "unos objetos emiten un flash"; arreglado el mismo día, compila, sin jugar): `Vector3.normalized` da cero por debajo de 0,00001, así que los cantos de 1-3 mm de `FurnitureMesh` (tiradores, papeles, lamas, tablillas) no tenían normal → píxel NaN → el bloom (`SampleSceneProfile`, el perfil por defecto de `PC_RPAsset`) lo volvía un destello. Ahora `FurnitureMesh.Unit`, tangentes propias (`Tangents`) y UV con superficie también en testas y tapas. `DistanceFog` activa `stopNaN` en la cámara por si otra malla falla.
  - Reglas al modelar por código: nunca `.normalized` en productos de medidas pequeñas, y nunca dos caras visibles en el mismo plano (parpadean: pasaba en los laterales del armario y las cajas): separarlas ≥ 2 mm.

## Simular mapas sin Unity (2026-12-22)
Consola con `ProcGen.Runtime.dll`, `UnityEngine.CoreModule.dll` y el dotnet/csc de Unity, con las formas de `DungeonModulesSetup` escritas a mano (orden de conectores S, E, N, W). Da la misma huella que las partidas (semillas 1852032572, 52684774, 680182757 y 1925534450), así que sirve para medir lo que depende del plano. En 2000 mapas de 2 pisos: 12,4 salas elegibles, sala con llave 100 %, secreta 93 %, gas/altar/biblioteca 100 %, 1-2 trampas casi siempre las pedidas. Destapó que sellar salas contando las caídas por agujeros dejaba en el 48 % de los mapas una zona solo alcanzable cayendo (corregido: 0 %).

## Compilar y probar sin abrir el editor (Unity cerrado)
Si Unity está abierto con P-Map, ciérralo tú mismo (el usuario lo autorizó, 2026-12-02): `CloseMainWindow()` y, si no se cierra, `Stop-Process` solo de ese proceso. Al acabar, vuelve a abrirlo.

`"C:\Program Files\Unity\Hub\Editor\6000.3.10f1\Editor\Unity.exe" -batchmode -quit -nographics -projectPath <P-Map> -logFile <log>` y buscar `error CS` en el log. Con `-executeMethod` no hace falta `-quit`, porque el método llama a `EditorApplication.Exit`.

## Online
La información sobre cómo será el online está en el chat "Sistema online base-main" del usuario. Hay que consultarla si hay dudas sobre la red, el host, el envío de la semilla, etc.

## Próximos pasos
1. ~~Confirmar versión de Unity.~~ Hecho: 6000.3.10f1.
2. ~~Crear módulos grey-box validados.~~ Hecho (9, generados por código; sustituibles por ProBuilder/Blender).
3. ~~First person controller.~~ Hecho: controlador propio (Starter Assets no hace falta).
4. ~~Generador de layout con botón Generate y semilla.~~ Hecho, determinista y con test.
5. ~~Puertas y tapones automáticos.~~ Hecho: marco fijo + `DoorPlacer` (batientes y guillotinas). Falta su estado en red.
6. ~~Varios pisos (código)~~: hecho, con sentido único, validación dirigida y `verticalPlugPrefab`. Escalera hecha y la escena de prueba con `floors` = 2 (2026-12-03). Sala con agujero y sala de aterrizaje hechas (2026-12-04).
7. Poblado: el plan de datos está hecho. Falta crear los objetos (loot, salida, enemigos) desde el host.
8. Gameplay básico y primeras mecánicas: hechos antorchas, fuego, coger/lanzar, vida/daño, antorcha como objeto y braseros. Barril, guillotina y jaulas hechos; siguiente: placas de presión. Falta el estado en red (`Flammable.IgniteRequest`, `Health.DamageRequest`, objetos físicos simulados por el host) y ajustar valores jugando.
9. ~~Culling + niebla.~~ Hecho (`MapCulling`).
10. Unificar con el online del socio.
