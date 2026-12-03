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
  - Bake: las losas finas (suelo de -0,2 a 0 y techo de 3,6 a 3,8) cuentan para el piso según su cara superior. El techo debe terminar como mucho en ~3,85.

## Contenido del juego (`Assets/`)
- **LOS MÓDULOS LOS HACE EL USUARIO** (desde el 2026-12-01). No crear ni modificar módulos, definiciones, ModuleSet ni sus materiales. Ya ha editado `Room_Start` (textura de piedra) y `Room_Long`.
  - Excepción: `Corridor_Stairs` se creó porque lo pidió él (2026-12-03). Desde entonces es suyo como los demás: `StairsSetup` no lo toca si ya existe.
- Escalera `Corridor_Stairs` (creada por `Assets/Game/Editor/StairsSetup.cs`, menú Tools → ProcGen → 4, solo si no existe):
  - Celdas (0,0,0) (0,0,1) (0,1,1) (0,1,2). Se entra por el sur abajo y se sale por el norte un piso más arriba, con conectores Normal (lleva puertas como cualquier pasillo).
  - Tags Corridor y Stairs, peso 0,6, minDistance 6, `forbiddenNeighborTags` Stairs. Materiales de los pasillos y 2 slots Torch.
  - 20 peldaños de 20 × 25 cm solo visuales; se pisa una rampa invisible de 38,7° (`StairLength` 5). Más larga no cabe: falta altura bajo el techo de la entrada.
  - `StairsSetup.TestInScene`: 700 mapas de 2 y 3 pisos, NavMesh hasta todas las habitaciones, subir y bajar andando y corriendo sin saltitos, y sitio para abrir una puerta en cada extremo.
- `Assets/Game/Scripts`: `FirstPersonController` (propio, con Input System: WASD, Shift, Espacio, ratón, Esc) y `MapDebugHud` (F5 mapa nuevo, F6 repetir la semilla, F1 ocultar; muestra antorchas encendidas y módulos visibles).
- Documento de diseño del juego: "Dungeon Looter.docx" (en Descargas del usuario). Mecánicas del mapa acordadas, por orden:
  1. bases (fuego, coger/lanzar, vida y daño) + antorcha como objeto — HECHO (2026-12-02);
  2. brasero — HECHO;
  3. barril de pólvora — HECHO;
  4. cuerda que se quema → puerta de guillotina (con manivela) — HECHA dentro del sistema de puertas — y jaula suspendida;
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
  - `DoorPlacer` (en el MapBuilder, `[ExecuteAlways]`): al generarse el mapa pone en cada conexión `Normal` una puerta batiente (45 %), una guillotina (15 %) o nada.
    - Flujo `Mix(seed, 5000 + attempt)`; tira siempre un número por conexión, así que una no cambia las demás.
    - Ninguna en las conexiones de la sala inicial (`keepStartRoomOpen`).
    - Si hay un módulo encima de la puerta, en vez de guillotina pone una batiente: la reja subida asomaría en el piso de arriba.
    - Las puertas cuelgan del módulo A (como el marco); `Id` = índice de la conexión.
  - `DoorFitting`: mide el hueco en el mapa montado ANTES de crear la puerta.
    - `WallAbove`: si hay pared encima del hueco y dónde está su centro en Z. Las uniones pasillo-pasillo no tienen pared encima: el final del pasillo es abierto hasta el techo.
    - `CeilingAbove`: altura del techo.
    - `FitBox`: estira una caja de alto.
  - `SwingDoor` (prefab `PG_SwingDoor`): Hinge (Rigidbody cinemático) → Leaf (BoxCollider) + herrajes.
    - E la abre 90° hacia el lado contrario a ti, o la cierra.
    - Se para si la hoja choca con algo fijo o un jugador y aparta los objetos sueltos (`Step` con OverlapBox).
    - `IPushable`: una explosión la abre de golpe hacia el otro lado.
    - `Header`: relleno sobre el marco que solo se activa donde no hay pared encima.
    - Online: `SwingDoor.SetTargetRequest`.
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
    - Se lleva con clic derecho, lento por el peso.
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
- `IHoldInteractable` (en Interactor.cs): interacción manteniendo E (manivelas).
- `Assets/Game/Scripts/Interaction`:
  - `IInteractable` + `Interactor` (en CameraPivot): E usa lo que miras a ≤ 2,5 m; dibuja punto de mira y "[E] ...".
  - `Grabbable` (necesita Rigidbody) + `PhysicsGrabber` (en CameraPivot): agarre físico estilo R.E.P.O.
    - Mantén clic derecho para sujetar; rueda para acercar o alejar; clic izquierdo lanza; soltar el clic derecho lo deja caer.
    - Lo pesado va más lento (`comfortableMass` 5 kg, `maxMass` 60 kg). Se suelta si se atasca a más de 1,6 m del punto de agarre.
    - Un `Grabbable` que choca a más de 6 m/s daña la `Health` de lo que golpea y lo empuja; no daña durante 0,4 s a quien lo lanzó.
