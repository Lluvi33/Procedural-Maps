using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Mecanismos de la mazmorra (2026-12-16, petición: "mecánicas de la dungeon y lo que ocurre en ella"). Va en el
/// MapBuilder; al generarse el mapa (orden 62: tras jaulas, puertas, fuentes y objetos) pone, de forma determinista:
/// - (desde el 2026-12-22, ninguna: "los pinchos a medio pasillo por la cara" no gustan) <see cref="trapCount"/> placas de presión (<see cref="PressurePlate"/>), casi siempre en el camino entre dos puertas
///   de una sala o pasillo, con su trampa: pinchos (<see cref="SpikeTrap"/>), dardos (<see cref="DartTrap"/>) o chorro de
///   fuego (<see cref="FireJet"/>) desde la pared. Un 25 % se disparan al levantar el pie;
/// - en las jaulas colgadas: botín dentro (<see cref="CageLoot"/>) y, a veces, una placa justo debajo o una palanca en la
///   pared (<see cref="Lever"/>) que la suelta;
/// - agua en el pilón de las fuentes (<see cref="WaterZone"/>);
/// - madera que arde (<see cref="BurnableWood"/>) en puertas batientes, cofres y mesas;
/// - algunos cofres son Mimics (<see cref="Mimic"/>), nunca en la sala inicial.
/// Flujos de semilla: Mix(seed, 9600 / 9620 / 9640 + attempt). Solo en Play (los mecanismos se hacen con primitivas).
/// </summary>
[RequireComponent(typeof(MapBuilder))]
public class DungeonMechanics : MonoBehaviour, IGeneratedOrder
{
    public int GeneratedOrder => 62;

    [Header("Trampas")]
    [Tooltip("Placas sueltas por salas y pasillos. 0 desde el 2026-12-22 (petición: sin sentido, obligan a ir pendiente del suelo). " +
             "Las trampas están en las salas trampa (DungeonEvents) y bajo las jaulas colgadas.")]
    [Min(0)] public int trapCount = 0;
    [Range(0, 100)] public int spikePercent = 40;
    [Range(0, 100)] public int dartPercent = 30;
    [Range(0, 100)] public int releasePercent = 25;

    [Header("Jaulas colgadas")]
    [Range(0f, 1f)] public float cageLootChance = 0.6f;
    [Range(0f, 1f)] public float cagePlateChance = 0.35f;
    [Range(0f, 1f)] public float cageLeverChance = 0.35f;
    public LootPool pool;

    [Header("Mimics")]
    [Range(0f, 1f)] public float mimicChance = 0.12f;
    [Tooltip("Con al menos estos cofres, sale un Mimic seguro.")]
    public int mimicAtLeastWith = 4;

    [Header("Materiales y prefabs (los pone el setup)")]
    public Material plateStone;
    public Material holes;
    public Material iron;
    public Material wood;
    public Material dart;
    public Material charred;
    public Material teeth;
    public Material tongue;
    public GameObject fireFx;

