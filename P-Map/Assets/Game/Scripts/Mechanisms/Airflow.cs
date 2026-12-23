using UnityEngine;

/// <summary>
/// Aire que choca con las cosas (2026-12-23, el usuario: "solo apagarlo si el aire impacta la antorcha directamente... hacer un cálculo de
/// que si aire colisiona con fuente de fuego = se apaga"). No hay reglas por postura: se lanzan rayos desde la llama hacia donde viene el
/// viento y se cuenta cuántos llegan sin encontrar nada. Vale cualquier cosa sólida: tu cuerpo, otro jugador, un monstruo, una puerta,
/// un armario, una esquina. Igual para todos los fuegos.
/// </summary>
public static class Airflow
{
    /// <summary>Hasta dónde protege algo a la llama que tiene detrás (m): más lejos, el aire vuelve a juntarse.</summary>
    public const float Lee = 2.5f;
    /// <summary>Medio ancho de una persona para el aire (m): hombros y brazos, más que su cápsula de choque (0,35).</summary>
    public const float BodyHalfWidth = 0.55f;
    /// <summary>Con esta parte del aire o menos, la llama aguanta.</summary>
    public const float Safe = 0.4f;

    static readonly RaycastHit[] Hits = new RaycastHit[32];
    static readonly Vector2[] Spots = { new Vector2(0f, 0f), new Vector2(-0.12f, 0f), new Vector2(0.12f, 0f), new Vector2(0f, 0.12f), new Vector2(0f, -0.1f) };

    /// <summary>Parte del aire (0-1) que da en 'flame' con el viento yendo hacia 'dir'; 'from' = metros hasta donde nace.</summary>
    public static float Exposure(Vector3 flame, Vector3 dir, float from, Component self)
    {
        float len = Mathf.Min(from, Lee);
        if (len <= 0.02f) return 1f;
        var side = Vector3.Cross(Vector3.up, dir);
        int open = 0;
        foreach (var s in Spots) if (Open(flame + side * s.x + Vector3.up * s.y, -dir, len, self)) open++;
        return open / (float)Spots.Length;
    }

    /// <summary>¿Llega el aire de 'a' a 'b'? Solo cuenta la mazmorra; los cuerpos los mira <see cref="Exposure"/>.</summary>
    public static bool Reaches(Vector3 a, Vector3 b, Component self)
    {
        var d = b - a;
        float len = d.magnitude;
        if (len < 1e-3f) return true;
        int n = Physics.RaycastNonAlloc(a, d / len, Hits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Hits[i].collider;
            if (Mine(c, self) || c is CharacterController || c.GetComponentInParent<MonsterAI>() != null) continue;
            return false;
        }
        return true;
    }

    static bool Open(Vector3 p, Vector3 up, float len, Component self)
    {
        int n = Physics.RaycastNonAlloc(p, up, Hits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) if (!Mine(Hits[i].collider, self) && !(Hits[i].collider is CharacterController)) return false;
        // Cuerpos de jugadores (el tuyo también): un cilindro del ancho de los hombros, del suelo a la coronilla.
        foreach (var body in PlayerBodies())
        {
            if (body == null || !body.enabled) continue;
            var c = body.transform.TransformPoint(body.center);
            if (Mathf.Abs(p.y - c.y) > body.height * 0.5f + 0.1f) continue;
            var to = new Vector3(c.x - p.x, 0f, c.z - p.z);
            float along = Vector3.Dot(to, up);
            if (along <= 0f || along > len) continue;   // no está entre el viento y la llama
            if ((to - up * along).magnitude < BodyHalfWidth) return false;
        }
        return true;
    }

    static CharacterController[] _bodies = new CharacterController[0];
    static float _bodiesAt = -1f;

    static CharacterController[] PlayerBodies()
    {
        if (_bodiesAt < 0f || Time.time < _bodiesAt || Time.time - _bodiesAt > 1f)
        {
            _bodies = Object.FindObjectsByType<CharacterController>(FindObjectsSortMode.None);
            _bodiesAt = Time.time;
        }
        return _bodies;
    }

    /// <summary>De lo que arde (la antorcha, el brasero y su pie, el mueble).</summary>
    static bool Mine(Collider c, Component self)
    {
        if (self == null) return false;
        if (c.transform.IsChildOf(self.transform)) return true;
        if (self is Flammable f && f.lineOfSightIgnore != null && c.transform.IsChildOf(f.lineOfSightIgnore)) return true;
        var rb = self.GetComponentInParent<Rigidbody>();
        return rb != null && c.attachedRigidbody == rb;
    }
}
