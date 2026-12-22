using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Mimic (2026-12-16; guía: "se camufla como loot o mobiliario"): un cofre normal (<see cref="LootChest"/>) que al
/// intentar abrirlo muerde a quien está cerca y se convierte en monstruo (<see cref="MonsterAI"/>): persigue a saltitos
/// mordiendo con la tapa. Al morir suelta un botín bueno. Pista: si te acercas, la tapa "respira" un poco.
/// Lo pone <see cref="DungeonMechanics"/> (algunos cofres del mapa, nunca en la sala inicial).
/// </summary>
public class Mimic : MonoBehaviour
{
    public float biteDamage = 15f;   // 25 hasta el playtest 4: con el golpe siguiente quitaba 43 en menos de 1 s
    public float health = 60f;
    public GameObject reward;
    public Material teethMaterial, tongueMaterial;

    public bool IsAwake { get; private set; }
    LootChest _chest;
    Transform _lid;
    float _breath;
    MonsterAI _ai;

    public static void HookOpen()
    {
        if (_hooked) return;
        _hooked = true;
        var prev = LootChest.OpenRequest;
        LootChest.OpenRequest = c =>
        {
            var m = c != null ? c.GetComponent<Mimic>() : null;
            if (m != null && !m.IsAwake) { m.Wake(); return true; }
            return prev(c);
        };
    }
    static bool _hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHook() => _hooked = false;

    void Start()
    {
        _chest = GetComponent<LootChest>();
        _lid = _chest != null ? _chest.lid : null;
        var h = GetComponent<Health>();   // un cofre normal aguanta golpes (Matter); este se despierta
        if (h != null) h.Damaged += OnHitAsleep;
    }

    void OnHitAsleep(Health h, DamageInfo d) { if (!IsAwake && this != null) Wake(); }
    void OnDestroy() { var h = GetComponent<Health>(); if (h != null) h.Damaged -= OnHitAsleep; }

    void Update()
    {
        if (_lid == null) return;
        if (!IsAwake)
        {
            // Respira si hay alguien cerca (a ≤ 3,5 m): la tapa se entreabre 4° y vuelve.
            var cam = Camera.main;
            bool near = cam != null && Vector3.Distance(cam.transform.position, transform.position) < 3.5f;
            _breath = near ? _breath + Time.deltaTime : 0f;
            float a = near ? Mathf.Max(0f, Mathf.Sin(_breath * 2.2f)) * 4f : 0f;
            _lid.localRotation = Quaternion.Euler(-a, 0f, 0f);
            return;
        }
        // Despierto: muerde (más deprisa al atacar).
        bool attacking = _ai != null && _ai.Current == MonsterAI.State.Attack;
        float speed = attacking ? 18f : 7f;
        _lid.localRotation = Quaternion.Euler(-(10f + 35f * Mathf.Abs(Mathf.Sin(Time.time * speed))), 0f, 0f);
    }

    /// <summary>Se despierta: muerde al más cercano y pasa a ser un monstruo.</summary>
    public void Wake()
    {
        if (IsAwake) return;
        IsAwake = true;
        var wood = GetComponent<BurnableWood>();
        if (wood != null) wood.ComeAlive();   // sigue siendo de madera: el fuego le hace daño
        var content = _chest != null ? _chest.Content : null;
        if (reward == null) reward = content;
        // Ya no es un cofre ni se agarra.
        var grab = GetComponent<Grabbable>();
        if (grab != null) { grab.ForceRelease(); Destroy(grab); }
        if (_chest != null) Destroy(_chest);
        var rb = GetComponent<Rigidbody>();
        if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = true;   // la tapa también muerde
        Teeth();

        // Mordisco al que tenga más cerca.
        FirstPersonController victim = null;
        float best = 3f;
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
        {
            float d = Vector3.Distance(p.transform.position, transform.position);
            if (d < best && !p.IsDead) { best = d; victim = p; }
        }
        if (victim != null)
        {
            var dir = (victim.transform.position - transform.position); dir.y = 0f; dir = dir.normalized + Vector3.up * 0.3f;
            var vh = victim.GetComponent<Health>(); if (vh != null) vh.Damage(new DamageInfo(biteDamage, DamageType.Pierce, victim.transform.position + Vector3.up, dir * 5f, gameObject));
            victim.Push(dir * 5f);
        }
        Noise.Emit(transform.position, 1.2f, NoiseKind.Attack, gameObject);
        PlaytestLog.Write("MONSTRUO", $"¡Mimic! {name} muerde a {(victim != null ? victim.name : "nadie")} ({biteDamage:0}) y despierta.");

        // Monstruo: agente pequeño, vista ancha, persigue rápido y muerde de cerca.
        var h = GetComponent<Health>();
        if (h == null) h = gameObject.AddComponent<Health>();
        h.max = health;
        h.Revive();
        var agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 0.45f;
        agent.height = 0.7f;
        agent.speed = 4.6f;
        agent.acceleration = 20f;
        agent.angularSpeed = 540f;
        agent.stoppingDistance = 0.4f;
        if (NavMesh.SamplePosition(transform.position, out var hit, 2f, NavMesh.AllAreas)) agent.Warp(hit.position);
        _ai = gameObject.AddComponent<MonsterAI>();
        _ai.visionRange = 7f;
        _ai.visionAngle = 220f;
        _ai.eyeHeight = 0.5f;
        _ai.hearingRadius = 12f;
        _ai.wanderSpeed = 1.5f;
        _ai.investigateSpeed = 3.5f;
        _ai.chaseSpeed = 4.6f;
        _ai.maxChaseTime = 14f;
        _ai.attackRange = 1.4f;
        _ai.attackDamage = 18f;
        _ai.attackWindup = 0.3f;
        _ai.attackRecover = 0.45f;
        _ai.attackCooldown = 0.7f;
        _ai.attackArc = 80f;
        _ai.corpseTime = 2f;
        h.Died += OnDied;
        if (victim != null) StartCoroutine(ChaseNextFrame(victim.transform));
    }

    IEnumerator ChaseNextFrame(Transform t)
    {
        yield return null;   // tras el Start del MonsterAI (que lo pone a merodear)
        yield return null;
        if (_ai != null) _ai.StartChase(t);
    }

    void OnDied(Health h, DamageInfo d)
    {
        if (reward != null)
        {
            var item = Instantiate(reward, transform.position + Vector3.up * 0.4f, transform.rotation, transform.parent);
            item.name = reward.name;
        }
        PlaytestLog.Write("MONSTRUO", $"Mimic {name} muere y suelta {(reward != null ? reward.name.Replace("PG_Loot_", "") : "nada")}.");
    }

    void Teeth()
    {
        if (_lid == null) return;
        // Dientes en el borde de la tapa y de la caja, y una lengua.
        for (int i = 0; i < 7; i++)
        {
            float x = -0.33f + i * 0.11f;
            Prims.Part(_lid, PrimitiveType.Cube, new Vector3(x, -0.02f, 0.5f), new Vector3(0.04f, 0.07f, 0.03f), teethMaterial, false, new Vector3(0f, 0f, 45f));
            Prims.Part(transform, PrimitiveType.Cube, new Vector3(x + 0.05f, 0.43f, 0.22f), new Vector3(0.04f, 0.07f, 0.03f), teethMaterial, false, new Vector3(0f, 0f, 45f));
        }
        Prims.Part(transform, PrimitiveType.Cube, new Vector3(0f, 0.3f, 0.2f), new Vector3(0.18f, 0.03f, 0.35f), tongueMaterial, false, new Vector3(-20f, 0f, 0f));
    }
}
