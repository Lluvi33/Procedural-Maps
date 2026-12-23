using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lo que se ve del jugador (2026-12-22): postura, escondite, luz que le da y puntos del cuerpo a los que miran los monstruos
/// (<see cref="MonsterAI"/> hace los rayos). No hay "invisible": un escondite solo tapa lo que tape de verdad. Se añade solo.
/// Online: lo calcula el host. Ojo: usa las luces encendidas de la escena y MapCulling apaga las lejanas a la cámara local.
/// </summary>
[RequireComponent(typeof(FirstPersonController))]
public class PlayerVisibility : MonoBehaviour
{
    public enum Stance { Standing, Crouching, Prone, Hidden }

    public Stance State { get; private set; }
    /// <summary>Escondite en el que está metido (aunque no cuente como escondido: de pie, puertas abiertas...).</summary>
    public HidingSpot Spot { get; private set; }
    /// <summary>Multiplicador por la luz que le da.</summary>
    public float Light { get; private set; } = 1f;
    /// <summary>Lleva una antorcha encendida en la mano (o está en llamas): se le ve de lejos.</summary>
    public bool Glowing { get; private set; }
    public FirstPersonController Player { get; private set; }

    CharacterController _cc;
    HandTorch _hand;
    HandSword _sword;
    SpellBar _bar;
    float _next, _nextLight, _acted = -99f;

    static readonly List<Light> Lights = new List<Light>();
    static float _lightsAt = -10f;

    public static PlayerVisibility Of(Component player)
    {
        if (player == null) return null;
        var v = player.GetComponent<PlayerVisibility>();
        if (v == null && player.GetComponent<FirstPersonController>() != null) v = player.gameObject.AddComponent<PlayerVisibility>();
        return v;
    }

    void Awake()
    {
        Player = GetComponent<FirstPersonController>();
        _cc = GetComponent<CharacterController>();
        _hand = GetComponentInChildren<HandTorch>(true);
        _sword = GetComponentInChildren<HandSword>(true);
        _bar = GetComponentInChildren<SpellBar>(true);
        if (_sword != null) _sword.HitDone += OnSwing;
        if (_bar != null) _bar.Casted += OnCast;
        Refresh();
    }

    void OnDestroy()
    {
        if (_sword != null) _sword.HitDone -= OnSwing;
        if (_bar != null) _bar.Casted -= OnCast;
    }

    void OnSwing(HandSword s, int hits) => _acted = Time.time;
    void OnCast(SpellBar b, Spell s) { if (s == null || !s.Quiet) _acted = Time.time; }

    void Update()
    {
        if (Time.time < _next) return;
        _next = Time.time + 0.1f;
        Refresh();
    }

    public void Refresh()
    {
        Spot = HidingSpot.At(transform.position + Vector3.up * 0.3f);
        bool low = Player.IsCrouching;
        bool covered = Spot != null && Spot.Covers && (low || Spot.anyStance) && Time.time - _acted > StealthSettings.Current.actionReveals;
        State = covered ? Stance.Hidden : Player.IsProne ? Stance.Prone : low ? Stance.Crouching : Stance.Standing;
        Glowing = (_hand != null && _hand.IsHolding && _hand.Current.IsLit) || GetComponent<OnFire>() != null;
        if (Time.time < _nextLight) return;
        _nextLight = Time.time + 0.2f;
        Light = Exposure();
    }