- `FirstPersonController`: se puede empujar (`IPushable`) y expone `Velocity`. Al bajar rampas y escaleras se pega al suelo (`SlopeStick`), sin cambiar la caída desde un borde. Si su `Health` muere, deja de moverse y la cámara cae al suelo (hasta que haya fantasmas). `MapDebugHud` revive al jugador con F5/F6 y muestra la vida.
- `Assets/Game/Scripts/Torches`: sistema de antorchas.
  - `WallTorch`: antorcha de pared; el fuego es su `Flammable` (radio 0,5, 0,3 s). Tiene `IsLit`, `SetLit`, `Fire`, `Flame`, `Id` estable y lista `All`.
  - `TorchItem` (prefab `PG_Torch`: Rigidbody 1 kg + CapsuleCollider + Flammable + Grabbable): estados World / Held / Stored.
    - En la mano va sin física ni colisión.
    - Guardada se apaga y se oculta.
    - Se recoge con E.
    - `staysLitWhenThrown` (por defecto true; el diseño lo tiene pendiente de validar).
  - `HandTorch`: la mano (CameraPivot/HandTorch) que sujeta un `TorchItem`; `startingTorch` es una PG_Torch hija.
    - Controles: clic izquierdo alzar (no mientras agarras algo), Q lanzar, G soltar, R guardar/sacar.
    - Coger otra con una en la mano suelta la que llevas.
    - Al morir se cae la antorcha. En un mapa nuevo recupera la suya encendida (`recoverOnNewMap`, para pruebas).
    - Se retira si va a atravesar una pared (SphereCast; ignora al jugador y los objetos sueltos).
    - El encendido lo hace el `Flammable` de la antorcha: acércala a una apagada, o la tuya apagada a un fuego.
  - `TorchFlame`: crece al encenderse y parpadea (luz y malla, solo visual).
  - Braseros: prefab `PG_Brazier` (pie y cuenco con collider, `Flammable` siempre encendido, radio 0,7, luz 4 / 11 m con sombras Low).
  - `TorchPlacer` (en el MapBuilder): al generarse el mapa coloca antorchas de forma determinista con `Mix(seed, 2000 + attempt)`.
    - Es `[ExecuteAlways]`, así que también funciona con el botón Generar fuera de Play.
    - `Place` borra antes las anteriores, así que se puede llamar varias veces sin duplicar.
    - `minSpacing`: 2,5 m entre antorchas del mismo módulo.
    - Si el módulo tiene slots `Torch`, los usa todos (forward del slot = hacia fuera de la pared).
    - Si no, busca paredes con rayos desde el centro de cada celda hacia los bordes sin vecino ni puerta, a `mountHeight` 1,6 m.
    - Cantidad: salas `torchesPerRoomCell` 0,5 (mín. 1, máx. 4); pasillos con un 30 % de probabilidad.
    - Las de la sala inicial empiezan encendidas.
    - Braseros (`brazierPrefab`, `braziers` = 2): como mucho uno por sala, nunca en la inicial, en un slot `Brazier` si la sala lo tiene o en el centro de una celda. Flujo `Mix(seed, 4000 + attempt)`.
    - Antorchas sueltas (`looseTorchPrefab`, `looseTorches` = 4 + 1 en la sala inicial): tumbadas y apagadas en salas al azar, con flujo `Mix(seed, 3000 + attempt)` para no cambiar las de pared.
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
    - 2: test de 300 semillas (determinismo, solapes, conectores, alcanzabilidad) y `RunRoomCountTest` (salen justo las habitaciones pedidas: 5, 15, 30 y 60);
    - 3: capturas en `P-Map/Screenshots`, incluidas antorchas encendidas y apagadas;
    - 4: crear el módulo de escalera si no existe.
  - Desde línea de comandos:
    - `-executeMethod ProjectSetup.BatchSetupAndTest [-rebuildParts]` (con `-nographics`). Ejecuta el test de semillas, `MultiFloorTest` (formas sintéticas de 2 pisos con escalera y agujero), el test de escena y `TorchSetup.TestInScene` (antorchas deterministas, encendido por cercanía y culling).
    - `ProjectSetup.BatchCapture -shotDir <dir> -seed <n>` (sin `-nographics`).
