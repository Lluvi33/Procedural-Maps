using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Cofres (en los puntos de loot del plan de poblado, 40 % de llevar algo) y mesas (0-2 por sala, 35 %), botín suelto por el
/// suelo (entrada "Loot", PG_LootSpot), los objetos de relleno, la tabla de botín de prueba y su test. Son piezas, no módulos.
/// 2026-12-16 (petición: "aumenta el tamaño de los objetos y añade una corona, una espada y un báculo, todo low-poly solo para
/// testear; coloca algunos items más"): objetos ~1,8 veces más grandes, corona, espada y báculo nuevos (el báculo, 1,3 m, no
/// cabe en los cofres), más probabilidad en cofres y mesas y el botín suelto. Si falta alguno de los nuevos, se rehace todo
/// (mismos GUID) y se añaden a la tabla de botín sin tocar lo demás.
/// </summary>
public static class LootSetup
{
    const string Dir = "Assets/ProcGen/Prefabs/Parts/";
    public const string ChestPath = Dir + "PG_Chest.prefab";
    public const string TablePath = Dir + "PG_Table.prefab";
    public const string GoldPath = Dir + "PG_Loot_Gold.prefab";
    public const string GemPath = Dir + "PG_Loot_Gem.prefab";
    public const string PotionPath = Dir + "PG_Loot_Potion.prefab";
    public const string ScrollFirePath = Dir + "PG_Scroll_Firebolt.prefab";
    public const string ScrollLightPath = Dir + "PG_Scroll_Light.prefab";
    public const string ScrollRevealPath = Dir + "PG_Scroll_Reveal.prefab";
    public const string ScrollLightningPath = Dir + "PG_Scroll_Lightning.prefab";
    public const string ScrollFreezePath = Dir + "PG_Scroll_Freeze.prefab";
    public const string ScrollWaterPath = Dir + "PG_Scroll_Water.prefab";
    /// <summary>2026-12-16 (petición: "items un poco más grandes"): objetos pequeños y pergaminos ×1,35. La espada (0,7 m) y
    /// el báculo (1,3 m) no: ya son grandes y la espada dejaría de caber en los cofres.</summary>
    public const float ItemScale = 1.35f;

    /// <summary>¿Prefabs de botín de antes del 2026-12-16 (más pequeños o sin los pergaminos nuevos)?</summary>
    static bool ItemsOutdated()
    {
        var gold = AssetDatabase.LoadAssetAtPath<GameObject>(GoldPath);
        var col = gold != null ? gold.GetComponent<BoxCollider>() : null;
        return col == null || col.size.x < 0.3f || AssetDatabase.LoadAssetAtPath<GameObject>(ScrollLightningPath) == null;
    }
    public const string CrownPath = Dir + "PG_Loot_Crown.prefab";
    public const string SwordPath = Dir + "PG_Loot_Sword.prefab";
    public const string StaffPath = Dir + "PG_Loot_Staff.prefab";
    public const string SpotPath = Dir + "PG_LootSpot.prefab";
    public const string PoolDir = "Assets/Game/Loot";
    public const string PoolPath = PoolDir + "/LP_Default.asset";

