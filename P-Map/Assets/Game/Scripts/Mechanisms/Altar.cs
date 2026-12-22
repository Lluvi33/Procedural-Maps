using ProcGen;
using UnityEngine;

/// <summary>
/// Altar (2026-12-22, el usuario: "la idea del altar también me gusta"). Contra una pared de una sala. Deja un objeto de
/// botín encima (F mirando al altar pone el elegido en la bolsa, incluso los de Avaricia, que no se sueltan) y a los <see cref="settleTime"/> s se
/// consagra: sale bendito (55 %) o maldito (45 %), con otro efecto del que tenía. Es una apuesta: lo maldito vale más.
/// <see cref="uses"/> usos; después la runa se apaga. Tirada determinista (semilla del mapa + uso).
/// </summary>
public class Altar : MonoBehaviour, IInteractable, IInteractHint
{
    public int uses = 3;
    public float settleTime = 1.5f;

    PcgRandom _rng;
    Renderer _rune;
    Light _light;
    Material _runeOn, _runeOff;
    LootItem _on, _done;   // _done: el ya consagrado, no cuenta otra vez hasta que se quite de encima
    float _onFor;
    AudioSource _hum;
    static readonly Collider[] Overlap = new Collider[16];
    Vector3 TopCenter => transform.TransformPoint(new Vector3(0f, 1.0f, 0f));

    public static Altar Create(Vector3 floorAtWall, Vector3 normal, Transform parent, PcgRandom rng, DungeonEvents ev)
    {
        var go = new GameObject("Altar");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(floorAtWall + normal * 0.45f, Quaternion.LookRotation(normal));
        var t = go.transform;
        var stone = RoomArea.Tint(ev.stoneMaterial, new Color(0.38f, 0.36f, 0.35f));
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(1.1f, 0.9f, 0.6f), stone, true);
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.95f, 0f), new Vector3(1.3f, 0.1f, 0.72f), stone, true);
        foreach (float x in new[] { -0.55f, 0.55f })
            Prims.Part(t, PrimitiveType.Cylinder, new Vector3(x, 1.1f, -0.22f), new Vector3(0.06f, 0.1f, 0.06f), ev.boneMaterial, false, default, false);
        var a = go.AddComponent<Altar>();
        a._rng = rng;
        a._runeOn = RoomArea.Tint(ev.stoneMaterial, new Color(0.75f, 0.55f, 1f), 2.5f);
        a._runeOff = RoomArea.Tint(ev.stoneMaterial, new Color(0.15f, 0.14f, 0.16f));
        a._rune = Prims.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0.305f), new Vector3(0.32f, 0.32f, 0.01f), a._runeOn, false, new Vector3(0f, 0f, 45f), false).GetComponent<Renderer>();
        var lg = new GameObject("AltarLight");
        lg.transform.SetParent(t, false);
        lg.transform.localPosition = new Vector3(0f, 1.4f, 0.2f);
        a._light = lg.AddComponent<Light>();
        a._light.type = LightType.Point;
        a._light.color = new Color(0.7f, 0.55f, 1f);
        a._light.range = 3.5f;
        a._light.intensity = 0.7f;
        a._light.shadows = LightShadows.None;
        a._hum = SoundFX.Loop(SoundFX.Hum, t, Vector3.up * 0.8f, 0.08f, 10f);
        return a;
    }

    static Inventory Bag(Interactor who) => who != null ? who.Owner.GetComponentInChildren<Inventory>() : null;

    public string GetPrompt(Interactor who)
    {
        var bag = Bag(who);
        return bag != null && bag.Selected >= 0 ? $"Ofrecer {bag.Items[bag.Selected].name}… ¿bendición o maldición? (I: elegir otro)" : null;
    }

    public bool CanInteract(Interactor who)
    {
        var bag = Bag(who);
        return uses > 0 && _on == null && _done == null && bag != null && bag.Selected >= 0;
    }

    public void Interact(Interactor who)
    {
        var bag = Bag(who);
        if (!CanInteract(who)) return;
        var go = bag.Items[bag.Selected].stored;
        if (!bag.Drop(bag.Selected, true)) return;
        // Encima del altar y quieto (Drop lo suelta delante, con velocidad).
        var at = TopCenter + Vector3.up * 0.2f;
        go.transform.SetPositionAndRotation(at, transform.rotation);
        var rb = go.GetComponent<Rigidbody>();
        if (rb != null) { rb.position = at; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
    }

    public string GetHint(Interactor who) => uses <= 0 ? "Altar apagado" : _on != null || _done != null ? null : "Altar: trae un objeto en la bolsa para ofrecerlo";

    void Update()
    {
        if (uses <= 0) return;
        _light.intensity = 0.6f + 0.15f * Mathf.Sin(Time.time * 2f);
        // ¿Hay un objeto de botín quieto encima?
        LootItem found = null;
        int n = Physics.OverlapBoxNonAlloc(TopCenter + transform.up * 0.2f, new Vector3(0.6f, 0.22f, 0.34f), Overlap, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n && found == null; i++)
        {
            var li = Overlap[i] != null ? Overlap[i].GetComponentInParent<LootItem>() : null;
            if (li == null) continue;
            var rb = li.GetComponent<Rigidbody>();
            var g = li.GetComponent<Grabbable>();
            if ((rb == null || rb.linearVelocity.sqrMagnitude < 0.04f) && (g == null || !g.IsHeld)) found = li;
        }
        if (_done != null && (!_done.isActiveAndEnabled || RoomArea.Flat(_done.transform.position - TopCenter).magnitude > 0.9f)) _done = null;
        if (found == _done) found = null;
        if (found != _on) { _on = found; _onFor = 0f; }
        if (_on == null) return;
        _onFor += Time.deltaTime;
        if (Random.value < 0.3f) Motes.Sparks(_on.transform.position, 1);
        if (_onFor >= settleTime) Consecrate(_on);
    }

    void Consecrate(LootItem item)
    {
        var before = item.effect;
        bool bless = _rng.Range(100) < 55;
        ItemEffect fx;
        int guard = 0;
        do fx = bless ? (ItemEffect)((int)ItemEffect.Ligereza + _rng.Range(9)) : (ItemEffect)((int)ItemEffect.Pesadez + _rng.Range(7));
        while (fx == before && guard++ < 10);
        item.effect = fx;
        item.effectRolled = true;
        var old = item.transform.Find("AuraGlow");
        if (old != null) { old.name = "AuraGlow_old"; Destroy(old.gameObject); }
        ItemEffects.AddGlow(item);
        uses--;
        _on = null;
        _done = item;
        SoundFX.Play(SoundFX.Chime, TopCenter, 0.8f, bless ? 1.2f : 0.7f, 20f);
        Noise.Emit(TopCenter, 0.5f, NoiseKind.Other, gameObject);
        for (int i = 0; i < 12; i++) Motes.Emit(item.transform.position, Random.insideUnitSphere * 1.2f + Vector3.up, 0.8f, 0.03f, Motes.sparkMaterial, 1f);
        var rb = item.GetComponent<Rigidbody>();
        if (rb != null) rb.AddForce(Vector3.up * 1.5f, ForceMode.VelocityChange);
        PlaytestLog.Write("ALTAR", $"{item.displayName}: {ItemEffects.Name(before)} → {ItemEffects.Name(fx)} ({(bless ? "bendito" : "maldito")}). Quedan {uses} uso(s).");
        if (uses <= 0)
        {
            _rune.sharedMaterial = _runeOff;
            _light.enabled = false;
            if (_hum != null) Destroy(_hum.gameObject);
        }
    }
}