    public List<PressurePlate> Plates { get; } = new List<PressurePlate>();
    MapBuilder _builder;

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _builder.Generated += OnGenerated;
        Mimic.HookOpen();
    }

    void OnDisable() { if (_builder != null) _builder.Generated -= OnGenerated; }

    void OnGenerated(MapBuilder b)
    {
        if (!Application.isPlaying || b.CurrentLayout == null || b.MapRoot == null) return;
        Plates.Clear();
        Physics.SyncTransforms();
        var layout = b.CurrentLayout;
        int traps = PlaceTraps(b, new PcgRandom(PcgRandom.Mix(layout.seed, 9600 + layout.attempt)), out string kinds);
        string cages = Cages(b, new PcgRandom(PcgRandom.Mix(layout.seed, 9620 + layout.attempt)));
        int water = 0;
        foreach (var f in b.MapRoot.GetComponentsInChildren<WaterFountain>()) if (WaterZone.AddTo(f) != null) water++;
        int wood = Wood(b);
        int mimics = Mimics(b, new PcgRandom(PcgRandom.Mix(layout.seed, 9640 + layout.attempt)));
        PlaytestLog.Write("MECANISMOS", $"{traps} trampas ({kinds}) · jaulas: {cages} · {water} fuente(s) con agua · {wood} cosas de madera que arden · {mimics} Mimic(s).");
    }

    // ------------------------------------------------------------------ trampas

    List<Vector3> DoorsOf(MapBuilder b, int m)
    {
        var list = new List<Vector3>();
        foreach (var l in b.CurrentLayout.links)
        {
            if (l.moduleA == m) list.Add(b.Instances[m].GetConnectors()[l.connA].transform.position);
            else if (l.moduleB == m) list.Add(b.Instances[m].GetConnectors()[l.connB].transform.position);
        }
        return list;
    }

    static bool IsStructure(Collider c, Transform mapRoot) => c.attachedRigidbody == null && c.transform.IsChildOf(mapRoot);

    int PlaceTraps(MapBuilder b, PcgRandom rng, out string kinds)
    {
        var layout = b.CurrentLayout;
        var cands = new List<int>();
        for (int m = 1; m < layout.modules.Count; m++)
        {
            var s = b.Shapes[layout.modules[m].def];
            if (s.Floors != 1 || s.def.HasTag("Stairs") || s.def.HasTag("FragileRoom")) continue;
            if (s.def.HasTag("Room") || s.def.HasTag("Corridor")) cands.Add(m);
        }
        int spikes = 0, darts = 0, fire = 0, placed = 0;
        for (int tries = 0; placed < trapCount && tries < trapCount * 10 && cands.Count > 0; tries++)
        {
            int m = cands[rng.Range(cands.Count)];
            var inst = b.Instances[m];
            var doors = DoorsOf(b, m);
            Vector3 p;
            if (doors.Count >= 2)
            {
                int i = rng.Range(doors.Count), j = (i + 1 + rng.Range(doors.Count - 1)) % doors.Count;
                p = Vector3.Lerp(doors[i], doors[j], 0.3f + rng.Range(400) / 1000f);
            }
            else
            {
                var bounds = WallSpots.LocalBounds(b.Shapes[layout.modules[m].def]);
                p = inst.transform.TransformPoint(bounds.center + new Vector3((rng.Range(600) / 1000f - 0.3f) * bounds.size.x, 0f, (rng.Range(600) / 1000f - 0.3f) * bounds.size.z));
            }
            if (!NavMesh.SamplePosition(p, out var nav, 1f, NavMesh.AllAreas)) continue;
            if (!Physics.Raycast(nav.position + Vector3.up * 0.5f, Vector3.down, out var floor, 1.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (!IsStructure(floor.collider, b.MapRoot) || floor.collider.GetComponentInParent<FragileFloor>() != null) continue;
            p = floor.point;
            bool ok = true;
            foreach (var d in doors) if (Flat(d - p).magnitude < 1.6f) { ok = false; break; }
            foreach (var pl in Plates) if (ok && Flat(pl.transform.position - p).magnitude < 3f) ok = false;
            if (!ok || Physics.CheckBox(p + Vector3.up * 0.6f, new Vector3(0.6f, 0.5f, 0.6f), inst.transform.rotation, ~0, QueryTriggerInteraction.Ignore)) continue;

            var rot = inst.transform.rotation;
            var mode = rng.Range(100) < releasePercent ? PressurePlate.Mode.Release : PressurePlate.Mode.Press;
            int roll = rng.Range(100);
            IMechanism mech = null;
            // Al soltar: solo pinchos, grandes y rápidos (playtest 2: con dardos o fuego, o pinchos normales, al pasar andando
            // ya estabas fuera cuando saltaban: 4 de 4 sin daño).
            if (roll >= spikePercent && mode == PressurePlate.Mode.Press)
            {
                bool isDart = roll < spikePercent + dartPercent;
                float h = isDart ? 1.1f : 0.9f;
                float min = isDart ? 2.5f : 1.8f, max = isDart ? 7f : 4f;
                int k0 = rng.Range(4);
                for (int k = 0; k < 4 && mech == null; k++)
                {
                    var dir = rot * (Quaternion.Euler(0f, (k0 + k) * 90f, 0f) * Vector3.forward);
                    if (!Physics.Raycast(p + Vector3.up * h, dir, out var wall, max, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (wall.distance < min || !IsStructure(wall.collider, b.MapRoot) || Vector3.Dot(wall.normal, -dir) < 0.9f) continue;
                    if (isDart) { mech = DartTrap.Create(wall.point, wall.normal, b.MapRoot, iron, dart); darts++; }
                    else { mech = FireJet.Create(wall.point, wall.normal, wall.distance + 0.6f, b.MapRoot, iron, fireFx); fire++; }
                }
            }
            if (mech == null)
            {
                var sp = SpikeTrap.Create(p, rot, b.MapRoot, holes, iron, mode == PressurePlate.Mode.Release ? 3f : 1.8f);
                if (mode == PressurePlate.Mode.Release) sp.warning = 0.12f;
                mech = sp;
                spikes++;
            }
            var plate = PressurePlate.Create(p + Vector3.up * 0.004f, rot, b.MapRoot, plateStone, mode);
            plate.Targets.Add(mech);
            Plates.Add(plate);
            placed++;
        }
        kinds = $"pinchos {spikes}, dardos {darts}, fuego {fire}";
        return placed;
    }

    // ------------------------------------------------------------------ jaulas

    string Cages(MapBuilder b, PcgRandom rng)
    {
        int n = 0, loot = 0, plates = 0, levers = 0;
        foreach (var cage in HangingCage.All)
        {
            if (cage == null || !cage.IsHanging || !cage.transform.IsChildOf(b.MapRoot) || cage.body == null) continue;
            n++;
            // Botín dentro (lo mismo que puede salir en un cofre).
            if (pool != null && rng.Range(1000) < cageLootChance * 1000f)
            {
                var prefab = LootPool.Roll(pool, 1f, rng, 0.9f);
                if (prefab != null && CageLoot.Add(cage, prefab) != null) loot++;
            }
            int r = rng.Range(1000);
            if (r < cagePlateChance * 1000f)
            {
                // Placa justo debajo: quien la pisa se lleva la jaula encima.
                var at = cage.body.position + Vector3.up * 0.2f;
                if (Physics.Raycast(at, Vector3.down, out var floor, 6f, ~0, QueryTriggerInteraction.Ignore) && IsStructure(floor.collider, b.MapRoot))
                {
                    var plate = PressurePlate.Create(floor.point + Vector3.up * 0.004f, cage.body.rotation, b.MapRoot, plateStone, PressurePlate.Mode.Press);
                    plate.Targets.Add(new CageDrop(cage));
                    Plates.Add(plate);
                    plates++;
                }
            }
            else if (r < (cagePlateChance + cageLeverChance) * 1000f)
            {
                // Palanca en una pared de su sala: para atraer a un monstruo debajo y soltarla.
                int m = b.ModuleIndexAt(cage.body.position);
                if (m < 0) continue;
                var shape = b.Shapes[b.CurrentLayout.modules[m].def];
                for (int t = 0; t < 12; t++)
                {
                    if (!WallSpots.Find(b.Instances[m], shape, rng, 0.55f, out var pos, out _, out var normal)) continue;
                    if (Flat(pos - cage.body.position).magnitude < 2f) continue;   // no debajo de la jaula
                    var lever = Lever.Create(pos - normal * 0.55f + Vector3.up * 1.2f, normal, b.MapRoot, wood, iron);
                    lever.Targets.Add(new CageDrop(cage));
                    levers++;
                    break;
                }
            }
        }
        return $"{n} ({loot} con botín, {plates} con placa debajo, {levers} con palanca)";
    }

    // ------------------------------------------------------------------ madera

    /// <summary>Todo lo que hay en el mapa se comporta según de qué está hecho (<see cref="Matter"/>).</summary>
    int Wood(MapBuilder b)
    {
        Matter.Charred = charred;
        Matter.MapTime = Time.time;
        int n = 0;
        foreach (var door in b.MapRoot.GetComponentsInChildren<SwingDoor>())
            if (door.hinge != null && AddWood(door.gameObject, door.hinge)) n++;
        foreach (var rb in b.MapRoot.GetComponentsInChildren<Rigidbody>())
            if (rb.GetComponentInParent<SwingDoor>() == null && AddWood(rb.gameObject)) n++;
        return n;
    }

    /// <summary>
    /// Que arda y se rompa si es de algo que arde (también para los muebles que se ponen después). Lo que ya tiene su propio
    /// fuego (antorchas, barriles, braseros, cuerdas) o es un monstruo se queda como está.
    /// </summary>
    public bool AddWood(GameObject go, Transform visual = null)
    {
        if (go == null || go.GetComponent<MonsterAI>() != null) return false;
        if (go.GetComponent<QuestItem>() != null) return false;   // el objetivo no se puede perder: única excepción
        if (go.GetComponent<BurnableWood>() == null && go.GetComponentInChildren<Flammable>(true) != null) return false;
        Matter.Charred = charred;
        var kind = go.GetComponent<SwingDoor>() != null ? BurnableWood.Kind.Door
                 : go.GetComponent<LootChest>() != null ? BurnableWood.Kind.Chest
                 : go.GetComponent<LootItem>() != null || go.GetComponent<SpellPickup>() != null ? BurnableWood.Kind.Item : BurnableWood.Kind.Table;
        return Matter.Apply(go, kind, visual);
    }

    // ------------------------------------------------------------------ mimics

    int Mimics(MapBuilder b, PcgRandom rng)
    {
        var chests = new List<LootChest>();
        // En los pisos sin monstruos, los cofres son cofres.
        var spawner = b.GetComponent<MonsterSpawner>();
        int calm = spawner != null && spawner.WantOn(b.CurrentLayout, 0) >= 0 ? spawner.firstFloor : 0;
        foreach (var c in b.MapRoot.GetComponentsInChildren<LootChest>())
            if (b.ModuleIndexAt(c.transform.position) is int cm && cm > 0 && b.CurrentLayout.Depth(cm) >= calm) chests.Add(c);
        var chosen = new List<LootChest>();
        foreach (var c in chests) if (rng.Range(1000) < mimicChance * 1000f) chosen.Add(c);
        if (chosen.Count == 0 && chests.Count >= mimicAtLeastWith) chosen.Add(chests[rng.Range(chests.Count)]);
        for (int i = 0; i < chosen.Count; i++)
        {
            var c = chosen[i];
            var m = c.gameObject.AddComponent<Mimic>();
            m.teethMaterial = teeth;
            m.tongueMaterial = tongue;
            // Recompensa: lo que llevaba o, si iba vacío, algo de la tabla.
            m.reward = c.Content != null ? c.Content : pool != null ? LootPool.Roll(pool, 1f, rng, 0.7f) : null;
            c.gameObject.name = $"Mimic_{i:00}";
        }
        return chosen.Count;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
}
