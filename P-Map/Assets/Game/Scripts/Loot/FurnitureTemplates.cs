using ProcGen;
using UnityEngine;

public partial class Furniture
{
    /// <summary>
    /// Entradas de <see cref="PropPlacer"/> hechas por código: las plantillas cuelgan de un objeto desactivado (así no se ven ni
    /// arrancan) y se copian al colocarlas.
    /// Rehecho el 2026-12-23 (el usuario: "los cajones de 3 se abren los de arriba y no ves lo que hay abajo; armarios con objetos y
    /// de paso poder esconderte; las camas, sin sentido; faltan muebles donde pueda haber cosas, esconderse, usar"): fuera la cama y
    /// el armario vacío. Todos con el pivote en el suelo, de espaldas a la pared (+Z hacia la sala).
    /// </summary>
    public class Templates
    {
        public static Material Wood { get; private set; }
        public PropPlacer.Entry chest, fullChest, crate, drawers, wardrobe, desk, longTable, rack, sacks, candelabrum;
        /// <summary>No van con las reglas de la pared: se ponen junto a una mesa o encima.</summary>
        public GameObject stool, candle;
        public LootPool Pool { get; }
        public GameObject Key { get; }

        readonly Transform _holder;
        readonly Material _wood, _dark, _pale, _iron, _clay, _clayDark, _wax, _burlap, _red, _green, _paper;

        public Templates(Transform owner, Material wood, Material iron, Material stone, LootChest chestPrefab, float chestChance, GameObject torchFlame)
        {
            var holder = new GameObject("FurnitureTemplates");
            holder.SetActive(false);
            holder.transform.SetParent(owner, false);
            _holder = holder.transform;
            _wood = FurnitureMesh.Textured(wood, "M_FurnitureWood", new Color(0.52f, 0.33f, 0.19f));
            _dark = FurnitureMesh.Textured(wood, "M_FurnitureWoodDark", new Color(0.33f, 0.2f, 0.12f));
            _pale = FurnitureMesh.Textured(wood, "M_FurnitureWoodPale", new Color(0.68f, 0.52f, 0.33f));
            _burlap = FurnitureMesh.Textured(wood, "M_ClothBurlap", new Color(0.62f, 0.5f, 0.32f), true);
            _red = FurnitureMesh.Textured(wood, "M_ClothRed", new Color(0.5f, 0.11f, 0.1f), true);
            _green = FurnitureMesh.Textured(wood, "M_ClothGreen", new Color(0.17f, 0.3f, 0.22f), true);
            _iron = FurnitureMesh.Plain(iron, "M_FurnitureIron", new Color(0.2f, 0.2f, 0.21f), 0.4f);
            _clay = FurnitureMesh.Plain(stone, "M_Clay", new Color(0.55f, 0.3f, 0.18f), 0.25f);
            _clayDark = FurnitureMesh.Plain(stone, "M_ClayDark", new Color(0.3f, 0.27f, 0.25f), 0.35f);
            _wax = FurnitureMesh.Plain(stone, "M_Wax", new Color(0.85f, 0.78f, 0.6f), 0.3f, 0.05f);
            _paper = FurnitureMesh.Plain(wood, "M_Paper", new Color(0.78f, 0.7f, 0.52f), 0.05f);
            Wood = _wood;
            var pool = chestPrefab.pool;
            Pool = pool;
            Key = KeyItem.Template(_holder, RoomArea.Tint(iron, new Color(0.8f, 0.62f, 0.25f), 0.3f));

            // Cofre normal, casi siempre vacío.
            var c = Instantiate(chestPrefab, _holder);
            c.name = "ChestExtra";
            c.fillChance = chestChance;
            chest = Entry("ChestExtra", c.gameObject, new Vector3(0.43f, 0.26f, 0.27f), 0.3f);
            var full = Instantiate(chestPrefab, _holder);
            full.name = "ChestFull";
            full.fillChance = 1f;
            fullChest = Entry("ChestFull", full.gameObject, new Vector3(0.43f, 0.26f, 0.27f), 0.3f);

            crate = Entry("Crate", Crate(pool), new Vector3(0.29f, 0.27f, 0.29f), 0.33f);
            drawers = Entry("Drawers", Drawers(pool), new Vector3(0.55f, 0.42f, 0.25f), 0.27f);
            wardrobe = Entry("Wardrobe", Wardrobe(pool), new Vector3(0.74f, 1.1f, 0.45f), 0.47f);
            desk = Entry("Desk", Desk(pool), new Vector3(0.74f, 0.4f, 0.35f), 0.37f);
            longTable = Entry("LongTable", LongTable(pool), new Vector3(1.1f, 0.42f, 0.46f), 0.5f);
            rack = Entry("Rack", Rack(pool), new Vector3(0.62f, 0.95f, 0.2f), 0.22f);
            sacks = Entry("Sacks", Sacks(pool), new Vector3(0.5f, 0.3f, 0.32f), 0.36f);
            candelabrum = Entry("Candelabrum", Candelabrum(torchFlame), new Vector3(0.2f, 0.8f, 0.2f), 0.45f);
            stool = Stool();
            candle = Candle(torchFlame);
        }

