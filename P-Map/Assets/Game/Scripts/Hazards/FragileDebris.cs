using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Trozo de un suelo frágil roto. Mientras cae no choca con los jugadores (si no, quien cae con el suelo
/// se quedaría enganchado en los trozos); al rato ya choca con ellos, cuando no esté metido dentro de ninguno.
/// Con 'lifetime' > 0 (piedrecitas y los trozos que sobran) se encoge y desaparece.
/// </summary>
public class FragileDebris : MonoBehaviour
{
    [Tooltip("Segundos hasta desaparecer (< 0 = se queda).")]
    public float lifetime = -1f;
    [Tooltip("Segundos sin chocar con los jugadores.")]
    public float solidAfter = 1.2f;

    readonly List<Collider> _ignored = new List<Collider>();
    Collider _col;
    float _age;
    Vector3 _scale;

    /// <summary>Que no choque con ningún jugador (CharacterController) hasta 'solidAfter'.</summary>
    public void IgnorePlayers()
    {
        _col = GetComponent<Collider>();
        if (_col == null) return;
        foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
        {
            Physics.IgnoreCollision(_col, cc, true);
            _ignored.Add(cc);
        }
    }

    void Start() => _scale = transform.localScale;

    void Update()
    {
        _age += Time.deltaTime;
        if (lifetime > 0f)
        {
            float left = lifetime - _age;
            if (left <= 0f) { Destroy(gameObject); return; }
            if (left < 0.8f) transform.localScale = _scale * (left / 0.8f);
        }
        if (_ignored.Count == 0 || _age < solidAfter || _col == null) return;
        for (int i = _ignored.Count - 1; i >= 0; i--)
        {
            var c = _ignored[i];
            if (c == null) { _ignored.RemoveAt(i); continue; }
            if (_col.bounds.Intersects(c.bounds)) continue;   // aún dentro del jugador: espera a que se aparte
            Physics.IgnoreCollision(_col, c, false);
            _ignored.RemoveAt(i);
        }
    }
}
