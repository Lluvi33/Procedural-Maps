using System;
using UnityEngine;

/// <summary>
/// Cántaro de agua (2026-12-16): como la vasija de aceite pero al revés. Se rompe con un golpe fuerte (lanzarlo), con daño o
/// aplastado y apaga todo lo que arde a ≤ <see cref="splashRadius"/>; deja un charco (<see cref="WaterPuddle"/>) que sigue
/// apagando lo que entra en él un rato. Prefab PG_WaterJar (lo hace DungeonMechanicsSetup a partir de la vasija).
/// Online: <see cref="BreakRequest"/>.
/// </summary>
[RequireComponent(typeof(Health))]
public class WaterJar : MonoBehaviour
{
    public static Func<WaterJar, bool> BreakRequest = j => { j.Break(); return true; };

    public float breakSpeed = 6f;
    public float splashRadius = 1.8f;
    public float puddleRadius = 1.2f;
    public float puddleSeconds = 20f;
    public Material puddleMaterial;

    public bool Broken { get; private set; }
    Health _health;

    void OnEnable()
    {
        _health = GetComponent<Health>();
        _health.Died += OnDied;
    }

    void OnDisable() { if (_health != null) _health.Died -= OnDied; }

    void OnDied(Health h, DamageInfo d) => BreakRequest(this);

    void OnCollisionEnter(Collision c)
    {
        if (Broken || c.relativeVelocity.magnitude < breakSpeed) return;
        var g = GetComponent<Grabbable>();
        if (g != null && g.IsHeld) return;
        BreakRequest(this);
    }

    public void Break()
    {
        if (Broken) return;
        Broken = true;
        var g0 = GetComponent<Grabbable>(); if (g0 != null) g0.ForceRelease();
        var pos = transform.position;
        int n = Water.Douse(pos + Vector3.up * 0.3f, splashRadius, gameObject);
        PlaytestLog.Write("AGUA", $"Cántaro roto: apaga {n} cosa(s) en {splashRadius} m.");
        Noise.Emit(pos, 0.8f, NoiseKind.Impact, gameObject);
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;   // que el charco busque el suelo, no el propio cántaro
        WaterPuddle.Spawn(pos, puddleRadius, puddleSeconds, puddleMaterial, transform.parent);
        Destroy(gameObject);
    }
}
