using UnityEngine;

/// <summary>
/// Un carbón encendido suelto (lo que sale de un brasero volcado): objeto físico pequeño que rueda o da tumbos,
/// brilla y tiene su llamita. Mientras arde prende lo inflamable que toca (aceite, barriles...) con su Flammable;
/// el daño a quien lo pisa lo hace su <see cref="EmberGroup"/>.
/// Se va apagando al final de su vida ('burnTime' de su Flammable, ~10 s), se queda negro un rato y desaparece.
/// Hay dos formas en el prefab: redondo (rueda más) y trozo (da tumbos y se para antes).
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(Flammable))]
public class Ember : MonoBehaviour
{
    public Renderer roundVisual;
    public Renderer chunkVisual;
    public Collider roundCollider;
    public Collider chunkCollider;
    public Transform flame;
    public Color hot = new Color(1f, 0.42f, 0.08f);
    public float glow = 4f;
    public Color dead = new Color(0.07f, 0.06f, 0.05f);
    [Tooltip("Segundos que se queda apagado (negro) antes de desaparecer.")]
    public float ashTime = 4f;

    Flammable _fire;
    Rigidbody _body;
    public Flammable Fire => _fire != null ? _fire : (_fire = GetComponent<Flammable>());
    public Rigidbody Body => _body != null ? _body : (_body = GetComponent<Rigidbody>());
    public bool Lit => Fire.IsBurning;
    public bool Round { get; private set; }
    public Collider Collider => Round ? roundCollider : chunkCollider;
    Renderer Visual => Round ? roundVisual : chunkVisual;

    MaterialPropertyBlock _mpb;
    float _dark = -1f;
    float _seed;
    Vector3 _flameScale;

    void Awake()
    {
        if (flame != null) _flameScale = flame.localScale;
        _seed = (transform.position.x * 13.1f + transform.position.z * 7.7f) % 100f;
    }

    void OnEnable() { Fire.BurnedOut -= OnBurnedOut; Fire.BurnedOut += OnBurnedOut; }
    void OnDisable() { if (_fire != null) _fire.BurnedOut -= OnBurnedOut; }

    /// <summary>Forma (redondo o trozo) y tamaño.</summary>
    public void SetShape(bool round, float size, float mass)
    {
        Round = round;
        if (roundVisual != null) roundVisual.gameObject.SetActive(round);
        if (chunkVisual != null) chunkVisual.gameObject.SetActive(!round);
        if (roundCollider != null) roundCollider.enabled = round;
        if (chunkCollider != null) chunkCollider.enabled = !round;
        transform.localScale = Vector3.one * size;
        Body.mass = mass;
        Body.angularDamping = round ? 1f : 2.5f;   // lo redondo sigue rodando, el trozo se para
    }

    void OnBurnedOut(Flammable f)
    {
        f.canIgnite = false;
        _dark = 0f;
        Refresh();
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        if (_dark >= 0f)
        {
            _dark += Time.deltaTime;
            if (_dark >= ashTime) { Destroy(gameObject); return; }
        }
        Refresh();
    }

    /// <summary>Brillo según la vida que le queda (se apaga en el último 40 %), con parpadeo.</summary>
    public void Refresh()
    {
        float k = 0f;
        if (Fire.IsBurning)
        {
            float life = Fire.burnTime > 0f ? 1f - Fire.BurningFor / Fire.burnTime : 1f;
            k = Mathf.Clamp01(life / 0.4f) * (0.7f + 0.3f * Mathf.PerlinNoise(Time.time * 3f + _seed, _seed));
        }
        var r = Visual;
        if (r != null)
        {
            _mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor("_BaseColor", Color.Lerp(dead, hot * 0.6f, k));
            _mpb.SetColor("_EmissionColor", hot * glow * k);
            r.SetPropertyBlock(_mpb);
        }
        if (flame != null && Fire.IsBurning)
        {
            if (_flameScale == Vector3.zero) _flameScale = flame.localScale;
            float s = Mathf.Clamp01(k * 1.4f) * (0.8f + 0.4f * Mathf.PerlinNoise(Time.time * 9f, _seed));
            flame.localScale = _flameScale * s;
            flame.rotation = Quaternion.identity;   // la llama siempre hacia arriba, aunque el carbón ruede
            flame.position = transform.position + Vector3.up * (_flameScale.y * s * 0.5f);
        }
    }
}