    public static void CreateParts(bool rebuild)
    {
        PlayerSetup.CreateSpells();
        ExpeditionSetup.CreateSpells();
        // Pergaminos de Agua y Hielo (2026-12-22): aparte, para no rehacer los demás prefabs si solo faltan estos.
        bool newScrolls = false;
        foreach (var (path, name, spell, ribbon, color) in new[]
                 {
                     (ScrollWaterPath, "PG_Scroll_Water", ExpeditionSetup.WaterPath, "M_ScrollWater", new Color(0.1f, 0.35f, 0.9f)),
                     (ScrollFreezePath, "PG_Scroll_Freeze", ExpeditionSetup.FreezePath, "M_ScrollFreeze", new Color(0.6f, 0.95f, 1f)),
                 })
        {
            if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) continue;
            Save(Scroll(name, AssetDatabase.LoadAssetAtPath<Spell>(spell), ProjectSetup.Mat("M_Scroll", new Color(0.86f, 0.78f, 0.6f), null), ProjectSetup.Mat(ribbon, color, null)), path);
            newScrolls = true;
        }
        if (newScrolls) Pool();   // los añade a la tabla de botín
        var oldChest = AssetDatabase.LoadAssetAtPath<GameObject>(ChestPath);
        if (rebuild || oldChest == null || oldChest.GetComponent<Rigidbody>() == null
            || AssetDatabase.LoadAssetAtPath<GameObject>(StaffPath) == null || AssetDatabase.LoadAssetAtPath<GameObject>(SpotPath) == null || ItemsOutdated())
        {
            var wood = ProjectSetup.Mat("M_ChestWood", new Color(0.4f, 0.25f, 0.13f), null);
            var iron = ProjectSetup.Mat("M_DoorIron", new Color(0.17f, 0.17f, 0.19f), null);
            var table = ProjectSetup.Mat("M_TableWood", new Color(0.45f, 0.31f, 0.18f), null);
            var gold = ProjectSetup.Mat("M_LootGold", new Color(0.95f, 0.72f, 0.2f), null);
            var gem = ProjectSetup.Mat("M_LootGem", new Color(0.2f, 0.85f, 0.9f), null);
            var potion = ProjectSetup.Mat("M_LootPotion", new Color(0.85f, 0.12f, 0.15f), null);
            var paper = ProjectSetup.Mat("M_Scroll", new Color(0.86f, 0.78f, 0.6f), null);
            var straw = ProjectSetup.Mat("M_ChestStraw", new Color(0.78f, 0.64f, 0.32f), null);
            var fire = ProjectSetup.Mat("M_ScrollFire", new Color(1f, 0.45f, 0.1f), null);
            var steel = ProjectSetup.Mat("M_SwordSteel", new Color(0.62f, 0.64f, 0.68f), null);
            var grip = ProjectSetup.Mat("M_SwordGrip", new Color(0.25f, 0.15f, 0.08f), null);
            var brass = ProjectSetup.Mat("M_SwordBrass", new Color(0.55f, 0.42f, 0.18f), null);
            var staffWood = ProjectSetup.Mat("M_StaffWood", new Color(0.3f, 0.19f, 0.1f), null);
            var orb = ProjectSetup.Mat("M_StaffOrb", new Color(0.55f, 0.3f, 0.95f), null);
            var lightRib = ProjectSetup.Mat("M_ScrollLight", new Color(0.85f, 0.92f, 1f), null);
            var revealRib = ProjectSetup.Mat("M_ScrollReveal", new Color(0.95f, 0.85f, 0.3f), null);
            var boltRib = ProjectSetup.Mat("M_ScrollLightning", new Color(0.35f, 0.55f, 1f), null);

            // ---- Objetos: raíz con Rigidbody + un collider; las piezas sin collider. Pivote en el suelo; los largos,
            // tumbados a lo largo de su X.
            Save(Item("PG_Loot_Gold", "Bolsa de oro", "gold", new Vector3(0.28f, 0.23f, 0.28f), 0.8f, r =>
            {
                Part(r, PrimitiveType.Sphere, "Bag", new Vector3(0f, 0.1f, 0f), new Vector3(0.27f, 0.2f, 0.27f), gold);
                Part(r, PrimitiveType.Cylinder, "Tie", new Vector3(0f, 0.2f, 0f), new Vector3(0.09f, 0.025f, 0.09f), iron);
            }), GoldPath);
            Save(Item("PG_Loot_Gem", "Gema", "gem", new Vector3(0.17f, 0.17f, 0.17f), 0.2f, r =>
                Part(r, PrimitiveType.Cube, "Gem", new Vector3(0f, 0.085f, 0f), new Vector3(0.12f, 0.12f, 0.12f), gem, new Vector3(45f, 0f, 45f))), GemPath);
            Save(Item("PG_Loot_Potion", "Poción", "potion", new Vector3(0.17f, 0.33f, 0.17f), 0.5f, r =>
            {
                Part(r, PrimitiveType.Sphere, "Body", new Vector3(0f, 0.095f, 0f), new Vector3(0.17f, 0.19f, 0.17f), potion);
                Part(r, PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.22f, 0f), new Vector3(0.055f, 0.06f, 0.055f), potion);
                Part(r, PrimitiveType.Cylinder, "Cork", new Vector3(0f, 0.3f, 0f), new Vector3(0.06f, 0.022f, 0.06f), table);
            }), PotionPath);
            Save(Item("PG_Loot_Crown", "Corona", "crown", new Vector3(0.31f, 0.17f, 0.31f), 1.2f, r =>
            {
                // Aro de 8 placas, 8 puntas en rombo y 4 gemas.
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f, rad = a * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                    Part(r, PrimitiveType.Cube, "Band", dir * 0.135f + Vector3.up * 0.045f, new Vector3(0.115f, 0.09f, 0.02f), gold, new Vector3(0f, a, 0f));
                    Part(r, PrimitiveType.Cube, "Spike", dir * 0.135f + Vector3.up * 0.115f, new Vector3(0.04f, 0.04f, 0.015f), gold, new Vector3(0f, a, 45f));
                    if (i % 2 == 0) Part(r, PrimitiveType.Sphere, "Jewel", dir * 0.148f + Vector3.up * 0.045f, new Vector3(0.035f, 0.035f, 0.02f), i % 4 == 0 ? potion : gem, new Vector3(0f, a, 0f));
                }
            }), CrownPath);
            Save(Item("PG_Loot_Sword", "Espada", "sword", new Vector3(0.7f, 0.05f, 0.16f), 1.5f, r =>
            {
                Part(r, PrimitiveType.Cube, "Blade", new Vector3(0.08f, 0.02f, 0f), new Vector3(0.5f, 0.012f, 0.05f), steel);
                Part(r, PrimitiveType.Cube, "Tip", new Vector3(0.33f, 0.02f, 0f), new Vector3(0.035f, 0.012f, 0.035f), steel, new Vector3(0f, 45f, 0f));
                Part(r, PrimitiveType.Cube, "Guard", new Vector3(-0.185f, 0.02f, 0f), new Vector3(0.03f, 0.03f, 0.16f), brass);
                Part(r, PrimitiveType.Cylinder, "Grip", new Vector3(-0.255f, 0.02f, 0f), new Vector3(0.03f, 0.06f, 0.03f), grip, new Vector3(0f, 0f, 90f));
                Part(r, PrimitiveType.Sphere, "Pommel", new Vector3(-0.328f, 0.022f, 0f), new Vector3(0.045f, 0.045f, 0.045f), brass);
            }, 1f), SwordPath);
            Save(Item("PG_Loot_Staff", "Báculo", "staff", new Vector3(1.3f, 0.11f, 0.11f), 1.2f, r =>
            {
                Part(r, PrimitiveType.Cylinder, "Shaft", new Vector3(-0.04f, 0.03f, 0f), new Vector3(0.04f, 0.575f, 0.04f), staffWood, new Vector3(0f, 0f, 90f));
                Part(r, PrimitiveType.Cylinder, "Ferrule", new Vector3(-0.62f, 0.03f, 0f), new Vector3(0.045f, 0.03f, 0.045f), iron, new Vector3(0f, 0f, 90f));
                Part(r, PrimitiveType.Sphere, "Orb", new Vector3(0.595f, 0.055f, 0f), new Vector3(0.1f, 0.1f, 0.1f), orb);
                for (int i = 0; i < 3; i++)
                    Part(r, PrimitiveType.Cube, "Claw", new Vector3(0.56f, 0.055f, 0f) + Quaternion.Euler(i * 120f, 0f, 0f) * new Vector3(0f, 0.045f, 0f),
                         new Vector3(0.09f, 0.018f, 0.018f), brass, new Vector3(i * 120f, 0f, 0f));
            }, 1f), StaffPath);

            // ---- Botín suelto (sin collider: el objeto sale al colocarlo, de la tabla de botín).
            var spot = new GameObject("PG_LootSpot");
            spot.AddComponent<LootSpot>().pool = Pool();
            Save(spot, SpotPath);
            Save(Scroll("PG_Scroll_Firebolt", AssetDatabase.LoadAssetAtPath<Spell>(PlayerSetup.FireboltPath), paper, fire), ScrollFirePath);
            Save(Scroll("PG_Scroll_Light", AssetDatabase.LoadAssetAtPath<Spell>(ExpeditionSetup.LightPath), paper, lightRib), ScrollLightPath);
            Save(Scroll("PG_Scroll_Reveal", AssetDatabase.LoadAssetAtPath<Spell>(ExpeditionSetup.RevealPath), paper, revealRib), ScrollRevealPath);
            Save(Scroll("PG_Scroll_Lightning", AssetDatabase.LoadAssetAtPath<Spell>(ExpeditionSetup.LightningPath), paper, boltRib), ScrollLightningPath);

            // ---- Cofre: pivote en el suelo, +Z = frente. Hueco por dentro (lo de dentro cae al fondo).
            var chest = new GameObject("PG_Chest");
            var ct = chest.transform;
            Part(ct, PrimitiveType.Cube, "Bottom", new Vector3(0f, 0.02f, 0f), new Vector3(0.8f, 0.04f, 0.5f), wood, default, true);
            Part(ct, PrimitiveType.Cube, "Front", new Vector3(0f, 0.21f, 0.23f), new Vector3(0.8f, 0.42f, 0.04f), wood, default, true);
            Part(ct, PrimitiveType.Cube, "Back", new Vector3(0f, 0.21f, -0.23f), new Vector3(0.8f, 0.42f, 0.04f), wood, default, true);
            Part(ct, PrimitiveType.Cube, "Left", new Vector3(-0.38f, 0.21f, 0f), new Vector3(0.04f, 0.42f, 0.42f), wood, default, true);
            Part(ct, PrimitiveType.Cube, "Right", new Vector3(0.38f, 0.21f, 0f), new Vector3(0.04f, 0.42f, 0.42f), wood, default, true);
            // Paja dentro: lo que lleve queda a la vista, cerca del borde.
            Part(ct, PrimitiveType.Cube, "Straw", new Vector3(0f, 0.15f, 0f), new Vector3(0.72f, 0.22f, 0.42f), straw, default, true);
            foreach (float x in new[] { -0.26f, 0.26f })
                Part(ct, PrimitiveType.Cube, "Band", new Vector3(x, 0.21f, 0f), new Vector3(0.05f, 0.425f, 0.505f), iron);
            Part(ct, PrimitiveType.Cube, "Lock", new Vector3(0f, 0.34f, 0.255f), new Vector3(0.08f, 0.1f, 0.02f), iron);
            var lid = new GameObject("Lid").transform;
            lid.SetParent(ct, false);
            lid.localPosition = new Vector3(0f, 0.42f, -0.25f);   // bisagra atrás, arriba
            Part(lid, PrimitiveType.Cube, "LidBoard", new Vector3(0f, 0.05f, 0.255f), new Vector3(0.82f, 0.1f, 0.52f), wood, default, true);
            foreach (float x in new[] { -0.26f, 0.26f })
                Part(lid, PrimitiveType.Cube, "LidBand", new Vector3(x, 0.05f, 0.255f), new Vector3(0.05f, 0.105f, 0.525f), iron);
            var point = new GameObject("ItemPoint").transform;
            point.SetParent(ct, false);
            point.localPosition = new Vector3(0f, 0.265f, 0f);
            var lc = chest.AddComponent<LootChest>();
            lc.lid = lid;
            lc.itemPoint = point;
            lc.pool = Pool();
            Physical(chest, 30f);
            Save(chest, ChestPath);

            // ---- Mesa: tablero de 1,4 × 0,8 m a 0,8 m; pivote en el suelo.
            var tableGo = new GameObject("PG_Table");
            var tt = tableGo.transform;
            Part(tt, PrimitiveType.Cube, "Top", new Vector3(0f, 0.77f, 0f), new Vector3(1.4f, 0.06f, 0.8f), table, default, true);
            foreach (float x in new[] { -0.62f, 0.62f })
                foreach (float z in new[] { -0.32f, 0.32f })
                    Part(tt, PrimitiveType.Cube, "Leg", new Vector3(x, 0.37f, z), new Vector3(0.07f, 0.74f, 0.07f), table, default, true);
            var lt = tableGo.AddComponent<LootTable>();
            lt.pool = Pool();
            Physical(tableGo, 22f);
            Save(tableGo, TablePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] Cofre, mesa y objetos de botín creados.");
        }
        Pool();
    }

    /// <summary>Tabla de botín de prueba (se crea si no existe; si existe no se toca, salvo rellenarla si está vacía).</summary>
    public static LootPool Pool()
    {
        if (!AssetDatabase.IsValidFolder(PoolDir)) AssetDatabase.CreateFolder("Assets/Game", "Loot");
        var pool = AssetDatabase.LoadAssetAtPath<LootPool>(PoolPath);
        if (pool == null)
        {
            pool = ScriptableObject.CreateInstance<LootPool>();
            AssetDatabase.CreateAsset(pool, PoolPath);
        }
        if (pool.entries.Count == 0 || pool.entries.All(e => e.prefab == null))
        {
            pool.entries = new List<LootPool.Entry>
            {
                new LootPool.Entry { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GoldPath), weight = 40 },
                new LootPool.Entry { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPath), weight = 25 },
                new LootPool.Entry { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GemPath), weight = 20 },
                new LootPool.Entry { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ScrollFirePath), weight = 8 },
            };
            EditorUtility.SetDirty(pool);
            AssetDatabase.SaveAssets();
        }
        // Los nuevos (2026-12-16), si aún no están: se añaden sin tocar lo demás.
        bool added = false;
        foreach (var (path, weight) in new[] { (CrownPath, 6), (SwordPath, 6), (StaffPath, 5), (ScrollLightPath, 10), (ScrollRevealPath, 8), (ScrollLightningPath, 10), (ScrollWaterPath, 10), (ScrollFreezePath, 8) })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || pool.entries.Any(e => e.prefab == prefab)) continue;
            pool.entries.Add(new LootPool.Entry { prefab = prefab, weight = weight });
            added = true;
        }
        if (added)
        {
            EditorUtility.SetDirty(pool);
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] Objetos nuevos añadidos a la tabla de botín.");
        }
        return pool;
    }

    static GameObject Item(string name, string display, string id, Vector3 size, float mass, System.Action<Transform> build, float scale = ItemScale)
    {
        var go = new GameObject(name);
        build(go.transform);
        Grow(go.transform, scale);
        size *= scale;
        var col = go.AddComponent<BoxCollider>();
        col.size = size;
        col.center = new Vector3(0f, size.y / 2f, 0f);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var li = go.AddComponent<LootItem>();
        li.displayName = display;
        li.itemId = id;
        return go;
    }

    static GameObject Scroll(string name, Spell spell, Material paper, Material ribbon)
    {
        var go = new GameObject(name);
        Part(go.transform, PrimitiveType.Cylinder, "Roll", new Vector3(0f, 0.05f, 0f), new Vector3(0.1f, 0.2f, 0.1f), paper, new Vector3(0f, 0f, 90f));
        Part(go.transform, PrimitiveType.Cylinder, "Ribbon", new Vector3(0f, 0.05f, 0f), new Vector3(0.106f, 0.025f, 0.106f), ribbon, new Vector3(0f, 0f, 90f));
        Grow(go.transform, ItemScale);
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(0.42f, 0.1f, 0.1f) * ItemScale;
        col.center = new Vector3(0f, 0.05f, 0f) * ItemScale;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.15f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        go.AddComponent<SpellPickup>().spell = spell;
        return go;
    }

    /// <summary>Agranda las piezas (posición y tamaño) respecto al pivote, que está en el suelo.</summary>
    static void Grow(Transform root, float k)
    {
        if (Mathf.Approximately(k, 1f)) return;
        foreach (Transform c in root) { c.localPosition *= k; c.localScale *= k; }
    }

    static GameObject Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        else if (type != PrimitiveType.Cube) { Object.DestroyImmediate(go.GetComponent<Collider>()); go.AddComponent<BoxCollider>(); }
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localRotation = Quaternion.Euler(euler);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        return go;
    }

    /// <summary>Mueble con física: se empuja andando, lo apartan las puertas y las explosiones, se puede agarrar (pesado).</summary>
    static void Physical(GameObject go, float mass)
    {
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = 0.2f;
        rb.angularDamping = 0.5f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        go.AddComponent<Grabbable>();
    }

    static void Save(GameObject go, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
    }

    // ------------------------------------------------------------------ escena

    /// <summary>Añade cofres y mesas al PropPlacer (después de los de HazardSetup, que rehace la lista).</summary>
    public static void SetupScene(MapBuilder builder)
    {
        var placer = builder.GetComponent<PropPlacer>();
        if (placer == null) placer = builder.gameObject.AddComponent<PropPlacer>();
        placer.entries.RemoveAll(e => e.name == "Chest" || e.name == "Table");
        placer.entries.Add(new PropPlacer.Entry
        {
            name = "Chest", prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChestPath), count = 0, oneInStartRoom = true,
            slot = SlotType.Loot, clearRadius = 0.45f, inCorridors = true, atLootSlots = true, snapRotation = true, wallGap = 0.3f,
            clearBox = new Vector3(0.43f, 0.26f, 0.27f),
        });
        placer.entries.Add(new PropPlacer.Entry
        {
            name = "Table", prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TablePath), count = 0, oneInStartRoom = true,
            slot = SlotType.Prop, clearRadius = 0.8f, inCorridors = false, perRoom = new Vector2Int(0, 2), snapRotation = true,
            clearBox = new Vector3(0.75f, 0.4f, 0.45f),
        });
        AddLooseLoot(placer);
        EditorUtility.SetDirty(placer);
    }

    /// <summary>Botín suelto por el suelo de las salas (entrada "Loot", al final: no cambia lo demás). Devuelve si lo añadió.</summary>
    public static bool AddLooseLoot(PropPlacer placer)
    {
        if (placer.entries.Any(e => e.name == "Loot")) return false;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpotPath);
        if (prefab == null) return false;
        placer.entries.Add(new PropPlacer.Entry
        {
            name = "Loot", prefab = prefab, count = 8, oneInStartRoom = true, slot = SlotType.Prop, clearRadius = 0.45f,
            inCorridors = false, wallGap = 0.35f,
        });
        EditorUtility.SetDirty(placer);
        return true;
    }

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var placer = builder.GetComponent<PropPlacer>();
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Cofres y mesas: " + m); }

        int chests = 0, tables = 0, lootSlots = 0, full = 0, containers = 0, againstWall = 0, roomsWith2 = 0, maps = 0;
        var kinds = new Dictionary<string, int>();
        foreach (int seed in new[] { 4242, 777, 12345, 99, 2024, 31, 5150, 8080, 1, 64, 300, 4096 })
        {
            builder.Generate(seed);
            maps++;
            var cs = placer.Get("Chest").Select(g => g.GetComponent<LootChest>()).ToList();
            var ts = placer.Get("Table").Select(g => g.GetComponent<LootTable>()).ToList();
            lootSlots += builder.CurrentPopulation.loot.Count;
            chests += cs.Count;
            tables += ts.Count;
            if (cs.Count < builder.CurrentPopulation.loot.Count * 0.7f) Fail($"semilla {seed}: {cs.Count} cofres para {builder.CurrentPopulation.loot.Count} puntos de loot");
            foreach (var c in cs)
            {
                containers++;
                if (c.Content != null) { full++; kinds[c.Content.name] = kinds.TryGetValue(c.Content.name, out int k) ? k + 1 : 1; }
                // De espaldas a una pared: detrás, a ≤ 0,45 m.
                var from = c.transform.position + Vector3.up * 0.3f;
                if (Physics.RaycastAll(from, -c.transform.forward, 0.45f, ~0, QueryTriggerInteraction.Ignore).Any(x => !x.collider.transform.IsChildOf(c.transform)))
                    againstWall++;
                if (!Physics.Raycast(c.transform.position + Vector3.up * 0.1f, Vector3.down, 0.2f, ~0, QueryTriggerInteraction.Ignore)) Fail($"cofre en el aire en {c.transform.position}");
            }
            foreach (var t in ts)
            {
                containers++;
                if (t.Item != null)
                {
                    full++;
                    kinds[t.Item.name] = kinds.TryGetValue(t.Item.name, out int k) ? k + 1 : 1;
                    var local = t.transform.InverseTransformPoint(t.Item.transform.position);
                    if (local.y < t.topHeight - 0.02f || Mathf.Abs(local.x) > 0.7f || Mathf.Abs(local.z) > 0.4f) Fail($"objeto fuera del tablero ({local})");
                }
            }
            roomsWith2 += ts.GroupBy(t => builder.ModuleIndexAt(t.transform.position + Vector3.up * 0.1f)).Count(g => g.Count() >= 2);
            // Ningún cofre ni mesa se pisa con otro objeto del mapa.
            var all = placer.entries.SelectMany(e => placer.Get(e.name)).ToList();
            foreach (var a in cs.Select(c => c.gameObject).Concat(ts.Select(t => t.gameObject)))
                foreach (var b in all)
                {
                    if (a == b) continue;
                    var ba = Bounds(a);
                    var bb = Bounds(b);
                    ba.Expand(-0.04f);
                    if (ba.Intersects(bb))
                    {
                        Fail($"{a.name} ({ba.center}, {ba.size}) se solapa con {b.name} ({bb.center}, {bb.size}; colliders: " +
                             string.Join(", ", b.GetComponentsInChildren<Collider>().Select(c => $"{c.name}{(c.isTrigger ? " trigger" : "")} {c.bounds.size}")) +
                             $"; padre {b.transform.parent?.name}, mesa en {a.transform.parent?.name}), semilla {seed}");
                        break;
                    }
                }
        }
        float rate = containers > 0 ? (float)full / containers : 0f;
        if (rate < 0.27f || rate > 0.5f) Fail($"llevan algo el {rate:P0} (esperado ~38 %)");
        if (tables < maps) Fail($"muy pocas mesas: {tables} en {maps} mapas");
        if (roomsWith2 == 0) Fail("ninguna sala con varias mesas");
        if (againstWall < chests * 0.6f) Fail($"solo {againstWall}/{chests} cofres de espaldas a una pared");
        if (kinds.Count < 3) Fail("sale muy poca variedad: " + string.Join(", ", kinds.Keys));

        // Determinista: misma semilla, mismo contenido.
        builder.Generate(777);
        string Snap() => string.Join("|", placer.Get("Chest").Select(g => g.GetComponent<LootChest>().Content?.name ?? "-")
            .Concat(placer.Get("Table").Select(g => g.GetComponent<LootTable>().Item?.name ?? "-")));
        var s1 = Snap();
        builder.Generate(777);
        if (Snap() != s1) Fail("el contenido no es determinista");

        // Abrir un cofre: la tapa sube, sale lo de dentro (dentro del cofre) y ya no se puede volver a abrir.
        var full1 = placer.Get("Chest").Select(g => g.GetComponent<LootChest>()).FirstOrDefault(c => c.Content != null);
        var empty1 = placer.Get("Chest").Select(g => g.GetComponent<LootChest>()).FirstOrDefault(c => c.Content == null);
        if (full1 == null) { builder.Generate(4242); full1 = placer.Get("Chest").Select(g => g.GetComponent<LootChest>()).FirstOrDefault(c => c.Content != null); }
        if (full1 == null) Fail("ningún cofre con algo para probar");
        else
        {
            if (!full1.CanInteract(null)) Fail("un cofre cerrado no se puede abrir");
            LootChest.OpenRequest(full1);
            for (int i = 0; i < 40; i++) full1.Step(0.02f);
            Physics.SyncTransforms();
            if (Mathf.Abs(full1.LidAngle - full1.openAngle) > 0.1f) Fail($"la tapa no se abre (ángulo {full1.LidAngle:0})");
            if (full1.Item == null) Fail("al abrirlo no sale lo de dentro");
            else
            {
                var local = full1.transform.InverseTransformPoint(full1.Item.transform.position);
                if (Mathf.Abs(local.x) > 0.35f || Mathf.Abs(local.z) > 0.2f || local.y < 0.03f || local.y > 0.4f) Fail($"lo de dentro no está dentro ({local})");
                // Que se vea y se pueda coger desde delante del cofre: el rayo llega al objeto.
                var eye = full1.transform.TransformPoint(new Vector3(0f, 1.6f, 0.8f));
                var look = Interactor.Look(eye, (full1.Item.transform.position + Vector3.up * 0.03f - eye).normalized, 2.5f, null, out var h);
                if (look == null || !h.collider.transform.IsChildOf(full1.Item.transform)) Fail($"no se alcanza lo de dentro con la mano (el rayo da en {(h.collider != null ? h.collider.name : "nada")})");
                var li = full1.Item.GetComponent<LootItem>();
                if (li != null)
                {
                    if (!full1.CanInteract(null)) Fail("con algo dentro, no se puede coger mirando al cofre");
                    LootItem got = null;
                    void OnPick(LootItem x, Interactor w) => got = x;
                    LootItem.PickedUp += OnPick;
                    full1.Interact(null);   // la F sobre el cofre abierto coge lo de dentro
                    LootItem.PickedUp -= OnPick;
                    if (got != li || li.gameObject.activeSelf) Fail("coger el objeto no avisa o no desaparece");
                }
            }
            if (full1.CanInteract(null)) Fail("se puede volver a abrir");
        }
        if (empty1 != null)
        {
            empty1.Open();
            if (empty1.Item != null) Fail("un cofre vacío saca algo");
        }

        string kindsText = string.Join(", ", kinds.OrderByDescending(k => k.Value).Select(k => $"{k.Value} {k.Key.Replace("PG_Loot_", "").Replace("PG_Scroll_", "pergamino ")}"));
        Debug.Log($"[Test] Cofres y mesas: {maps} mapas, {chests} cofres ({lootSlots} puntos de loot, {againstWall} contra la pared), {tables} mesas ({roomsWith2} salas con 2); " +
                  $"llevan algo {full}/{containers} ({rate:P0}): {kindsText}; determinista, abrir y coger " + (ok ? "OK" : "con fallos"));
        builder.Clear();
        return ok;
    }

    /// <summary>Caja de los colliders del objeto (sin el botín que lleve). Sin colliders (un derrame) = caja vacía lejos.</summary>
    static Bounds Bounds(GameObject go)
    {
        var b = new Bounds(go.transform.position, Vector3.zero);
        bool first = true;
        foreach (var c in go.GetComponentsInChildren<Collider>())
        {
            if (c.isTrigger) continue;
            // Lo que lleva encima (objetos de botín) no cuenta.
            if (c.GetComponentInParent<LootItem>() != null || c.GetComponentInParent<SpellPickup>() != null) continue;
            if (first) { b = c.bounds; first = false; } else b.Encapsulate(c.bounds);
        }
        return first ? new Bounds(Vector3.one * 1e6f, Vector3.zero) : b;
    }
}