    float Exposure()
    {
        var s = StealthSettings.Current;
        if (Glowing) return s.ownTorch;
        if (Time.time - _lightsAt > 1f || Time.time < _lightsAt)
        {
            _lightsAt = Time.time;
            Lights.Clear();
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Point || l.type == LightType.Spot) Lights.Add(l);
        }
        var p = transform.TransformPoint(_cc.center);
        float best = 0f;
        foreach (var l in Lights)
        {
            if (l == null || !l.isActiveAndEnabled || l.intensity < 0.3f || l.range < 2f || l.transform.IsChildOf(transform)) continue;
            var d = l.transform.position - p;
            float dist = d.magnitude;
            if (dist >= l.range) continue;
            // La luz que le llega de verdad, como la pinta Unity (intensidad / distancia², a 0 en el alcance), en escala
            // logarítmica como el ojo: 0,05 = a oscuras, 0,2 = penumbra, 1,2 = iluminado.
            float fade = 1f - Mathf.Pow(dist / l.range, 4f);
            float e = (Mathf.Log(Mathf.Max(1e-4f, l.intensity * fade * fade / Mathf.Max(0.05f, dist * dist)), 2f) + 4.5f) / 6.8f;
            if (e <= best) continue;
            // Hasta 0,6 m antes de la luz: su propio brasero o farol no cuenta como obstáculo.
            if (dist > 0.6f && !FireSystem.Clear(p, p + d / dist * (dist - 0.6f), this)) continue;
            best = e;
        }
        return best <= 0.02f ? s.darkness : best < 0.3f ? Mathf.Lerp(s.darkness, s.dim, best / 0.3f) : Mathf.Lerp(s.dim, s.lit, (best - 0.3f) / 0.4f);
    }

    /// <summary>Puntos del cuerpo (cabeza, pecho, vientre, cadera, piernas), lo que cuenta cada uno y a qué lado se mira.</summary>
    public static readonly (float height, float weight, float side)[] Points =
        { (0.93f, 0.3f, 0f), (0.75f, 0.25f, 0.6f), (0.58f, 0.2f, -0.6f), (0.42f, 0.15f, 0.6f), (0.15f, 0.1f, -0.6f) };

    public Vector3 Point(int i, Vector3 from)
    {
        var q = Points[i];
        var side = Vector3.Cross(Vector3.up, RoomArea.Flat(transform.position - from)).normalized;
        float feet = _cc.center.y - _cc.height * 0.5f;
        return transform.position + Vector3.up * (feet + Mathf.Max(0.12f, _cc.height * q.height)) + side * (_cc.radius * q.side);
    }

    // ------------------------------------------------------------------ aviso en pantalla (pruebas)

    GUIStyle _style;

    void OnGUI()
    {
        if (!StealthSettings.Current.showHud || !FirstPersonController.InputLocked || Player.IsDead) return;
        float seen = 0f;
        bool hunted = false;
        foreach (var m in MonsterAI.All)
        {
            if (m == null) continue;
            if (m.Hunting && m.Target == transform) hunted |= m.SeesTarget;
            seen = Mathf.Max(seen, m.DetectionOf(Player));
        }
        if (State == Stance.Standing && seen < 0.02f && !hunted) return;
        if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
        _style.fontSize = Ui.Font(13f);
        string text = State == Stance.Hidden ? $"Escondido ({Spot.label})" : State == Stance.Prone ? "Tumbado" : State == Stance.Crouching ? "Agachado" : "";
        if (Glowing && State != Stance.Standing) text += " · tu llama te delata";
        else if (_hand != null && _hand.Ember) text += " · antorcha tapada";
        else if (Light < 0.3f && State != Stance.Standing) text += " · a oscuras";
        float w = 160f * Ui.S, x = (Screen.width - w) * 0.5f, y = Screen.height - 128f * Ui.S;   // por encima del nombre del pergamino (SpellBar)
        GUI.Label(new Rect(0f, y - 24f * Ui.S, Screen.width, 22f * Ui.S), text, _style);
        if (hunted) seen = 1f;
        if (seen < 0.02f) return;
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(x - 1f, y - 1f, w + 2f, 6f), Texture2D.whiteTexture);
        GUI.color = Color.Lerp(new Color(0.9f, 0.9f, 0.9f, 0.7f), new Color(1f, 0.2f, 0.1f, 0.95f), seen);
        GUI.DrawTexture(new Rect(x + w * 0.5f * (1f - seen), y, w * seen, 4f), Texture2D.whiteTexture);
        GUI.color = old;
    }
}
