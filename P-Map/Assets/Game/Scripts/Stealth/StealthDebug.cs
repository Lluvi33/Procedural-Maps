using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Vista de pruebas de los sentidos (V la enciende y apaga): cono de visión, círculo hasta donde te oye andar, rayos al cuerpo
/// (verde = tapado, rojo = lo ve), última posición conocida y, encima de cada monstruo, su estado y la detección acumulada.
/// </summary>
public class StealthDebug : MonoBehaviour
{
    readonly List<LineRenderer> _lines = new List<LineRenderer>();
    int _used;
    bool _on;
    Material _mat;
    GUIStyle _style;
    readonly Vector3[] _pts = new Vector3[33];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var b = FindFirstObjectByType<MapBuilder>();
        if (b != null && b.GetComponent<StealthDebug>() == null) b.gameObject.AddComponent<StealthDebug>();
    }

    LineRenderer Line(Color c, int points, float width = 0.03f)
    {
        if (_used == _lines.Count)
        {
            var go = new GameObject("SenseLine");
            go.transform.SetParent(transform, false);
            var n = go.AddComponent<LineRenderer>();
            if (_mat == null) _mat = new Material(Shader.Find("Sprites/Default"));
            n.sharedMaterial = _mat;
            n.useWorldSpace = true;
            n.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _lines.Add(n);
        }
        var l = _lines[_used++];
        l.enabled = true;
        l.startColor = l.endColor = c;
        l.startWidth = l.endWidth = width;
        l.positionCount = points;
        return l;
    }

    void Segment(Vector3 a, Vector3 b, Color c, float w = 0.02f) { var l = Line(c, 2, w); l.SetPosition(0, a); l.SetPosition(1, b); }

    void LateUpdate()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.vKey.wasPressedThisFrame) _on = !_on;
        _used = 0;
        var p = DungeonEvents.Player;
        if (_on && p != null)
        {
            var vis = PlayerVisibility.Of(p);
            foreach (var m in MonsterAI.All)
            {
                if (m == null || m.Current == MonsterAI.State.Dead || (m.transform.position - p.position).sqrMagnitude > 900f) continue;
                var c = Color.Lerp(Color.yellow, Color.red, m.Hunting ? 1f : m.Detection);
                var at = m.transform.position + Vector3.up * 0.15f;
                if (m.visionRange > 0f)
                {
                    float r = m.SightRange(vis);
                    _pts[0] = _pts[32] = at;
                    for (int i = 0; i < 31; i++) _pts[i + 1] = at + Quaternion.Euler(0f, Mathf.Lerp(-0.5f, 0.5f, i / 30f) * m.SightAngle, 0f) * m.transform.forward * r;
                    Line(c, 33).SetPositions(_pts);
                }
                float ear = m.hearingRadius * m.Profile.hearingSensitivity * PlayerNoise.WalkLoudness;
                for (int i = 0; i < 33; i++) _pts[i] = at + Quaternion.Euler(0f, i * 360f / 32f, 0f) * Vector3.forward * ear;
                Line(new Color(0.4f, 0.7f, 1f, 0.5f), 33, 0.015f).SetPositions(_pts);
                if (RoomArea.Flat(p.position - m.transform.position).magnitude < Mathf.Max(4f, m.visionRange))
                    for (int i = 0; i < PlayerVisibility.Points.Length; i++)
                    {
                        var q = vis.Point(i, m.Eye);
                        Segment(m.Eye, q, m.Unblocked(q, p) ? Color.red : Color.green, 0.008f);
                    }
                if (m.Hunting || m.Current == MonsterAI.State.Search || m.Current == MonsterAI.State.Inspect)
                    Segment(m.LastKnown, m.LastKnown + Vector3.up * 2.5f, Color.magenta, 0.06f);
            }
        }
        for (int i = _used; i < _lines.Count; i++) _lines[i].enabled = false;
    }

    void OnGUI()
    {
        if (!_on) return;
        var cam = Camera.main;
        if (cam == null) return;
        if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
        foreach (var m in MonsterAI.All)
        {
            if (m == null || m.Current == MonsterAI.State.Dead) continue;
            var s = cam.WorldToScreenPoint(m.Eye + Vector3.up * 0.7f);
            if (s.z < 0f || s.z > 30f) continue;
            GUI.Label(new Rect(s.x - 150f, Screen.height - s.y - 20f, 300f, 40f), $"{m.name}: {m.Current} · {m.Detection * 100f:0} %\n{m.Reason}", _style);
        }
        GUI.Label(new Rect(0f, 84f, Screen.width, 22f), "SENTIDOS (V): amarillo = hasta donde te ve ahora · azul = hasta donde te oye andar · morado = donde cree que estás", _style);
    }
}
