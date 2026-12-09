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
- **LOS MÓDULOS LOS HACE EL USUARIO** (desde el 2026-12-01). No crear ni modificar módulos, definiciones, ModuleSet ni sus materiales. Ya ha editado `Room_Start` (textura de piedra) y `Room_Long`.
  - Excepción: `Corridor_Stairs` se creó porque lo pidió él (2026-12-03). Desde entonces es suyo como los demás: `StairsSetup` no lo toca si ya existe.
- Sala con agujero (2026-12-04, petición: "créame una habitación con agujero en el suelo", con la condición inviolable de que el piso más bajo nunca tenga agujeros). `Assets/Game/Editor/HoleSetup.cs` (menú Tools → ProcGen → 5) crea, solo si no existen, `Room_Hole` y `Room_HoleLanding`. Desde entonces son del usuario, como los demás.
  - `Room_Hole`: 2×2, agujero de 2,4 m en la celda (1,1) (conector DropDown en el centro de la celda, a ras de suelo), 4 puertas; tags Room y Hole; peso 1,0 (= probabilidad por piso, ver abajo), minDistance 4.
  - `Room_HoleLanding`: 1×1 con puertas a los 4 lados y agujero en el techo (DropLanding a 4 m); tags Room y HoleLanding; peso 0,25.
  - `PG_HolePlug` (losa de 2,42 × 2,42 m, `VerticalPlug`): se asigna como `verticalPlugPrefab` del set solo si está vacío. Tapa el agujero del suelo (DropDown) o del techo (DropLanding) que no se use.
  - Regla inviolable en el generador (`LayoutGenerator.HoleIntoVoid`): un DropDown nunca puede dar por debajo del piso 0. Se comprueba en `Fits` (no se coloca) y en `Validate` (el mapa no es válido). Los mapas de un piso no tienen salas con agujero.
  - Colocación: la sala con agujero y su sala de aterrizaje se ponen a la vez (`FindLanding`): la de abajo tiene que caber justo debajo del agujero y tener una puerta enfrentada a un hueco libre de algo ya puesto en el piso de abajo (así quien cae puede volver por ahí).
    - Durante el crecimiento pasa poco (el piso de abajo aún no existe), así que tras crecer hay una pasada (`HolePass`): en cada piso con otro debajo, con probabilidad = peso de la sala (máx. 1), busca un hueco libre de ese piso donde quepan las dos. Con `targetRooms` se les reserva sitio (2 por piso, máx. 1/4) y lo que sobre se crece después.
    - Los mapas de un piso no cambian (la pasada no gasta números del RNG).
  - Debajo del agujero no se pone nada: `PropPlacer` (barriles, vasijas, cofres, mesas...) y `TorchPlacer` (braseros, antorchas sueltas) evitan la zona bajo un DropLanding.
  - Test `HoleSetup.TestInScene`: 450 mapas de 1-3 pisos: nunca agujero en el piso 0 (tampoco forzando con peso 5 y sin límite de pisos), ninguno en mapas de un piso, todos válidos, todo agujero enlazado o tapado. En la escena: por el agujero se cae ~4 m al suelo de la sala de aterrizaje (sin objetos en medio), el borde del agujero es suelo y los tapados no dejan caer. Resultado: 61 salas con agujero en 300 mapas de varios pisos, 0 tapadas. `MultiFloorTest` comprueba también "agujero en el piso más bajo".
  - Capturas: `map_<seed>_hole_top/below.png` (busca la primera semilla con agujero desde la de las capturas).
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
      - Objetos que chocan (`SwingDoorContact`, en la bisagra en Awake): su cantidad de movimiento ×1,3. Espada y hechizo Empujón: `Hit`.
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
  - Vasija que vierte (`OilJar`, 2026-12-04): lleva `Oil` (= `spillLength` 45). Inclinada ≥ `pourAngle` 55° vierte por la boca (`mouth`) a 3-14/s según lo boca abajo que esté (`Pour(dt)`, en Update).
    - Echa chorritos de ~2 con `AddOil(cantidad, boca)` al mismo derrame mientras la boca siga dentro de su rejilla; si no, otro. Al romperse derrama lo que le quede. Online: `PourRequest`.
  - `BodyPusher` (Interaction, en el jugador junto al CharacterController; lo añade `TorchSetup.SetupScene`): al chocar andando empuja lo que tiene física (`OnControllerColliderHit`), hasta 320 N, a 0,8 m de los pies, así que lo alto se vuelca. Lo agarrado no.
  - PropPlacer: `inCorridors` (salas y pasillos; barriles, vasijas y derrames aparecen en los dos). `SlotType.OilSpill` añadido al final.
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
- `IHoldInteractable` (en Interactor.cs): interacción manteniendo F (manivelas).
- `Assets/Game/Scripts/Interaction`:
  - `IInteractable` + `Interactor` (en CameraPivot): E usa lo que miras a ≤ 2,5 m; dibuja punto de mira y "[E] ...".
  - `Grabbable` (necesita Rigidbody) + `PhysicsGrabber` (en CameraPivot): agarre físico estilo R.E.P.O.
    - Mantén F para sujetar; rueda para acercar o alejar; clic izquierdo lanza; soltar la F lo deja caer.
    - Si lo que miras se usa con F (antorcha suelta, manivela...), la F es para eso y no se agarra.
    - Lo pesado va más lento (`comfortableMass` 5 kg, `maxMass` 60 kg). Se suelta si se atasca a más de 1,6 m del punto de agarre.
    - Un `Grabbable` que choca a más de 6 m/s daña la `Health` de lo que golpea y lo empuja; no daña durante 0,4 s a quien lo lanzó.