        static PropPlacer.Entry Entry(string name, GameObject prefab, Vector3 box, float gap) => new PropPlacer.Entry
        {
            name = name, prefab = prefab, count = 0, oneInStartRoom = false, slot = SlotType.Prop, clearRadius = Mathf.Max(box.x, box.z),
            inCorridors = false, snapRotation = true, wallGap = gap, clearBox = box,
        };

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static Transform Node(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        static Rigidbody Body(Transform t, float mass, Vector3 com, bool grab)
        {
            var rb = t.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.8f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.centerOfMass = com;
            if (grab) t.gameObject.AddComponent<Grabbable>();
            return rb;
        }

        /// <summary>Los monstruos lo rodean.</summary>
        static void Obstacle(Transform t, Vector3 size)
        {
            var o = t.gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            o.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            o.center = Vector3.up * size.y * 0.5f;
            o.size = size;
            o.carving = true;
        }

        // ---------------------------------------------------------------- registrar

        GameObject Crate(LootPool pool)
        {
            var t = Node(_holder, "Crate", Vector3.zero);
            const float s = 0.54f;
            var m = new FurnitureMesh(t);
            m.Box(V(0f, s * 0.5f, 0f), Vector3.one * (s - 0.05f), _dark, false, default, 0.002f);
            for (int side = 0; side < 4; side++)
            {
                var q = Quaternion.Euler(0f, side * 90f, 0f);
                for (int i = 0; i < 4; i++)
                    m.Box(q * V(0f, 0.075f + i * 0.13f, s * 0.5f - 0.022f), V(s - 0.05f, 0.122f, 0.018f), _pale, false, V(0f, side * 90f, 0f), 0.004f);
                foreach (float x in new[] { -1f, 1f })
                    m.Box(q * V(x * (s * 0.5f - 0.04f), s * 0.5f - 0.015f, s * 0.5f - 0.008f), V(0.07f, s - 0.03f, 0.016f), _wood, false, V(0f, side * 90f, 0f), 0.004f);
                m.Box(q * V(0f, s * 0.5f, s * 0.5f - 0.01f), V(0.62f, 0.06f, 0.014f), _wood, false, V(0f, side * 90f, 45f), 0.004f);
            }
            for (int i = 0; i < 4; i++) m.Box(V(0f, s - 0.012f, -0.198f + i * 0.132f), V(s, 0.024f, 0.126f), _pale, false, default, 0.004f);
            m.Solid(V(0f, s * 0.5f, 0f), Vector3.one * s);
            m.Build();
            var f = t.gameObject.AddComponent<Furniture>();
            f.pool = pool;
            f.crate = true;
            t.gameObject.AddComponent<Health>().max = 10f;
            Body(t, 7f, V(0f, s * 0.4f, 0f), true);
            return t.gameObject;
        }

        /// <summary>Un cajón que sale: caja con fondo, frente con marco y argollas.</summary>
        Transform Drawer(Transform parent, Vector3 at, float w, float h, float d, float chance, int rings)
        {
            var dr = Node(parent, "Drawer", at);
            var m = new FurnitureMesh(dr);
            m.Box(V(0f, h * 0.5f, d * 0.5f), V(w, h, 0.022f), _wood);
            m.Box(V(0f, h * 0.5f, d * 0.5f + 0.012f), V(w - 0.09f, h - 0.07f, 0.014f), _pale);
            m.Solid(V(0f, h * 0.5f, d * 0.5f + 0.005f), V(w, h, 0.035f));
            m.Box(V(0f, 0.02f, 0f), V(w - 0.036f, 0.012f, d - 0.026f), _dark, true);
            foreach (float x in new[] { -1f, 1f }) m.Box(V(x * (w * 0.5f - 0.022f), h * 0.42f, 0f), V(0.014f, h * 0.7f, d - 0.02f), _dark, true);
            m.Box(V(0f, h * 0.41f, -d * 0.5f + 0.02f), V(w - 0.038f, h * 0.67f, 0.014f), _dark, true);
            for (int i = 0; i < rings; i++) m.Ring(V(rings == 1 ? 0f : (i * 2 - 1) * w * 0.27f, h * 0.56f, d * 0.5f + 0.022f), _iron);
            m.Build();
            var s = dr.gameObject.AddComponent<SearchSpot>();
            s.label = "cajón";
            s.itemChance = chance;
            s.maxItemLength = w - 0.12f;
            s.slide = d * 0.72f;
            s.itemPoint = Node(dr, "ItemPoint", V(0f, 0.05f, 0.06f));
            return dr;
        }

        /// <summary>Cómoda: un cajón ancho arriba (se ve lo de dentro) y debajo una balda abierta.</summary>
        GameObject Drawers(LootPool pool)
        {
            var t = Node(_holder, "Drawers", Vector3.zero);
            const float w = 1.02f, h = 0.84f, d = 0.44f;
            var m = new FurnitureMesh(t);
            m.Box(V(0f, h - 0.02f, 0.005f), V(w + 0.06f, 0.04f, d + 0.05f), _dark, true, default, 0.014f);
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f }) m.Leg(V(x * (w * 0.5f - 0.035f), 0f, z * (d * 0.5f - 0.035f)), h - 0.04f, 0.033f, _dark);
            foreach (float x in new[] { -1f, 1f }) m.Box(V(x * (w * 0.5f - 0.02f), 0.67f, 0f), V(0.025f, 0.26f, d - 0.05f), _wood);
            m.Box(V(0f, 0.67f, -d * 0.5f + 0.02f), V(w - 0.05f, 0.26f, 0.02f), _wood);
            m.Box(V(0f, 0.535f, 0f), V(w - 0.04f, 0.022f, d - 0.04f), _wood);
            m.Box(V(0f, 0.17f, 0f), V(w - 0.05f, 0.025f, d - 0.04f), _wood);
            // En la balda, un cesto y una manta: a la vista, sin nada que buscar.
            m.Turned(V(-0.24f, 0.183f, 0f), _burlap, 12, (0f, 0f), (0.11f, 0f), (0.15f, 0.14f), (0.155f, 0.16f), (0.135f, 0.16f), (0.1f, 0.02f), (0f, 0.02f));
            m.Box(V(0.2f, 0.215f, 0f), V(0.36f, 0.065f, 0.27f), _green, false, default, 0.025f).Box(V(0.2f, 0.275f, 0.01f), V(0.33f, 0.055f, 0.25f), _red, false, default, 0.025f);
            m.Solid(V(0f, 0.28f, -0.02f), V(w - 0.03f, 0.5f, d - 0.1f));
            m.Build();
            Drawer(t, V(0f, 0.555f, 0.005f), w - 0.09f, 0.24f, d - 0.02f, 0.12f, 2);
            t.gameObject.AddComponent<Furniture>().pool = pool;
            Body(t, 40f, V(0f, 0.25f, -0.04f), true);
            return t.gameObject;
        }

