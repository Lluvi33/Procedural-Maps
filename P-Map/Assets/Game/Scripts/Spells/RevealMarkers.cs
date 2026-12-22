using System.Collections.Generic;
using UnityEngine;

/// <summary>Marcas en pantalla del pergamino de Revelación (a través de paredes), con la distancia.</summary>
public class RevealMarkers : MonoBehaviour
{
    float _end, _duration;
    Transform _eye;
    readonly List<Transform> _loot = new List<Transform>();
    GUIStyle _style;

    public void Init(RevealSpell spell, Transform eye)
    {
        _eye = eye;
        _duration = spell.duration;
        _end = Time.time + spell.duration;
        foreach (var l in FindObjectsByType<LootItem>(FindObjectsSortMode.None))
            if (Vector3.Distance(l.transform.position, eye.position) <= spell.lootRange) _loot.Add(l.transform);
        foreach (var s in FindObjectsByType<SpellPickup>(FindObjectsSortMode.None))
            if (Vector3.Distance(s.transform.position, eye.position) <= spell.lootRange) _loot.Add(s.transform);
    }

    void Update()
    {
        if (Time.time >= _end || _eye == null) Destroy(gameObject);
    }

    void OnGUI()
    {
        var cam = Camera.main;
        if (cam == null || _eye == null) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
        }
        float a = Mathf.Clamp01((_end - Time.time) / 2f);   // se desvanece al final
        foreach (var m in MonsterAI.All)
            if (m != null && m.Current != MonsterAI.State.Dead)
                Mark(cam, m.transform.position + Vector3.up * 2.6f, new Color(1f, 0.15f, 0.1f, a), m.name.Replace("PG_", "").Split('_')[0], 14f);
        var exp = Expedition.Instance;
        if (exp != null && exp.Objective != null)
            Mark(cam, exp.Objective.transform.position + Vector3.up * 1.2f, new Color(1f, 0.8f, 0.2f, a), exp.Objective.displayName, 16f);
        foreach (var t in _loot)
            if (t != null && t.gameObject.activeInHierarchy)
                Mark(cam, t.position + Vector3.up * 0.4f, new Color(1f, 1f, 0.4f, a * 0.8f), null, 8f);
    }

    void Mark(Camera cam, Vector3 world, Color c, string label, float size)
    {
        var sp = cam.WorldToScreenPoint(world);
        if (sp.z <= 0f) return;
        float x = sp.x, y = Screen.height - sp.y;
        GUI.color = c;
        var m = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, new Vector2(x, y));
        GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), Texture2D.whiteTexture);
        GUI.matrix = m;
        if (label != null)
        {
            _style.normal.textColor = c;
            GUI.Label(new Rect(x - 80, y + size * 0.6f, 160, 20), $"{label} {Vector3.Distance(world, _eye.position):0} m", _style);
        }
        GUI.color = Color.white;
    }
}
