using UnityEngine;

/// <summary>
/// Madera que arde (2026-12-16): puertas batientes, cofres y mesas. Un <see cref="Flammable"/> en el centro del mueble que
/// necesita <see cref="igniteTime"/> s de fuego al lado (antorcha, aceite, chorro, Cinder...); al prender se ve en llamas
/// (<see cref="OnFire"/>, contagia), se va ennegreciendo y a los <see cref="burnTime"/> s se rompe en tablas:
/// - puerta: desaparece la hoja (el paso queda abierto);
/// - cofre: suelta lo que llevaba dentro;
/// - mesa: lo de encima cae al suelo.
/// El agua lo apaga (queda chamuscado y se puede volver a prender). Lo añade <see cref="DungeonMechanics"/>.
/// </summary>
public class BurnableWood : MonoBehaviour
{
    public enum Kind { Door, Chest, Table }

    public float igniteTime = 2.5f;
    public float burnTime = 14f;
    public Material charMaterial;

    public Kind kind;
    public Flammable Fire { get; private set; }
    Transform _visualRoot;
    Renderer[] _renderers;
    MaterialPropertyBlock _mpb;
    float _charred;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    public static BurnableWood Add(GameObject target, Kind kind, Transform visualRoot, Bounds localBounds, Material charMaterial)
    {
        var w = target.AddComponent<BurnableWood>();
        w.kind = kind;
        w.charMaterial = charMaterial;
        w._visualRoot = visualRoot != null ? visualRoot : target.transform;
        var fp = new GameObject("WoodFire").transform;
        fp.SetParent(w._visualRoot, false);
        fp.localPosition = localBounds.center;
        var f = fp.gameObject.AddComponent<Flammable>();
        f.firePoint = fp;
        f.canIgnite = true;
        f.igniteTime = w.igniteTime;
        f.spreadsFire = true;
        f.spreadRadius = 0.6f;
        // Disco de contacto (redondo, en horizontal): el lado corto + 25 cm. En una puerta (fina) hay que acercar el fuego al
        // centro de la hoja; con el lado largo bastaría estar delante con la antorcha a 1 m.
        f.catchRadius = Mathf.Min(localBounds.extents.x, localBounds.extents.z) + 0.25f;
        f.burnTime = w.burnTime;
        w.Fire = f;
        f.Ignited += w.OnIgnited;
        f.Extinguished += w.OnExtinguished;
        f.BurnedOut += w.OnBurnedOut;
        w._renderers = w._visualRoot.GetComponentsInChildren<Renderer>();
        return w;
    }

    void OnIgnited(Flammable f)
    {
        var fire = OnFire.Apply(_visualRoot.gameObject, burnTime + 0.5f);
        if (fire != null) fire.damagePerSecond = 0f;
        PlaytestLog.Write("FUEGO", $"Arde {kind} {name} (se rompe en {burnTime:0} s si no se apaga).");
    }

    void OnExtinguished(Flammable f)
    {
        var of = _visualRoot.GetComponent<OnFire>(); if (of != null) of.Extinguish();
        if (f.BurningFor < burnTime - 0.05f) PlaytestLog.Write("FUEGO", $"Se apaga {kind} {name} tras {f.BurningFor:0.0} s.");
    }

    void Update()
    {
        if (Fire == null || !Fire.IsBurning) return;
        // Se va ennegreciendo mientras arde.
        _charred = Mathf.Max(_charred, Mathf.Clamp01(Fire.BurningFor / burnTime));
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        foreach (var r in _renderers)
        {
            if (r == null || r is ParticleSystemRenderer) continue;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColor, Color.Lerp(Color.white, new Color(0.12f, 0.1f, 0.09f), _charred));
            r.SetPropertyBlock(_mpb);
        }
    }

    void OnBurnedOut(Flammable f)
    {
        PlaytestLog.Write("FUEGO", $"{kind} {name} se rompe quemado.");
        var b = new Bounds(transform.position, Vector3.zero);
        foreach (var r in _renderers) if (r != null && !(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
        Planks(b);
        switch (kind)
        {
            case Kind.Door:
                // La hoja desaparece; el marco se queda.
                _visualRoot.gameObject.SetActive(false);
                var door = GetComponent<SwingDoor>();
                if (door != null) door.enabled = false;
                break;
            case Kind.Chest:
                var chest = GetComponent<LootChest>();
                if (chest != null && !chest.IsOpen && chest.Content != null)
                {
                    var item = Instantiate(chest.Content, transform.position + Vector3.up * 0.3f, transform.rotation, transform.parent);
                    item.name = chest.Content.name;
                }
                Destroy(gameObject);
                break;
            case Kind.Table:
                var furniture = GetComponent<Furniture>();   // armario, cómoda o caja: cae lo que llevaba
                if (furniture != null) furniture.SpillAll();
                var table = GetComponent<LootTable>();
                if (table != null && table.Item != null) { var irb = table.Item.GetComponent<Rigidbody>(); if (irb != null) irb.WakeUp(); }
                Destroy(gameObject);
                break;
        }
    }

    /// <summary>Unas tablas negras que caen y desaparecen.</summary>
    void Planks(Bounds b)
    {
        int n = kind == Kind.Door ? 6 : 4;
        for (int i = 0; i < n; i++)
        {
            var p = b.center + Vector3.Scale(b.extents, new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(-0.6f, 0.6f), Random.Range(-0.6f, 0.6f)));
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "CharredPlank";
            go.transform.SetPositionAndRotation(p, Random.rotation);   // solo visual
            go.transform.localScale = new Vector3(Random.Range(0.3f, 0.7f), 0.04f, Random.Range(0.08f, 0.14f));
            go.transform.SetParent(transform.parent, true);
            var mr = go.GetComponent<MeshRenderer>();
            if (charMaterial != null) mr.sharedMaterial = charMaterial;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1.5f;
            go.AddComponent<FragileDebris>().lifetime = 8f + Random.value * 4f;
        }
    }
}