        /// <summary>
        /// Armario: a un lado, baldas con lo que haya; al otro, ropa colgada y sitio para meterse (<see cref="Closet"/>). Puertas de
        /// tablas: desde dentro se ve por las rendijas, y desde fuera se adivina lo que hay.
        /// </summary>
        GameObject Wardrobe(LootPool pool)
        {
            var t = Node(_holder, "Wardrobe", Vector3.zero);
            const float w = 1.4f, h = 2.12f, d = 0.84f, wall = 0.24f;
            var m = new FurnitureMesh(t);
            for (int i = 0; i < 7; i++) m.Box(V(-0.6f + i * 0.2f, h * 0.5f, -d * 0.5f + 0.012f), V(0.196f, h - 0.06f, 0.022f), _dark);
            m.Solid(V(0f, h * 0.5f, -d * 0.5f + 0.012f), V(w, h, 0.024f));
            m.Box(V(0f, 0.06f, 0f), V(w - 0.006f, 0.08f, d), _dark, true);
            m.Box(V(0f, h - 0.02f, 0.01f), V(w + 0.04f, 0.04f, d + 0.04f), _dark, true);
            m.Box(V(0f, h + 0.03f, 0.02f), V(w + 0.12f, 0.07f, d + 0.1f), _wood, false, default, 0.028f);   // cornisa
            foreach (float x in new[] { -1f, 1f })
            {
                m.Box(V(x * (w * 0.5f - 0.015f), h * 0.5f, 0f), V(0.03f, h - 0.06f, d - 0.02f), _wood, true);
                m.Box(V(x * (w * 0.5f - 0.03f), h * 0.5f, d * 0.5f - 0.03f), V(0.066f, h - 0.08f, 0.05f), _dark);
                foreach (float z in new[] { -1f, 1f }) m.Turned(V(x * (w * 0.5f - 0.08f), 0f, z * (d * 0.5f - 0.08f)), _dark, 10, (0f, 0f), (0.04f, 0f), (0.055f, 0.02f), (0.045f, 0.04f));
            }
            m.Box(V(wall, h * 0.5f, -0.03f), V(0.024f, h - 0.12f, d - 0.1f), _wood, true);
            foreach (float y in new[] { 0.5f, 0.98f, 1.55f }) m.Box(V(0.46f, y, -0.03f), V(0.42f, 0.024f, d - 0.1f), _wood, true);
            // Trastos en las baldas de abajo y de arriba; la del medio, para lo que se encuentre.
            m.Box(V(0.46f, 0.55f, -0.08f), V(0.32f, 0.07f, 0.36f), _green, false, default, 0.028f).Box(V(0.46f, 0.615f, -0.07f), V(0.3f, 0.06f, 0.34f), _burlap, false, default, 0.025f);
            Pot(m, V(0.38f, 1.562f, -0.15f), 0.08f, _clay);
            Pot(m, V(0.56f, 1.562f, -0.1f), 0.06f, _clayDark);
            m.Box(V(0.46f, 0.15f, -0.05f), V(0.3f, 0.1f, 0.2f), _dark, false, V(0f, 12f, 0f), 0.02f);
            // Barra con ropa, al fondo.
            m.Turned(V(-0.68f, 1.88f, -0.24f), _iron, 8, V(0f, 0f, -90f), Vector2.one, (0.012f, 0f), (0.012f, 0.91f));
            var robes = new[] { _red, _green, _burlap };
            for (int i = 0; i < 3; i++)
            {
                float x = -0.5f + i * 0.25f;
                m.Turned(V(x, 0.72f - i * 0.07f, -0.28f), robes[i], 10, V(0f, i * 14f - 14f, 0f), new Vector2(1f, 0.32f), (0.17f, 0f), (0.16f, 0.3f), (0.13f, 0.75f), (0.15f, 0.98f + i * 0.05f), (0.05f, 1.08f + i * 0.07f), (0f, 1.09f + i * 0.07f));
            }
            m.Build();

            var hinges = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f, lw = w * 0.5f - 0.035f, lh = h - 0.18f;
                hinges[i] = Node(t, "Door" + i, V(side * (w * 0.5f - 0.03f), 0.11f, d * 0.5f));
                // Choca entera (tapa la vista de los monstruos), pero se ve por las rendijas entre tablas.
                var leaf = Node(hinges[i], "Leaf", V(-side * lw * 0.5f, lh * 0.5f, 0.018f));
                leaf.gameObject.AddComponent<BoxCollider>().size = V(lw, lh, 0.03f);
                var l = new FurnitureMesh(leaf);
                foreach (float x in new[] { -1f, 1f }) l.Box(V(x * (lw * 0.5f - 0.035f), 0f, 0f), V(0.07f, lh, 0.034f), _wood);
                foreach (float y in new[] { -1f, 0f, 1f }) l.Box(V(0f, y * (lh * 0.5f - 0.045f), 0f), V(lw - 0.12f, 0.09f, 0.03f), _wood);
                // Lamas inclinadas.
                const int slats = 9;
                foreach (float half in new[] { -1f, 1f })
                    for (int k = 0; k < slats; k++)
                        l.Box(V(0f, half * (0.075f + (k + 0.5f) * (lh * 0.5f - 0.17f) / slats), 0f), V(lw - 0.13f, 0.062f, 0.012f), _pale, false, V(-28f, 0f, 0f), 0.003f);
                l.Ring(V(-side * (lw * 0.5f - 0.035f), 0.05f, 0.02f), _iron);
                foreach (float y in new[] { -0.7f, 0.7f }) l.Box(V(side * (lw * 0.5f - 0.05f), y, 0.018f), V(0.12f, 0.035f, 0.01f), _iron, false, default, 0.003f);
                l.Build();
            }
            // El primero en la raíz: es quien responde a la F (abrir, coger, esconderse).
            var s = t.gameObject.AddComponent<SearchSpot>();
            t.gameObject.AddComponent<Furniture>().pool = pool;
            Body(t, 160f, V(0f, 0.45f, -0.05f), false);
            var spot = HidingSpot.Add(t.gameObject, "armario", new Bounds(V(0f, 1f, 0f), V(w, 2f, d)), 0.3f, V(w, h, d));
            spot.anyStance = true;
            var c = t.gameObject.AddComponent<Closet>();
            c.doors = hinges;
            c.inside = V(-0.23f, 0.13f, 0.03f);
            spot.closet = c;
            s.label = "armario";
            s.itemChance = 0.18f;
            s.maxItemLength = 0.65f;
            s.closet = c;
            s.itemPoint = Node(t, "ItemPoint", V(0.46f, 1.03f, 0.08f));
            s.itemPoint.localRotation = Quaternion.Euler(0f, 90f, 0f);   // lo largo, hacia el fondo
            return t.gameObject;
        }

        /// <summary>Montón de sacos: se registra (el de arriba se vacía).</summary>
        GameObject Sacks(LootPool pool)
        {
            var t = Node(_holder, "Sacks", Vector3.zero);
            var profile = new[] { (0f, 0f), (0.17f, 0f), (0.22f, 0.08f), (0.215f, 0.22f), (0.15f, 0.36f), (0.055f, 0.42f), (0.045f, 0.44f), (0.085f, 0.49f), (0.06f, 0.5f), (0f, 0.47f) };
            var m = new FurnitureMesh(t);
            m.Turned(V(-0.23f, 0f, -0.04f), _burlap, 12, V(0f, 20f, 4f), new Vector2(1f, 0.85f), profile);
            m.Turned(V(0.24f, 0f, -0.06f), _burlap, 12, V(-5f, 70f, -3f), new Vector2(0.95f, 0.9f), profile);
            foreach (float x in new[] { -0.23f, 0.24f }) m.Turned(V(x, 0.42f, -0.05f), _dark, 10, (0.052f, 0f), (0.062f, 0.012f), (0.052f, 0.024f));
            m.Solid(V(0f, 0.2f, -0.05f), V(0.88f, 0.4f, 0.38f));
            m.Build();
            var top = Node(t, "Loose", V(0.02f, 0.02f, 0.2f));
            var l = new FurnitureMesh(top);
            l.Turned(Vector3.zero, _burlap, 12, V(-10f, 45f, 0f), new Vector2(0.9f, 0.75f), profile);
            l.Build();
            var s = t.gameObject.AddComponent<SearchSpot>();
            s.label = "sacos";
            s.verb = "Registrar los";
            s.itemChance = 0.08f;
            s.maxItemLength = 0.45f;
            s.squash = top;
            s.itemPoint = Node(t, "ItemPoint", V(0.02f, 0.45f, 0.02f));
            t.gameObject.AddComponent<Furniture>().pool = pool;
            Body(t, 22f, V(0f, 0.15f, 0f), true);
            return t.gameObject;
        }

        // ---------------------------------------------------------------- encima, debajo

        void Pot(FurnitureMesh m, Vector3 at, float r, Material mat) =>
            m.Turned(at, mat, 12, (0f, 0f), (r * 0.6f, 0f), (r, r * 0.9f), (r * 0.95f, r * 1.4f), (r * 0.5f, r * 2f), (r * 0.62f, r * 2.3f), (r * 0.5f, r * 2.3f), (r * 0.4f, r * 1.9f), (0f, r * 1.8f));

        void Plate(FurnitureMesh m, Vector3 at, float r) => m.Turned(at, _clayDark, 14, (0f, 0f), (r * 0.6f, 0f), (r, 0.018f), (r * 0.95f, 0.02f), (r * 0.6f, 0.007f), (0f, 0.007f));

        void Cup(FurnitureMesh m, Vector3 at, Material mat) => m.Turned(at, mat, 10, (0f, 0f), (0.03f, 0f), (0.034f, 0.08f), (0.029f, 0.08f), (0.026f, 0.012f), (0f, 0.012f));

        LootTable Top(Transform t, LootPool pool, float height, Vector2 half, float chance, float maxLength)
        {
            var lt = t.gameObject.AddComponent<LootTable>();
            lt.pool = pool;
            lt.topHeight = height;
            lt.topHalfSize = half;
            lt.fillChance = chance;
            lt.maxItemLength = maxLength;
            return lt;
        }

        /// <summary>Escritorio: un cajón, papeles encima y hueco para meterse debajo. Lleva una vela aparte (<see cref="candle"/>).</summary>
        GameObject Desk(LootPool pool)
        {
            var t = Node(_holder, "Desk", Vector3.zero);
            const float w = 1.42f, h = 0.8f, d = 0.66f;
            var m = new FurnitureMesh(t);
            for (int i = 0; i < 4; i++) m.Box(V(0f, h - 0.02f, -0.255f + i * 0.17f), V(w, 0.04f, 0.167f), _wood, false, default, 0.006f);
            m.Solid(V(0f, h - 0.02f, 0f), V(w, 0.04f, d));
            foreach (float x in new[] { -1f, 1f })
            {
                m.Box(V(x * (w * 0.5f - 0.05f), 0.38f, 0f), V(0.035f, 0.76f, d - 0.08f), _dark, true);
                m.Box(V(x * (w * 0.5f - 0.05f), 0.03f, 0f), V(0.09f, 0.06f, d - 0.02f), _dark, false, default, 0.015f);
            }
            m.Box(V(0f, 0.45f, -d * 0.5f + 0.05f), V(w - 0.14f, 0.6f, 0.022f), _dark, true);
            m.Box(V(-0.06f, 0.685f, 0f), V(0.022f, 0.15f, d - 0.1f), _wood);
            // Papeles, tintero y libros al fondo; delante, libre.
            m.Box(V(-0.12f, h + 0.002f, -0.03f), V(0.3f, 0.003f, 0.21f), _paper, false, V(0f, 9f, 0f), 0.001f).Box(V(0.02f, h + 0.005f, -0.08f), V(0.21f, 0.003f, 0.29f), _paper, false, V(0f, -24f, 0f), 0.001f);
            m.Box(V(0.5f, h + 0.025f, -0.2f), V(0.27f, 0.05f, 0.19f), _red, false, V(0f, 6f, 0f), 0.006f).Box(V(0.49f, h + 0.07f, -0.2f), V(0.24f, 0.04f, 0.17f), _green, false, V(0f, -14f, 0f), 0.006f);
            m.Turned(V(0.18f, h, -0.22f), _clayDark, 10, (0f, 0f), (0.03f, 0f), (0.035f, 0.03f), (0.015f, 0.045f), (0.02f, 0.055f), (0f, 0.055f));
            m.Box(V(0.2f, h + 0.1f, -0.22f), V(0.006f, 0.16f, 0.022f), _paper, false, V(0f, 20f, -22f), 0.002f);
            m.Build();
            Drawer(t, V(0.3f, 0.605f, 0.03f), 0.66f, 0.15f, d - 0.12f, 0.12f, 1);
            Top(t, pool, h, new Vector2(0.28f, 0.1f), 0.06f, 0.5f);
            t.gameObject.AddComponent<Furniture>().pool = pool;
            Body(t, 45f, V(0f, 0.3f, 0f), true);
            HidingSpot.Add(t.gameObject, "escritorio", new Bounds(V(0f, 0.38f, 0f), V(w - 0.16f, 0.76f, d + 0.1f)), 0.5f, V(w, h, d));
            return t.gameObject;
        }

        /// <summary>Mesa larga con mantel hasta casi el suelo: el mejor sitio para meterse debajo.</summary>
        GameObject LongTable(LootPool pool)
        {
            var t = Node(_holder, "LongTable", Vector3.zero);
            const float w = 2.16f, h = 0.84f, d = 0.88f;
            var m = new FurnitureMesh(t);
            for (int i = 0; i < 5; i++) m.Box(V(0f, h - 0.025f, -0.35f + i * 0.175f), V(w, 0.05f, 0.172f), _wood, false, default, 0.007f);
            m.Solid(V(0f, h - 0.025f, 0f), V(w, 0.05f, d));
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                {
                    var foot = V(x * (w * 0.5f - 0.1f), 0f, z * (d * 0.5f - 0.1f));
                    m.Leg(foot, h - 0.05f, 0.05f, _dark).Solid(foot + V(0f, (h - 0.05f) * 0.5f, 0f), V(0.09f, h - 0.05f, 0.09f));
                }
            foreach (float x in new[] { -1f, 1f }) m.Box(V(x * (w * 0.5f - 0.1f), h - 0.11f, 0f), V(0.03f, 0.1f, d - 0.24f), _dark);
            m.Box(V(0f, h - 0.11f, -d * 0.5f + 0.1f), V(w - 0.24f, 0.1f, 0.03f), _dark);
            // Mantel: encima y colgando por delante, con pliegues. No choca: se entra por debajo.
            m.Box(V(0f, h + 0.004f, 0.01f), V(1.7f, 0.008f, d + 0.03f), _red, false, default, 0.003f);
            for (int i = 0; i < 10; i++)
            {
                float drop = 0.56f + (i * 7 % 5) * 0.012f;
                m.Turned(V(-0.765f + i * 0.17f, h - drop, d * 0.5f + 0.016f), _red, 8, default, new Vector2(1f, 0.16f), (0.092f, 0f), (0.09f, drop * 0.5f), (0.086f, drop + 0.004f));
            }
            // Vajilla hacia la pared.
            Plate(m, V(-0.62f, h + 0.008f, -0.22f), 0.12f);
            Plate(m, V(0.12f, h + 0.008f, -0.25f), 0.12f);
            Cup(m, V(-0.42f, h + 0.008f, -0.28f), _clay);
            Cup(m, V(0.32f, h + 0.008f, -0.2f), _clay);
            Pot(m, V(0.66f, h + 0.008f, -0.24f), 0.075f, _clay);
            m.Build();
            Top(t, pool, h + 0.01f, new Vector2(0.75f, 0.1f), 0.12f, 1.36f);
            Body(t, 48f, V(0f, 0.4f, 0f), true);
            HidingSpot.Add(t.gameObject, "mesa larga", new Bounds(V(0f, 0.4f, 0f), V(w, 0.8f, d)), 0.35f, V(w, h, d));
            return t.gameObject;
        }

        /// <summary>Estantería de despensa: tarros y cajas; a la altura de los ojos, a veces, algo que se puede coger.</summary>
        GameObject Rack(LootPool pool)
        {
            var t = Node(_holder, "Rack", Vector3.zero);
            const float w = 1.2f, h = 1.86f, d = 0.36f;
            var m = new FurnitureMesh(t);
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f }) m.Box(V(x * (w * 0.5f - 0.025f), h * 0.5f, z * (d * 0.5f - 0.025f)), V(0.05f, h, 0.05f), _dark);
            foreach (float x in new[] { -1f, 1f }) { m.Box(V(x * (w * 0.5f - 0.025f), h * 0.5f, 0f), V(0.026f, 0.05f, 0.44f), _dark, false, V(62f, 0f, 0f)); m.Solid(V(x * (w * 0.5f - 0.025f), h * 0.5f, 0f), V(0.05f, h, d)); }
            m.Box(V(0f, h * 0.5f, -d * 0.5f + 0.02f), V(1.66f, 0.05f, 0.014f), _dark, false, V(0f, 0f, 47f));
            m.Solid(V(0f, h * 0.5f, -d * 0.5f + 0.01f), V(w, h, 0.02f));
            var levels = new[] { 0.16f, 0.62f, 1.1f, 1.56f };
            foreach (float y in levels) m.Box(V(0f, y, 0f), V(w - 0.03f, 0.028f, d - 0.02f), _wood, true);
            Pot(m, V(-0.4f, 0.175f, 0f), 0.13f, _clay);
            Pot(m, V(-0.1f, 0.175f, -0.02f), 0.11f, _clayDark);
            m.Box(V(0.3f, 0.29f, 0f), V(0.4f, 0.23f, 0.26f), _pale).Box(V(0.3f, 0.29f, 0.133f), V(0.4f, 0.03f, 0.008f), _iron);
            m.Box(V(-0.33f, 0.68f, 0f), V(0.4f, 0.09f, 0.26f), _burlap, false, default, 0.035f).Box(V(-0.33f, 0.76f, 0f), V(0.36f, 0.07f, 0.24f), _green, false, default, 0.03f);
            for (int i = 0; i < 4; i++) m.Turned(V(0.08f + i * 0.13f, 0.634f, -0.04f + (i % 2) * 0.05f), i % 2 == 0 ? _clay : _clayDark, 10, (0f, 0f), (0.045f, 0f), (0.048f, 0.14f), (0.03f, 0.18f), (0.034f, 0.21f), (0f, 0.21f));
            // En la balda de los ojos, trastos solo a los lados.
            Pot(m, V(-0.47f, 1.114f, -0.02f), 0.07f, _clayDark);
            m.Turned(V(0.48f, 1.114f, 0f), _clay, 10, (0f, 0f), (0.045f, 0f), (0.05f, 0.16f), (0.028f, 0.2f), (0.034f, 0.23f), (0f, 0.23f));
            m.Box(V(-0.3f, 1.66f, 0f), V(0.3f, 0.17f, 0.22f), _dark).Box(V(-0.3f, 1.66f, 0.113f), V(0.03f, 0.17f, 0.008f), _iron);
            Pot(m, V(0.15f, 1.574f, 0f), 0.09f, _clay);
            m.Turned(V(0.42f, 1.63f, 0.06f), _paper, 8, V(90f, 0f, 14f), Vector2.one, (0f, -0.2f), (0.03f, -0.2f), (0.03f, 0.02f), (0f, 0.02f));   // de abajo arriba: al revés salía del revés
            m.Build();
            var lt = Top(t, pool, 1.115f, new Vector2(0.24f, 0.05f), 0.14f, 0.7f);
            lt.hideUnder = false;
            Body(t, 60f, V(0f, 0.4f, -0.06f), false);
            Obstacle(t, V(w, h, d));
            return t.gameObject;
        }

        /// <summary>Taburete: ligero, se tira y hace ruido.</summary>
        GameObject Stool()
        {
            var t = Node(_holder, "Stool", Vector3.zero);
            var m = new FurnitureMesh(t);
            m.Turned(V(0f, 0.42f, 0f), _wood, 16, (0f, 0f), (0.15f, 0f), (0.18f, 0.015f), (0.18f, 0.035f), (0.16f, 0.045f), (0f, 0.038f));
            for (int i = 0; i < 3; i++)
            {
                var q = Quaternion.Euler(0f, 30f + i * 120f, 0f);
                m.Turned(q * V(0f, 0f, 0.17f), _dark, 8, new Vector3(-9f, 30f + i * 120f, 0f), Vector2.one, (0f, 0f), (0.017f, 0f), (0.024f, 0.25f), (0.018f, 0.43f));
            }
            m.Solid(V(0f, 0.44f, 0f), V(0.32f, 0.045f, 0.32f)).Solid(V(0f, 0.21f, 0f), V(0.25f, 0.42f, 0.25f));
            m.Build();
            Body(t, 3.5f, V(0f, 0.25f, 0f), true);
            return t.gameObject;
        }

        // ---------------------------------------------------------------- luz

        /// <summary>Una llama de antorcha a escala (apagada). Sin 'range', sin luz propia.</summary>
        static void Flame(Transform parent, GameObject torchFlame, Vector3 at, float scale, float intensity, float range)
        {
            if (torchFlame == null) return;
            var fx = Instantiate(torchFlame, parent);
            fx.name = "Flame";
            fx.SetActive(true);
            fx.transform.localPosition = at;
            fx.transform.localRotation = Quaternion.identity;
            fx.transform.localScale = Vector3.one * scale;
            var f = fx.GetComponentInChildren<TorchFlame>(true);
            if (f == null || f.flameLight == null) return;
            if (range > 0f) { f.baseIntensity = intensity; f.flameLight.range = range; return; }
            f.flameLight.enabled = false;
            f.flameLight = null;
        }

        static void Wick(Transform t, Transform flames, Vector3 at, float reach)
        {
            var fp = Node(t, "FirePoint", at);
            var f = t.gameObject.AddComponent<Flammable>();
            f.flame = flames.gameObject;
            f.firePoint = fp;
            f.igniteTime = 0.25f;
            f.spreadRadius = reach;   // de pie no llega a la mesa; tumbada, sí
            flames.gameObject.SetActive(false);
        }

        /// <summary>Vela con platillo: se enciende con la antorcha, se lleva, se tira. Si cae sobre madera, la prende.</summary>
        GameObject Candle(GameObject torchFlame)
        {
            var t = Node(_holder, "Candle", Vector3.zero);
            var m = new FurnitureMesh(t);
            m.Turned(Vector3.zero, _iron, 12, (0f, 0f), (0.06f, 0f), (0.085f, 0.015f), (0.08f, 0.017f), (0.055f, 0.006f), (0.03f, 0.008f), (0.03f, 0.04f), (0f, 0.04f));
            m.Turned(V(0f, 0.03f, 0f), _wax, 10, (0.024f, 0f), (0.023f, 0.15f), (0.017f, 0.156f), (0f, 0.15f));
            m.Solid(V(0f, 0.01f, 0f), V(0.15f, 0.02f, 0.15f)).Solid(V(0f, 0.1f, 0f), V(0.05f, 0.18f, 0.05f));
            m.Build();
            var flames = Node(t, "Flames", Vector3.zero);
            Flame(flames, torchFlame, V(0f, 0.2f, 0f), 0.22f, 1.6f, 6f);
            Wick(t, flames, V(0f, 0.21f, 0f), 0.16f);
            Body(t, 0.6f, V(0f, 0.03f, 0f), true);
            return t.gameObject;
        }

        /// <summary>Candelabro de pie de tres velas: encenderlo deja la sala iluminada. Se vuelca.</summary>
        GameObject Candelabrum(GameObject torchFlame)
        {
            var t = Node(_holder, "Candelabrum", Vector3.zero);
            var m = new FurnitureMesh(t);
            for (int i = 0; i < 3; i++)
            {
                var q = Quaternion.Euler(0f, i * 120f, 0f);
                m.Box(q * V(0f, 0.06f, 0.1f), V(0.03f, 0.022f, 0.24f), _iron, false, new Vector3(22f, i * 120f, 0f), 0.005f);
                m.Turned(q * V(0f, 0f, 0.2f), _iron, 8, (0f, 0f), (0.022f, 0f), (0.026f, 0.015f), (0.015f, 0.03f), (0f, 0.03f));
            }
            m.Turned(V(0f, 0.1f, 0f), _iron, 10, (0.02f, 0f), (0.014f, 0.05f), (0.013f, 0.5f), (0.028f, 0.53f), (0.028f, 0.56f), (0.013f, 0.59f), (0.013f, 1.1f), (0.03f, 1.14f), (0f, 1.17f));
            m.Box(V(0f, 1.2f, 0f), V(0.44f, 0.022f, 0.022f), _iron, false, default, 0.005f);
            var flames = Node(t, "Flames", Vector3.zero);
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * 0.2f, y = i == 1 ? 1.27f : 1.22f;
                m.Turned(V(x, y - 0.03f, 0f), _iron, 12, (0f, 0f), (0.02f, 0f), (0.045f, 0.025f), (0.042f, 0.028f), (0.02f, 0.01f), (0f, 0.01f));
                m.Turned(V(x, y, 0f), _wax, 10, (0.021f, 0f), (0.02f, 0.15f), (0.015f, 0.155f), (0f, 0.15f));
                Flame(flames, torchFlame, V(x, y + 0.17f, 0f), 0.24f, 3.2f, i == 1 ? 9f : 0f);
            }
            m.Solid(V(0f, 0.04f, 0f), V(0.36f, 0.08f, 0.36f)).Solid(V(0f, 0.7f, 0f), V(0.06f, 1.2f, 0.06f)).Solid(V(0f, 1.27f, 0f), V(0.46f, 0.2f, 0.07f));
            m.Build();
            Wick(t, flames, V(0f, 1.44f, 0f), 0.18f);
            Body(t, 9f, V(0f, 0.35f, 0f), true);
            return t.gameObject;
        }
    }
}
