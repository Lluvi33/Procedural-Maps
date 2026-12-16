using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Palanca de pared (2026-12-16): F la baja y dispara sus mecanismos (p. ej. soltar la jaula colgada). Una vez.</summary>
public class Lever : MonoBehaviour, IInteractable
{
    public static Func<Lever, GameObject, bool> PullRequest = (l, by) => { l.Pull(by); return true; };

    public readonly List<IMechanism> Targets = new List<IMechanism>();
    public bool Pulled { get; private set; }
    Transform _handle;
    float _angle;

    public static Lever Create(Vector3 wallPoint, Vector3 wallNormal, Transform parent, Material wood, Material iron)
    {
        var go = new GameObject("TrapLever");
        go.transform.SetPositionAndRotation(wallPoint, Quaternion.LookRotation(wallNormal, Vector3.up));
        go.transform.SetParent(parent, true);
        var t = go.transform;
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0f, 0f, 0.03f), new Vector3(0.22f, 0.36f, 0.06f), iron, true);
        var pivot = new GameObject("Handle").transform;
        pivot.SetParent(t, false);
        pivot.localPosition = new Vector3(0f, 0f, 0.07f);
        Prims.Part(pivot, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f), new Vector3(0.05f, 0.2f, 0.05f), wood, true);
        Prims.Part(pivot, PrimitiveType.Sphere, new Vector3(0f, 0.42f, 0f), new Vector3(0.09f, 0.09f, 0.09f), iron);
        var l = go.AddComponent<Lever>();
        l._handle = pivot;
        l._angle = 35f;
        pivot.localRotation = Quaternion.Euler(l._angle, 0f, 0f);
        return l;
    }

    public string GetPrompt(Interactor who) => Pulled ? null : "Bajar palanca";
    public bool CanInteract(Interactor who) => !Pulled;
    public void Interact(Interactor who) => PullRequest(this, who != null ? who.Owner.gameObject : null);

    public void Pull(GameObject by)
    {
        if (Pulled) return;
        Pulled = true;
        Noise.Emit(transform.position, 0.6f, NoiseKind.Other, gameObject);
        var what = new List<string>();
        foreach (var t in Targets) { if (t == null) continue; t.Activate(by); what.Add(t.Describe); }
        PlaytestLog.Write("TRAMPA", $"Palanca bajada por {Prims.Who(by)} → {string.Join(", ", what)}.");
    }

    void Update()
    {
        if (_handle == null) return;
        _angle = Mathf.MoveTowards(_angle, Pulled ? 145f : 35f, Time.deltaTime * 400f);
        _handle.localRotation = Quaternion.Euler(_angle, 0f, 0f);
    }
}