- `FirstPersonController`: `fieldOfView` (2026-12-07, petición del usuario: FOV ajustable; vertical, 40-120, por defecto 75) se aplica a la cámara del CameraPivot al empezar, al cambiarlo en el inspector y en Play. Se puede empujar (`IPushable`) y expone `Velocity`. Al bajar rampas y escaleras se pega al suelo (`SlopeStick`), sin cambiar la caída desde un borde. Si su `Health` muere, deja de moverse y la cámara cae al suelo (hasta que haya fantasmas). `MapDebugHud` muestra la vida y, al morir, un aviso grande con la causa (último daño: fuego, espadazo...) y la escribe en la consola ("[Jugador] Muerto por ..."); Intro levanta al jugador ahí mismo (apagado), F5/F6 en un mapa nuevo.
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
    - Luz base (2026-12-09, petición: "un mínimo de luz base... que no sea 100 % oscura... un 5 %"): `baseLight` 0,05 (energía lineal) con `baseTint` algo frío; reflejos del cielo a 0.
    - Tonemapping Neutral (2026-12-09): perfil `Assets/Settings/VP_Dungeon.asset` + objeto "Postproceso" (Volume global) + postproceso en la cámara (`TorchSetup.SetupPostProcessing`). Antes no había: lo muy iluminado se quemaba en blanco. Se compararon sin / Neutral / ACES: ACES es más oscuro y se come la luz base.
    - Fuera de Play la escena sigue iluminada para poder editar.
  - Las luces de las antorchas tienen sombras suaves para que no atraviesen paredes: tier Low (256) en las de pared y Medium (512) en la de mano.
    - Atlas de sombras de luces adicionales en `PC_RPAsset` subido a 4096 (`TorchSetup.ConfigureShadowAtlas`).
    - Coste: cada antorcha encendida y visible renderiza 6 caras de sombra; el culling apaga las lejanas.
    - Intensidad y alcance (2026-12-09, petición: más área, el brasero más): pared 3,6 / 13 m; mano 2,8 / 12 m; brasero 6,5 / 18 m (antes 3/9, 2,4/9 y 4/11). Valores en `TorchSetup.WallLight/HandLight/BrazierLight`.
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
    - `ProjectSetup.BatchCapture -shotDir <dir> -seed <n> [-tonemap none|neutral|aces]` (sin `-nographics`; `-tonemap` prueba otro solo en esas capturas). Simula 1,5 s las partículas antes de cada foto. Incluye `fire_close` (antorcha de cerca) y `dark_base` (zona sin fuego: luz base).
