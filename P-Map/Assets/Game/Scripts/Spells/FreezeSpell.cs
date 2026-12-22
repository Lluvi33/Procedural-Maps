using UnityEngine;

/// <summary>
/// Pergamino de Hielo (2026-12-22; documento: "congelación"): una ráfaga de frío en cono hacia donde miras.
/// - Congela a los monstruos <see cref="freezeTime"/> s (<see cref="MonsterAI.Freeze"/>); el fuego los descongela antes. Al Cinder lo
///   apaga y solo lo para un momento.
/// - Apaga los fuegos que pilla (también la mecha de una sala trampa).
/// - En una sala que se inunda, congela el agua un rato: deja de subir.
/// Lo que está detrás de una pared no se congela.
/// </summary>
[CreateAssetMenu(menuName = "ProcGen/Hechizos/Hielo")]
public class FreezeSpell : Spell
{
    public float range = 9f;
    [Tooltip("Mitad del ángulo del cono (grados).")]
    public float halfAngle = 28f;
    public float freezeTime = 6f;
    public float waterFreezeTime = 15f;
    public Material iceMaterial;

    void Reset()
    {
        displayName = "Hielo";
        color = new Color(0.65f, 0.95f, 1f);
        cooldown = 2f;
    }

    bool InCone(Vector3 from, Vector3 dir, Vector3 p)
    {
        var d = p - from;
        return d.magnitude <= range && Vector3.Angle(dir, d) <= halfAngle;
    }

    /// <summary>¿Pilla al monstruo? Basta con una parte del cuerpo; pegado a ti y delante, siempre (playtest 7: a 1 m se quedaba fuera del cono).</summary>
    bool Catches(Vector3 from, Vector3 dir, MonsterAI m, Component owner)
    {
        var to = RoomArea.Flat(m.transform.position - from);
        bool close = to.magnitude < 2.4f && Mathf.Abs(m.transform.position.y - from.y) < 3f && Vector3.Dot(to.normalized, RoomArea.Flat(dir).normalized) > 0.3f;
        for (int i = 0; i < 4; i++)
        {
            var p = m.transform.position + Vector3.up * (m.eyeHeight * (0.2f + 0.27f * i));
            if ((close || InCone(from, dir, p)) && FireSystem.Clear(from, p, owner, m)) return true;
        }
        return false;
    }

    public override bool Cast(SpellCaster caster)
    {
        var from = caster.eye.position;
        var dir = caster.Forward;
        var src = caster.owner != null ? caster.owner.gameObject : null;
        int iced = 0, fires = 0;
        for (int i = MonsterAI.All.Count - 1; i >= 0; i--)
        {
            if (i >= MonsterAI.All.Count) continue;
            var m = MonsterAI.All[i];
            if (m == null || m.Current == MonsterAI.State.Dead) continue;
            if (!Catches(from, dir, m, caster.owner)) continue;
            var cinder = m.GetComponent<CinderTraits>();
            if (cinder != null) cinder.Douse(src);
            m.Freeze(cinder != null ? freezeTime * 0.3f : freezeTime, iceMaterial);
            iced++;
        }
        for (int i = Flammable.All.Count - 1; i >= 0; i--)
        {
            if (i >= Flammable.All.Count) continue;
            var f = Flammable.All[i];
            if (f == null || !f.IsBurning || (caster.owner != null && f.transform.IsChildOf(caster.owner))) continue;   // la antorcha del que lo lanza, no
            var p = f.FirePosition;
            if (!InCone(from, dir, p) || !FireSystem.Clear(from, p, caster.owner, f)) continue;
            f.SetBurning(false);
            fires++;
        }
        bool water = false;
        var ev = DungeonEvents.Current;
        if (ev != null)
            foreach (var t in ev.Traps)
                if (t != null && t.Room.Contains(from) && t.FreezeWater(waterFreezeTime, iceMaterial)) water = true;
        // Escarcha: se ve por dónde ha pasado.
        for (int i = 0; i < 70; i++)
        {
            var d = Quaternion.AngleAxis(Random.Range(0f, 360f), dir) * Quaternion.AngleAxis(Random.Range(0f, halfAngle), caster.eye.right) * dir;
            Motes.Emit(from + dir * 0.6f + d * 0.3f, d * Random.Range(6f, 15f), Random.Range(0.3f, 0.65f), Random.Range(0.02f, 0.05f), iceMaterial, 1f);
        }
        SoundFX.Play(SoundFX.Ice, from + dir * 2f, 0.9f, 1f, 25f);
        PlaytestLog.Write("PERGAMINO", $"Hielo: congela {iced} monstruo(s), apaga {fires} fuego(s){(water ? ", congela el agua de la sala" : "")}.");
        return true;
    }
}
