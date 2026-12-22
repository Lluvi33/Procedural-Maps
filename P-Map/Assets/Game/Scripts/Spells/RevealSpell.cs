using ProcGen;
using UnityEngine;

/// <summary>
/// Pergamino de prueba (2026-12-16): Revelación. Descubre el mapa entero (Tab) y durante <see cref="duration"/> s marca en
/// pantalla, a través de las paredes, los monstruos (rojo), el objeto del encargo (dorado) y el botín cercano (amarillo).
/// </summary>
[CreateAssetMenu(menuName = "ProcGen/Hechizos/Revelación")]
public class RevealSpell : Spell
{
    public float duration = 15f;
    [Tooltip("Botín marcado hasta esta distancia (m).")]
    public float lootRange = 30f;

    void Reset()
    {
        displayName = "Revelación";
        color = new Color(0.95f, 0.85f, 0.3f);
        cooldown = 1f;
    }

    public override bool Cast(SpellCaster caster)
    {
        var map = FindAnyObjectByType<DungeonMap>();
        var b = FindAnyObjectByType<MapBuilder>();
        if (map != null && b != null) for (int i = 0; i < b.Instances.Count; i++) map.Visit(i);
        var marks = new GameObject("RevealMarkers").AddComponent<RevealMarkers>();
        marks.Init(this, caster.eye);
        // Para el registro: dónde estaba cada monstruo.
        string mons = "";
        foreach (var m in MonsterAI.All)
            if (m != null && m.Current != MonsterAI.State.Dead)
                mons += $" {m.name}:{m.Current}@{Vector3.Distance(m.transform.position, caster.eye.position):0}m";
        PlaytestLog.Write("PERGAMINO", $"Revelación: mapa descubierto ({(b != null ? b.Instances.Count : 0)} módulos). Monstruos:{(mons.Length > 0 ? mons : " ninguno")}.");
        return true;
    }
}