- `Assets/ProcGen/`: materiales, `Prefabs/Modules` (Room_Start 2×2 con 4 spawns, Room_Small 1×1 (rara), Room_Large 2×2, Room_Hall 3×3, Room_Wide 3×2, Room_L, Room_Long 1×3, Corridor_Straight / Corner / T / Cross / Stairs), `Prefabs/Parts` (PG_DoorFrame, PG_Plug), `Definitions` (MD_*), `MS_Greybox.asset`.
  - Reglas actuales: las salas tienen `forbiddenNeighborTags = Room`, así que solo se unen mediante pasillos. Las salas grandes llevan minDistance 3-4.
  - Sensación de agobio (2026-12-01): se bajó el peso de la sala 1×1, se añadieron Hall y Wide y se subió la luz (ambiente 0,58; luz de sala 3,5). El FOV es de 75° vertical (≈106° horizontal) y no era la causa.
- ProBuilder 6.0.9: todas las piezas grey-box son `ProBuilderMesh` (cajas con los vértices en el espacio del módulo y BoxCollider), así que se pueden editar con ProBuilder.
  - Textura `Textures/T_Grid1m.png` (1 tile = 1 m; líneas cada 25 cm, 50 cm y 1 m). Las UV de ProBuilder dan 1 UV = 1 m, así que la rejilla marca metros reales.
  - `M_Grid` es el material por defecto de las piezas nuevas de ProBuilder (preferencia `mesh.userMaterial`, puesta por reflexión en ProjectSetup).
  - Pendiente antes de una build: comprobar que los prefabs con ProBuilderMesh se ven en la build. Si no, exportar las mallas como assets o desactivar "Strip ProBuilder scripts".
  - Medidas grey-box: altura libre 3,6 m, paredes de 0,2, hueco de puerta 2 × 2,5 m, pasillo de 2 m de ancho libre.
