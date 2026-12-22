using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Mueble para registrar (2026-12-22, petición: "más cofres sin items en las salas, que el jugador tenga que buscar un poco;
/// algunos juntos u otro tipo de muebles que lo contengan"): armario y cómoda (se abren, <see cref="SearchSpot"/>) o caja de
/// madera (se rompe: espada, lanzarla, una explosión). Los construye <see cref="Templates"/> con primitivas en runtime y los
/// coloca <see cref="DungeonEvents"/> con las reglas del <see cref="PropPlacer"/> (pegados a la pared, sin cerrar el paso). Con
/// física y de madera: arden y sueltan lo que llevan.
/// </summary>
public class Furniture : MonoBehaviour, IPlacedProp, IInteractHint, IInteractable
{
    /// <summary>Se ha roto una caja (con lo que había, o null).</summary>
    public static event Action<Furniture, GameObject> Broken;

    public LootPool pool;
    [Tooltip("Es una caja: se rompe en vez de abrirse.")]
    public bool crate;
    [Range(0f, 1f)] public float crateChance = 0.15f;
    public float breakSpeed = 5f;

    GameObject _content;
    bool _broken;
    /// <summary>Lo que lleva la caja (null = nada). Se puede cambiar para esconder algo (la llave).</summary>
    public GameObject CrateContent { get => _content; set => _content = value; }

    public void OnPlaced(int seed)
    {
        var rng = new PcgRandom((ulong)(uint)seed ^ 0xF00D5ul);
        if (crate) _content = LootPool.Roll(pool, crateChance, rng, 0.45f);
        foreach (var s in GetComponentsInChildren<SearchSpot>()) s.Content = LootPool.Roll(pool, s.itemChance, rng, s.maxItemLength);
    }

    void Start()
    {
        var h = GetComponent<Health>();
        if (crate && h != null) h.Died += (_, d) => Break();
    }

    void OnCollisionEnter(Collision c)
    {
        if (!crate || _broken || c.relativeVelocity.magnitude < breakSpeed) return;
        var g = GetComponent<Grabbable>();
        if (g != null && g.IsHeld) return;
        Break();
    }

    /// <summary>La caja se rompe y suelta lo que lleva.</summary>
    public void Break()
    {
        if (_broken) return;
        _broken = true;
        var g = GetComponent<Grabbable>();
        if (g != null) g.ForceRelease();
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        GameObject item = null;
        if (_content != null)
        {
            item = Instantiate(_content, transform.position + Vector3.up * 0.25f, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), transform.parent);
            item.name = _content.name;
        }
        for (int i = 0; i < 14; i++)
            Motes.Emit(transform.position + Vector3.up * 0.25f + UnityEngine.Random.insideUnitSphere * 0.2f, UnityEngine.Random.insideUnitSphere * 2.5f + Vector3.up * 1.5f,
                       UnityEngine.Random.Range(0.4f, 0.8f), UnityEngine.Random.Range(0.04f, 0.09f), Templates.Wood, 9f);
        SoundFX.Play(SoundFX.Slam, transform.position, 0.5f, 1.7f, 20f);
        Noise.Emit(transform.position, 0.7f, NoiseKind.Impact, gameObject);
        Broken?.Invoke(this, item);
        Destroy(gameObject);
    }

    /// <summary>Se ha quemado: cae lo que llevaba (lo llama <see cref="BurnableWood"/> antes de quitarlo).</summary>
    public void SpillAll()
    {
        if (crate) { Break(); return; }
        foreach (var s in GetComponentsInChildren<SearchSpot>()) s.Spill();
    }

    // Solo para el aviso de la caja al mirarla (se agarra y se lanza como cualquier objeto).
    public string GetPrompt(Interactor who) => null;
    public bool CanInteract(Interactor who) => false;
    public void Interact(Interactor who) { }
    public string GetHint(Interactor who) => crate ? "Caja: rómpela (espada o lánzala)" : null;

    // ------------------------------------------------------------------ plantillas

    /// <summary>
    /// Entradas de <see cref="PropPlacer"/> hechas por código: las plantillas cuelgan de un objeto desactivado (así no se ven ni
    /// arrancan) y se copian al colocarlas.
    /// </summary>
    public class Templates
    {
        public static Material Wood { get; private set; }
        public PropPlacer.Entry chest, fullChest, crate, drawers, wardrobe;
        /// <summary>Para esconderse (2026-12-22): cama con hueco debajo y armario grande vacío.</summary>
        public PropPlacer.Entry bed, closet;
        public LootPool Pool { get; }
        public GameObject Key { get; }

        public Templates(Transform owner, Material wood, Material iron, LootChest chestPrefab, float chestChance)
        {
            var holder = new GameObject("FurnitureTemplates");
            holder.SetActive(false);
            holder.transform.SetParent(owner, false);
            Wood = wood;
            var dark = RoomArea.Tint(wood, new Color(0.24f, 0.15f, 0.09f));
            var pale = RoomArea.Tint(wood, new Color(0.5f, 0.38f, 0.23f));
            var pool = chestPrefab.pool;
            Pool = pool;
            Key = KeyItem.Template(holder.transform, RoomArea.Tint(iron, new Color(0.8f, 0.62f, 0.25f), 0.3f));

            // Cofre normal, casi siempre vacío.
            var c = Instantiate(chestPrefab, holder.transform);
            c.name = "ChestExtra";
            c.itemChance = chestChance;
            chest = Entry("ChestExtra", c.gameObject, new Vector3(0.43f, 0.26f, 0.27f), 0.3f);

            var full = Instantiate(chestPrefab, holder.transform);
            full.name = "ChestFull";
            full.itemChance = 1f;
            fullChest = Entry("ChestFull", full.gameObject, new Vector3(0.43f, 0.26f, 0.27f), 0.3f);

            crate = Entry("Crate", Crate(holder.transform, pale, dark, pool), new Vector3(0.29f, 0.27f, 0.29f), 0.33f);
            drawers = Entry("Drawers", Drawers(holder.transform, wood, dark, iron, pool), new Vector3(0.53f, 0.46f, 0.27f), 0.29f);
            wardrobe = Entry("Wardrobe", Wardrobe(holder.transform, dark, wood, iron, pool), new Vector3(0.58f, 1.02f, 0.28f), 0.3f);
            var cloth = RoomArea.Tint(wood, new Color(0.36f, 0.1f, 0.09f));
            bed = Entry("Bed", Bed(holder.transform, dark, pale, cloth, pool), new Vector3(0.98f, 0.48f, 0.5f), 0.53f);
            closet = Entry("Closet", BigCloset(holder.transform, dark, wood, iron, pool), new Vector3(0.6f, 1.1f, 0.54f), 0.56f);
        }

        static PropPlacer.Entry Entry(string name, GameObject prefab, Vector3 box, float gap) => new PropPlacer.Entry
        {
            name = name, prefab = prefab, count = 0, oneInStartRoom = false, slot = SlotType.Prop, clearRadius = Mathf.Max(box.x, box.z),
            inCorridors = false, snapRotation = true, wallGap = gap, clearBox = box,
        };

        /// <summary>Pieza de caja. DestroyImmediate: la plantilla se copia en este mismo fotograma y Destroy dejaría el collider en las copias.</summary>
        static Transform Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!collider) DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var mr = go.GetComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
            if (!collider) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Transform Node(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        static Rigidbody Body(GameObject go, float mass, Vector3 com, bool grab)
        {
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.8f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.centerOfMass = com;
            if (grab) go.AddComponent<Grabbable>();
            return rb;
        }

        static GameObject Crate(Transform holder, Material plank, Material edge, LootPool pool)
        {
            var t = Node(holder, "Crate", Vector3.zero);
            const float s = 0.54f;
            Box(t, "Body", new Vector3(0f, s * 0.5f, 0f), Vector3.one * (s - 0.03f), plank);
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                    Box(t, "Post", new Vector3(x * (s * 0.5f - 0.03f), s * 0.5f, z * (s * 0.5f - 0.03f)), new Vector3(0.06f, s, 0.06f), edge, false);
            foreach (float z in new[] { -1f, 1f })
                foreach (float y in new[] { 0.03f, s - 0.03f })
                    Box(t, "Rim", new Vector3(0f, y, z * (s * 0.5f - 0.02f)), new Vector3(s - 0.1f, 0.06f, 0.04f), edge, false);
            var f = t.gameObject.AddComponent<Furniture>();
            f.pool = pool;
            f.crate = true;
            t.gameObject.AddComponent<Health>().max = 10f;
            Body(t.gameObject, 7f, new Vector3(0f, s * 0.4f, 0f), true);
            return t.gameObject;
        }

        static GameObject Drawers(Transform holder, Material wood, Material dark, Material iron, LootPool pool)
        {
            var t = Node(holder, "Drawers", Vector3.zero);
            const float w = 1f, h = 0.9f, d = 0.48f;
            Box(t, "Top", new Vector3(0f, h - 0.02f, 0f), new Vector3(w + 0.04f, 0.04f, d + 0.03f), dark);
            Box(t, "Bottom", new Vector3(0f, 0.04f, 0f), new Vector3(w, 0.08f, d), dark);
            Box(t, "Back", new Vector3(0f, h * 0.5f, -d * 0.5f + 0.015f), new Vector3(w, h, 0.03f), wood);
            foreach (float x in new[] { -1f, 1f }) Box(t, "Side", new Vector3(x * (w * 0.5f - 0.02f), h * 0.5f, 0f), new Vector3(0.04f, h, d), wood);
            const float dh = 0.25f;
            for (int i = 0; i < 3; i++)
            {
                var dr = Node(t, "Drawer" + i, new Vector3(0f, 0.09f + i * (dh + 0.012f), 0f));
                Box(dr, "Front", new Vector3(0f, dh * 0.5f, d * 0.5f), new Vector3(w - 0.1f, dh, 0.03f), wood);
                Box(dr, "Base", new Vector3(0f, 0.02f, 0.01f), new Vector3(w - 0.12f, 0.02f, d - 0.08f), dark);
                Box(dr, "Knob", new Vector3(0f, dh * 0.5f, d * 0.5f + 0.03f), new Vector3(0.12f, 0.03f, 0.03f), iron, false);
                var s = dr.gameObject.AddComponent<SearchSpot>();
                s.label = "cajón";
                s.itemChance = 0.1f;
                s.maxItemLength = 0.7f;
                s.slide = 0.3f;
                s.itemPoint = Node(dr, "ItemPoint", new Vector3(0f, 0.06f, 0.1f));
            }
            t.gameObject.AddComponent<Furniture>().pool = pool;
            Body(t.gameObject, 45f, new Vector3(0f, 0.25f, -0.05f), true);
            return t.gameObject;
        }

        /// <summary>Cama alta: debajo (0,7 m) se cabe tumbado; la manta cuelga por delante y tapa en parte.</summary>
        static GameObject Bed(Transform holder, Material frame, Material sheet, Material cloth, LootPool pool)
        {
            var t = Node(holder, "Bed", Vector3.zero);
            const float w = 1.9f, d = 0.95f;
            Box(t, "Slab", new Vector3(0f, 0.75f, 0f), new Vector3(w, 0.1f, d), frame);
            Box(t, "Mattress", new Vector3(0f, 0.86f, 0f), new Vector3(w - 0.08f, 0.12f, d - 0.06f), sheet);
            Box(t, "Pillow", new Vector3(-w * 0.5f + 0.28f, 0.95f, 0f), new Vector3(0.36f, 0.08f, 0.6f), sheet, false);
            Box(t, "Blanket", new Vector3(0.22f, 0.93f, 0f), new Vector3(w - 0.6f, 0.03f, d), cloth, false);
            Box(t, "Drape", new Vector3(0.22f, 0.7f, d * 0.5f + 0.01f), new Vector3(w - 0.6f, 0.48f, 0.02f), cloth, false);
            Box(t, "Head", new Vector3(-w * 0.5f - 0.02f, 0.62f, 0f), new Vector3(0.05f, 1.24f, d), frame);
            foreach (float z in new[] { -1f, 1f }) Box(t, "Leg", new Vector3(w * 0.5f - 0.05f, 0.35f, z * (d * 0.5f - 0.05f)), new Vector3(0.09f, 0.7f, 0.09f), frame);
            t.gameObject.AddComponent<Furniture>().pool = pool;
            Body(t.gameObject, 60f, new Vector3(0f, 0.4f, 0f), false);
            HidingSpot.Add(t.gameObject, "cama", new Bounds(new Vector3(0f, 0.35f, 0f), new Vector3(w, 0.7f, d)), 0.45f, new Vector3(w, 0.95f, d));
            return t.gameObject;
        }

        /// <summary>Armario grande y vacío de puertas de tablas: dentro cabe una persona de pie (<see cref="Closet"/>).</summary>
        static GameObject BigCloset(Transform holder, Material body, Material plank, Material iron, LootPool pool)
        {
            var t = Node(holder, "Closet", Vector3.zero);
            const float w = 1.14f, h = 2.2f, d = 1f;
            Box(t, "Back", new Vector3(0f, h * 0.5f, -d * 0.5f + 0.02f), new Vector3(w, h, 0.04f), body);
            Box(t, "Top", new Vector3(0f, h - 0.03f, 0f), new Vector3(w + 0.08f, 0.06f, d + 0.06f), body);
            Box(t, "Bottom", new Vector3(0f, 0.05f, 0f), new Vector3(w, 0.1f, d), body);
            foreach (float x in new[] { -1f, 1f }) Box(t, "Side", new Vector3(x * (w * 0.5f - 0.02f), h * 0.5f, 0f), new Vector3(0.04f, h, d), body);
            var hinges = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f, lw = w * 0.5f - 0.03f, lh = h - 0.18f;
                hinges[i] = Node(t, "Door" + i, new Vector3(side * (w * 0.5f - 0.02f), 0.11f, d * 0.5f));
                // Choca entera (tapa la vista de los monstruos), pero se ve por las rendijas entre tablas.
                var leaf = Node(hinges[i], "Leaf", new Vector3(-side * lw * 0.5f, lh * 0.5f, 0.015f));
                leaf.gameObject.AddComponent<BoxCollider>().size = new Vector3(lw, lh, 0.03f);
                const int slats = 9;
                for (int k = 0; k < slats; k++)
                    Box(leaf, "Slat", new Vector3(0f, -lh * 0.5f + (k + 0.5f) * lh / slats, 0f), new Vector3(lw, lh / slats - 0.055f, 0.03f), plank, false);
                foreach (float x in new[] { -1f, 1f }) Box(leaf, "Stile", new Vector3(x * (lw * 0.5f - 0.03f), 0f, 0.005f), new Vector3(0.06f, lh, 0.03f), body, false);
                Box(leaf, "Handle", new Vector3(-side * (lw * 0.5f - 0.08f), 0f, 0.04f), new Vector3(0.03f, 0.18f, 0.03f), iron, false);
            }
            // Sin Furniture: también es IInteractable y se quedaría con la F en vez del Closet.
            Body(t.gameObject, 120f, new Vector3(0f, 0.4f, -0.05f), false);
            var spot = HidingSpot.Add(t.gameObject, "armario", new Bounds(new Vector3(0f, 1f, 0f), new Vector3(w, 2f, d)), 0.3f, new Vector3(w, h, d));
            spot.anyStance = true;
            var c = t.gameObject.AddComponent<Closet>();
            c.doors = hinges;
            spot.closet = c;
            return t.gameObject;
        }

        static GameObject Wardrobe(Transform holder, Material body, Material door, Material iron, LootPool pool)
        {
            var t = Node(holder, "Wardrobe", Vector3.zero);
            const float w = 1.1f, h = 2f, d = 0.5f;
            Box(t, "Back", new Vector3(0f, h * 0.5f, -d * 0.5f + 0.02f), new Vector3(w, h, 0.04f), body);
            Box(t, "Top", new Vector3(0f, h - 0.03f, 0f), new Vector3(w + 0.06f, 0.06f, d + 0.04f), body);
            Box(t, "Bottom", new Vector3(0f, 0.05f, 0f), new Vector3(w, 0.1f, d), body);
            Box(t, "Shelf", new Vector3(0f, 1f, -0.01f), new Vector3(w - 0.08f, 0.04f, d - 0.08f), door);
            foreach (float x in new[] { -1f, 1f }) Box(t, "Side", new Vector3(x * (w * 0.5f - 0.02f), h * 0.5f, 0f), new Vector3(0.04f, h, d), body);
            var hinges = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                hinges[i] = Node(t, "Door" + i, new Vector3(side * (w * 0.5f - 0.02f), 0.1f, d * 0.5f));
                Box(hinges[i], "Leaf", new Vector3(-side * (w * 0.25f - 0.015f), (h - 0.18f) * 0.5f, 0.01f), new Vector3(w * 0.5f - 0.04f, h - 0.18f, 0.03f), door);
                Box(hinges[i], "Handle", new Vector3(-side * (w * 0.5f - 0.1f), (h - 0.18f) * 0.5f, 0.04f), new Vector3(0.03f, 0.16f, 0.03f), iron, false);
            }
            t.gameObject.AddComponent<Furniture>().pool = pool;
            // El armario entero responde a la F (sus puertas abiertas no chocan).
            var inside = Node(t, "Inside", Vector3.zero);
            foreach (var part in new[] { "Back", "Shelf", "Bottom", "Door0", "Door1" }) t.Find(part).SetParent(inside, true);
            var s = inside.gameObject.AddComponent<SearchSpot>();
            s.label = "armario";
            s.itemChance = 0.3f;
            s.maxItemLength = 0.9f;
            s.doors = hinges;
            s.doorAngles = new[] { -110f, 110f };   // hacia fuera (+Z): girar +θ en Y lleva +X hacia -Z
            s.itemPoint = Node(inside, "ItemPoint", new Vector3(0f, 1.08f, 0f));
            Body(t.gameObject, 90f, new Vector3(0f, 0.45f, -0.08f), false);
            return t.gameObject;
        }
    }
}
