using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Algo de un material que arde (<see cref="Matter"/>: madera, tela, papel): puertas batientes, cofres, mesas, camas, armarios,
/// cajas, estanterías, pergaminos, el báculo... Lo pone <see cref="Matter.Apply"/> según de qué esté hecho; no hay excepciones.
/// - Prende al tocarlo con fuego un momento (la antorcha alzada llega: <see cref="TorchMarker"/>). El contacto se mide a su caja
///   de verdad; antes era al centro, y a un cofre (bajo) no se llegaba con la antorcha en la mano.
/// - En llamas (<see cref="OnFire"/>, contagia) se ennegrece y, al consumirse, se rompe y suelta lo que llevaba.
/// - Los muebles también se rompen a golpes (espada, monstruos, explosiones, una jaula encima).
/// Lo que nace junto a un fuego del mapa no arde solo por eso (<see cref="Flammable.harmless"/>), pero sí con cualquier otro.
/// </summary>
public class BurnableWood : MonoBehaviour
{
    public enum Kind { Door, Chest, Table, Item }

    public float burnTime = 14f;
    public Kind kind;
    public Substance substance;
    public Flammable Fire { get; private set; }
    Transform _visualRoot;
    Renderer[] _renderers;
    Color[] _colors;
    MaterialPropertyBlock _mpb;
    float _charred;
    bool _broken;
    Health _health;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    public static BurnableWood Add(GameObject target, Kind kind, Transform visualRoot, Bounds box, Substance substance)
    {
        var traits = Matter.Get(substance);
        var w = target.AddComponent<BurnableWood>();
        w.kind = kind;
        w.substance = substance;
        w._visualRoot = visualRoot != null ? visualRoot : target.transform;
        w.burnTime = traits.burnTime * (kind == Kind.Item ? 0.6f : 1f);
        var fp = new GameObject("WoodFire").transform;
        fp.SetParent(w._visualRoot, false);
        fp.localPosition = box.center;
        var f = fp.gameObject.AddComponent<Flammable>();
        f.firePoint = fp;
        f.canIgnite = true;
        f.igniteTime = traits.igniteTime;
        f.spreadsFire = false;   // contagia su OnFire, con todo el volumen y las llamas
        f.catchRadius = Mathf.Min(box.extents.x, box.extents.z);
        f.contactSpace = w._visualRoot;
        f.contactBox = box;
        var solids = new System.Collections.Generic.List<Collider>();
        foreach (var c in w._visualRoot.GetComponentsInChildren<Collider>())
            if (!c.isTrigger && !(c is MeshCollider mc && !mc.convex) && !(c is CharacterController)) solids.Add(c);
        if (solids.Count > 0) f.contactSolids = solids.ToArray();
        f.lineOfSightIgnore = w._visualRoot;
        f.burnTime = w.burnTime;
        w.Fire = f;
        f.Ignited += w.OnIgnited;
        f.Extinguished += w.OnExtinguished;
        f.BurnedOut += w.OnBurnedOut;

        // Los fuegos del mapa que ya tenía al lado no lo prenden (ardería la sala nada más empezar).
        // Solo lo que se coloca con el mapa: algo que se deja después junto a un fuego sí prende.
        FireSystem.IgnoreMapFires(f);

        w._renderers = w._visualRoot.GetComponentsInChildren<Renderer>();
        w._colors = new Color[w._renderers.Length];
        for (int i = 0; i < w._renderers.Length; i++)
        {
            var m = w._renderers[i].sharedMaterial;
            w._colors[i] = m != null && m.HasProperty(BaseColor) ? m.GetColor(BaseColor) : Color.white;
        }
        // A golpes también se rompe (las cajas ya lo hacían: Furniture).
        if (kind != Kind.Item && traits.toughness > 0f && target.GetComponent<Health>() == null)
        {
            w._health = target.AddComponent<Health>();
            w._health.max = traits.toughness * (kind == Kind.Door ? 2f : 1f);
            w._health.immuneToFire = true;   // el fuego ya lo consume a su ritmo
            w._health.Died += w.OnBroken;
        }
        return w;
    }

    /// <summary>Quita los restos de una copia (sus enganches no se copian).</summary>
    internal void Discard()
    {
        foreach (var f in GetComponentsInChildren<Flammable>(true)) if (f.name == "WoodFire") DestroyImmediate(f.gameObject);
        foreach (var fx in GetComponentsInChildren<OnFireFx>(true)) DestroyImmediate(fx.gameObject);
        foreach (var o in GetComponentsInChildren<OnFire>(true)) DestroyImmediate(o);
        DestroyImmediate(this);
    }

    Mimic Living { get { var m = GetComponent<Mimic>(); return m; } }

    /// <summary>El Mimic se ha despertado: su vida es suya; quemarse le hace daño en vez de romperlo.</summary>
    public void ComeAlive()
    {
        if (_health != null) { _health.Died -= OnBroken; _health.immuneToFire = false; }
        var of = _visualRoot != null ? _visualRoot.GetComponent<OnFire>() : null;
        if (of != null) of.damagePerSecond = 6f;
    }