- Cofres y mesas (2026-12-04, petición: "cofres repartidos por el mapa (dentro del spawn que tenemos) con un 25 % de item; mesas también con 25 %, pueden aparecer varias por habitación"). Prefabs y test en `Editor/LootSetup.cs`; los coloca `PropPlacer`.
  - `LootChest` (`PG_Chest`, 0,8 × 0,5 m, hueco con paja dentro): en cada punto de loot del plan de poblado (`atLootSlots`, ~10 por mapa) + uno en la sala inicial para probar. Girado a 90° con el módulo y de espaldas a la pared más cercana (`wallGap` 0,3 m) si cabe.
    - Lo que lleva sale de la semilla al colocarlo (`OnPlaced`, `itemChance` 0,25). F abre la tapa (105°) y, si lleva algo, aparece encima de la paja; se coge con F. Abierto no se cierra.
    - Enganches: `LootChest.OpenRequest` (online: lo decide el host) y `LootChest.Opened`.
  - Con física (2026-12-09, petición: "que todos los objetos, cofres, mesas, etc. tengan físicas; si abro una puerta y hay algo detrás que se empuje, nunca que una puerta quede atrancada"): cofre 30 kg y mesa 22 kg con Rigidbody + `Grabbable` (`LootSetup.Physical`; el setup rehace el cofre si no tiene Rigidbody). Se empujan andando, las apartan puertas y explosiones; el cofre abierto se puede agarrar (cerrado, la F lo abre). Lo de dentro o encima cuelga del módulo, no del mueble (dos Rigidbody anidados se llevan mal); la mesa borra su objeto al quitarla fuera de Play.
  - `LootTable` (`PG_Table`, 1,4 × 0,8 m, tablero a 0,8 m): entre 0 y 2 por sala (`perRoom`), + una en la sala inicial. Con `itemChance` 0,25 tiene un objeto encima en un sitio al azar del tablero.
  - `LootPool` (`Assets/Game/Loot/LP_Default.asset`, pesos): bolsa de oro 40, poción 25, gema 20, pergamino Bola de fuego 8, pergamino Empujón 7. Se crea si no existe y no se pisa. Qué objetos hay y su valor es de Jordi.
  - `LootItem` (`PG_Loot_Gold/Gem/Potion`): objeto de relleno con Rigidbody; F lo coge → `LootItem.PickedUp` (para el inventario de Jordi) y desaparece. `PickupRequest` para online. Los pergaminos (`PG_Scroll_*`) son `SpellPickup`.
  - `PropPlacer.Entry` nuevos: `atLootSlots`, `perRoom`, `snapRotation`, `wallGap`, `clearBox` (hueco libre como caja girada, para muebles anchos).
  - `Supported`: los muebles con `clearBox` necesitan suelo del módulo bajo las 4 esquinas (no al borde de un agujero).
  - Paso libre (2026-12-07, queja del usuario: "por el placement de los objetos has jodido la jugabilidad: bloquean zonas, no permiten abrir puertas"). Vale para todo lo que tiene collider sólido (no para los derrames de aceite) y para los braseros del `TorchPlacer`:
    - Zonas de puerta (`WalkCheck.NearDoor`, solo conexiones usadas): hueco libre |x| ≤ 1,1 y |z| ≤ 1,3 m (+ radio del objeto) en los ejes del conector; con puerta (según `DoorPlacer.PlannedDoors`) |x| ≤ 1,2 y |z| ≤ 2,2 m, lo que barre la hoja hacia cualquier lado. Se mira también tras arrimarlo a la pared.
    - `WalkCheck`: rejilla de 25 cm por módulo de un piso; un punto es pisable si cabe el jugador (cápsula r 0,35 de 0,4 a 1,7 m) con suelo del módulo debajo. No cuentan puertas, triggers ni objetos sueltos de < 5 kg. Al poner cada objeto: las puertas usadas, el spawn y el punto de caída de un agujero siguen unidos, y se llega a él (punto pisable a ≤ 1,2 m). Si no, se quita.
    - En módulos de más de un piso (escaleras) no se pone nada que estorbe; en pasillos casi nada cabe fuera de las zonas de puerta.
    - Test (`HazardSetup.TestInScene`, sustituye al de "objetos en pasillos"): 12 mapas, en cada módulo nada aislado con todo puesto (`BuildWalk(...).Separated == 0`) y ningún objeto ni brasero en una zona de puerta. Resultado: 228 módulos, ~26 objetos que estorban por mapa; cofres 128 en 127 puntos de loot, mesas 76 en 12 mapas (antes 97).
  - `PropPlacer` ya no apila objetos: el suelo se busca ignorando lo ya colocado (antes una mesa podía quedar encima de una vasija).
  - Test (`LootSetup.TestInScene`, 12 mapas): cofres en ≥ 70 % de los puntos de loot y en el suelo; ~2/3 contra la pared; mesas en todos los mapas y salas con 2; nada se solapa; llevan algo el 23 % (esperado 15-35 %) con variedad; determinista; abrir (tapa, sale dentro, se alcanza con el rayo de la mano, no se reabre), coger, cofre vacío no saca nada.
- Controles (2026-12-04). Decisión: todos llevan espada siempre y encuentran hechizos por el mapa; tiene que ser ágil, así que nada de cambiar de objeto para pelear. El usuario dejó elegir ("tú haz; si no me gusta te tocará currar").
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
  - Hechizos de prueba en `Assets/Game/Spells` (se crean si no existen; no se pisan): `SP_Firebolt` (`FireboltSpell` + `Firebolt`: bola a 18 m/s que avanza con SphereCast; al chocar `FireSystem.Burst` 0,7 m, daño 10 de fuego y `OnFire` 3 s) y `SP_Push` (`PushSpell`: cono ±35° a 4,5 m; lanza lo ligero, apenas mueve lo pesado, abre puertas de golpe, empuja jugadores; sin daño).
  - `SpellPickup`: hechizo tirado por el mapa; F lo mete en la barra. Aún no se coloca en el mapa (es loot).
  - El personaje de prueba empieza con los dos (`startingSpells`).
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
8. Gameplay básico y primeras mecánicas: hechos antorchas, fuego, coger/lanzar, vida/daño, antorcha como objeto y braseros. Siguiente: barril de pólvora, después cuerda + guillotina/jaula y placas de presión. Falta el estado en red (`Flammable.IgniteRequest`, `Health.DamageRequest`, objetos físicos simulados por el host) y ajustar valores jugando.
9. ~~Culling + niebla.~~ Hecho (`MapCulling`).
10. Unificar con el online del socio.