- `Assets/ProcGen/`: materiales, `Prefabs/Modules` (Room_Start 2×2 con 4 spawns, Room_Small 1×1 (rara), Room_Large 2×2, Room_Hall 3×3, Room_Wide 3×2, Room_L, Room_Long 1×3, Corridor_Straight / Corner / T / Cross / Stairs), `Prefabs/Parts` (PG_DoorFrame, PG_Plug), `Definitions` (MD_*), `MS_Greybox.asset`.
  - Reglas actuales: las salas tienen `forbiddenNeighborTags = Room`, así que solo se unen mediante pasillos. Las salas grandes llevan minDistance 3-4.
  - Sensación de agobio (2026-12-01): se bajó el peso de la sala 1×1, se añadieron Hall y Wide y se subió la luz (ambiente 0,58; luz de sala 3,5). El FOV es de 75° vertical (≈106° horizontal) y no era la causa.
- ProBuilder 6.0.9: todas las piezas grey-box son `ProBuilderMesh` (cajas con los vértices en el espacio del módulo y BoxCollider), así que se pueden editar con ProBuilder.
  - Textura `Textures/T_Grid1m.png` (1 tile = 1 m; líneas cada 25 cm, 50 cm y 1 m). Las UV de ProBuilder dan 1 UV = 1 m, así que la rejilla marca metros reales.
  - `M_Grid` es el material por defecto de las piezas nuevas de ProBuilder (preferencia `mesh.userMaterial`, puesta por reflexión en ProjectSetup).
  - Pendiente antes de una build: comprobar que los prefabs con ProBuilderMesh se ven en la build. Si no, exportar las mallas como assets o desactivar "Strip ProBuilder scripts".
  - Medidas grey-box: altura libre 3,6 m, paredes de 0,2, hueco de puerta 2 × 2,5 m, pasillo de 2 m de ancho libre.
- Escena de prueba: `Assets/Scenes/Tests Procedural Maps.unity` (la primera en Build Settings).
  - MapBuilder (+ MapDebugHud, TorchPlacer, MapCulling, TorchOnlyLighting).
  - Player (+ Health, CameraPivot con Interactor y PhysicsGrabber, CameraPivot/HandTorch/Torch).
  - En Play solo hay luz de fuego (antorchas y braseros; `TorchOnlyLighting.IsTorchLight` = cualquier luz bajo un `Flammable` o la mano).
- Tests de `TorchSetup.TestInScene` (2026-12-02), además de los de antorchas:
  - Antorcha objeto: sueltas y braseros deterministas; E detecta la suelta; en la mano / guardar / sacar apagada / reencender en antorcha de pared y en brasero (a 0,6 m) / encender una de pared / lanzar / recoger / cambiar de antorcha.
  - Daño: vida, muerte, revivir; explosión que daña lo de delante (67/100) y no lo de detrás de la pared, y prende una antorcha.
  - No se prueba jugando (necesita simulación): golpes de objetos lanzados, el agarre físico y la sensación de los controles.
- Resultados del test (2026-12-01):
  - 300 semillas sin fallos; entre 15 y 34 módulos, 22 de media.
  - Pisos sintéticos: 300/300 válidas, 228 con piso 1.
  - Antorchas: 23 en la semilla 4242. Se prueban además el encendido a través de pared (no debe encender), los duplicados al recolocar, la separación mínima y la colocación por evento.
  - Validación de los módulos del usuario: 0 errores, 0 avisos.
  - Culling: 22/24 módulos visibles desde el spawn.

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
6. ~~Varios pisos (código)~~: hecho, con sentido único, validación dirigida y `verticalPlugPrefab`. Escalera hecha y la escena de prueba con `floors` = 2 (2026-12-03). Faltan los módulos de agujero (solo bajada).
7. Poblado: el plan de datos está hecho. Falta crear los objetos (loot, salida, enemigos) desde el host.
8. Gameplay básico y primeras mecánicas: hechos antorchas, fuego, coger/lanzar, vida/daño, antorcha como objeto y braseros. Siguiente: barril de pólvora, después cuerda + guillotina/jaula y placas de presión. Falta el estado en red (`Flammable.IgniteRequest`, `Health.DamageRequest`, objetos físicos simulados por el host) y ajustar valores jugando.
9. ~~Culling + niebla.~~ Hecho (`MapCulling`).
10. Unificar con el online del socio.