    void OnIgnited(Flammable f)
    {
        var fire = OnFire.Apply(_visualRoot.gameObject, burnTime + 0.5f);
        if (fire != null) { fire.damagePerSecond = 0f; fire.spreadRadius = kind == Kind.Item ? 0.35f : 0.5f; }
        PlaytestLog.Write("FUEGO", $"Arde {name} ({substance}; se rompe en {burnTime:0} s si no se apaga).");
        var mimic = Living;
        if (mimic == null) return;
        if (!mimic.IsAwake) mimic.Wake();   // se quema: se acabó el disimulo
        if (fire != null) fire.damagePerSecond = 6f;
    }

    void OnExtinguished(Flammable f)
    {
        var of = _visualRoot.GetComponent<OnFire>(); if (of != null) of.Extinguish();
        if (f.BurningFor < burnTime - 0.05f) PlaytestLog.Write("FUEGO", $"Se apaga {name} tras {f.BurningFor:0.0} s.");
    }

    void Update()
    {
        if (Fire == null || !Fire.IsBurning) return;
        // Se va ennegreciendo mientras arde.
        _charred = Mathf.Max(_charred, Mathf.Clamp01(Fire.BurningFor / burnTime));
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        for (int i = 0; i < _renderers.Length; i++)
        {
            var r = _renderers[i];
            if (r == null || r is ParticleSystemRenderer) continue;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColor, Color.Lerp(_colors[i], new Color(0.05f, 0.045f, 0.04f), _charred));
            r.SetPropertyBlock(_mpb);
        }
    }

    void OnBurnedOut(Flammable f)
    {
        var mimic = Living;
        if (mimic != null && mimic.IsAwake) return;   // un monstruo: le quema (OnFire), no se deshace
        Collapse(true);
    }

    void OnBroken(Health h, DamageInfo d) => Collapse(false);

    /// <summary>Se deshace en tablas (o ceniza) y suelta lo que llevaba. 'burnt' = quemado; si no, a golpes.</summary>
    void Collapse(bool burnt)
    {
        if (_broken) return;
        _broken = true;
        PlaytestLog.Write("FUEGO", $"{name} se rompe {(burnt ? "quemado" : "a golpes")}.");
        var b = new Bounds(_visualRoot.TransformPoint(Fire.contactBox.center), Vector3.zero);
        foreach (var r in _renderers) if (r != null && !(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
        if (!burnt)
        {
            SoundFX.Play(SoundFX.Slam, b.center, 0.7f, 1.4f, 25f);
            Noise.Emit(b.center, 1f, NoiseKind.Impact, gameObject);
        }
        var g = GetComponent<Grabbable>();
        if (g != null) g.ForceRelease();
        if (kind == Kind.Item || substance != Substance.Wood)
        {
            for (int i = 0; i < 10; i++)
                Motes.Emit(b.center + Vector3.Scale(b.extents, Random.insideUnitSphere), Random.insideUnitSphere * 0.4f + Vector3.up * 0.7f, Random.Range(0.5f, 1.1f), Random.Range(0.015f, 0.04f), Matter.Charred);
            if (kind == Kind.Item) { Destroy(gameObject); return; }
        }
        else Planks(b, burnt ? Matter.Charred : Main());
        switch (kind)
        {
            case Kind.Door:
                // La hoja desaparece; el marco se queda.
                _visualRoot.gameObject.SetActive(false);
                var door = GetComponent<SwingDoor>();
                if (door != null) door.enabled = false;
                enabled = false;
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

    /// <summary>El material de la pieza más grande (para las tablas rotas a golpes).</summary>
    Material Main()
    {
        Material best = Matter.Charred;
        float size = 0f;
        foreach (var r in _renderers)
        {
            if (r == null || Matter.Of(r.sharedMaterial) != substance) continue;
            float v = r.bounds.size.sqrMagnitude;
            if (v > size) { size = v; best = r.sharedMaterial; }
        }
        return best;
    }

    /// <summary>Unas tablas que caen y desaparecen.</summary>
    void Planks(Bounds b, Material mat)
    {
        int n = kind == Kind.Door ? 6 : 4;
        for (int i = 0; i < n; i++)
        {
            var p = b.center + Vector3.Scale(b.extents, new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(-0.6f, 0.6f), Random.Range(-0.6f, 0.6f)));
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Plank";
            go.transform.SetPositionAndRotation(p, Random.rotation);   // solo visual
            go.transform.localScale = new Vector3(Random.Range(0.3f, 0.7f), 0.04f, Random.Range(0.08f, 0.14f));
            go.transform.SetParent(transform.parent, true);
            var mr = go.GetComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1.5f;
            go.AddComponent<FragileDebris>().lifetime = 8f + Random.value * 4f;
        }
    }
}
