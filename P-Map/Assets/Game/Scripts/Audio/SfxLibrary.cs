using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sonidos de verdad para sustituir a los sintetizados (2026-12-18). Opcional: crea uno con
/// Assets → Create → Dungeon → Sfx Library, guárdalo como <c>Assets/Resources/SfxLibrary.asset</c> y pon clips en los
/// sonidos que quieras cambiar (varios = uno al azar cada vez). Los que no tengan clips siguen sintetizados.
/// </summary>
[CreateAssetMenu(menuName = "Dungeon/Sfx Library", fileName = "SfxLibrary")]
public class SfxLibrary : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public SfxId id;
        public AudioClip[] clips = new AudioClip[0];
        [Tooltip("Multiplica el volumen de estos clips (para igualarlos con los demás).")]
        [Range(0f, 2f)] public float volume = 1f;
    }

    public List<Entry> entries = new List<Entry>();

    public Entry Find(SfxId id)
    {
        foreach (var e in entries)
            if (e != null && e.id == id && e.clips != null && e.clips.Length > 0) return e;
        return null;
    }

    public static SfxLibrary Load() => Resources.Load<SfxLibrary>("SfxLibrary");
}
