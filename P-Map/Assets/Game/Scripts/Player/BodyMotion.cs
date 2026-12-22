using System;
using UnityEngine;

/// <summary>
/// El cuerpo del jugador (2026-12-22, petición: "que sea como en R.E.P.O., que me dé la sensación de que el personaje soy
/// yo, notar el movimiento en mi cuerpo"). Calcula cómo se mueven la cabeza y las manos de alguien que pesa:
/// - pisadas de verdad: zancada según la velocidad (~2 pasos/s andando, ~2,6 corriendo), la cabeza cae al apoyar el pie, el
///   peso pasa de una pierna a la otra, y ningún paso es igual que el anterior;
/// - inercia: la cabeza se queda atrás al arrancar, sigue hacia delante al frenar y se inclina en las curvas;
/// - piernas: absorben los aterrizajes, los escalones y el agacharse;
/// - respiración, que se agita al cansarse;
/// - brazos con su propio peso, que se balancean al revés que las piernas y llegan tarde a todo.
/// La mirada compensa el balanceo (como los ojos): el cuerpo se mueve, pero lo que miras sigue en el centro.
/// Solo cálculo, sin llamadas al motor: se puede simular fuera de Unity. Solo visual; lo que mueve al jugador es
/// <see cref="Accelerate"/> y <see cref="Surge"/>. Muelles en pasos de ≤ 1/240 s: igual a 30 que a 144 FPS.
/// </summary>
public sealed class BodyMotion
{
    /// <summary>Lo que siente el cuerpo en este fotograma.</summary>
    public struct Sense
    {
        /// <summary>Velocidad horizontal real (mundo) y ejes del jugador.</summary>
        public Vector3 velocity, right, forward;
        /// <summary>Velocidad con la que anda (sin empujones): la de las pisadas.</summary>
        public float walk;
        public float verticalSpeed;
        public bool grounded, sliding;
        /// <summary>0-1: agachado, tumbado, peso en las manos, cansancio.</summary>
        public float crouch, prone, load, tired;
        /// <summary>Giro de la vista (grados/s; derecha y arriba positivos).</summary>
        public float yawRate, pitchRate;
        /// <summary>Pendiente en el sentido de la marcha (m de subida por m; bajando, negativa).</summary>
        public float slope;
        /// <summary>Lo que debe bajar la cabeza al agacharse (m).</summary>
        public float eyeDrop;
    }

    /// <summary>Velocidad de referencia andando y corriendo (m/s).</summary>
    public float walkSpeed = 3.2f, runSpeed = 5.4f;

    /// <summary>Pie que apoya (0 izquierdo, 1 derecho) y fuerza (1 = andando).</summary>
    public event Action<int, float> Contact;
    /// <summary>Respiración audible: true = coge aire; fuerza 0-1.</summary>
    public event Action<bool, float> Breath;

    // ---------- salida ----------
    /// <summary>Desplazamiento de la cabeza (m, ejes del jugador), sin contar lo que baja al agacharse.</summary>
    public Vector3 HeadPosition { get; private set; }
    /// <summary>Giro de la cabeza (grados, Euler).</summary>
    public Vector3 HeadEuler { get; private set; }
    /// <summary>Lo que ha bajado la cabeza al agacharse (m), con el muelle de las piernas.</summary>
    public float EyeDrop { get; private set; }
    /// <summary>Empuje de cada zancada: × a la velocidad (±5 %).</summary>
    public float Surge { get; private set; } = 1f;
    public float StepPhase => _phase;
    public float Gait => _gait;
    public float Tired => _tired;

    // ---------- estado ----------
    struct Spring
    {
        public float x, v;
        public void Step(float target, float omega, float zeta, float h)
        {
            v += (-omega * omega * (x - target) - 2f * zeta * omega * v) * h;
            x += v * h;
        }
    }

    float _phase = 0.45f, _gait, _run, _amp = 1f, _ampTo = 1f, _side = 1f, _sideTo = 1f;
    bool _walking, _closing;
    Vector3 _vel;                       // velocidad filtrada (de su retraso sale la aceleración que nota la cabeza)
    Spring _jolt, _joltPitch, _joltRoll, _legs, _legsPitch, _lagX, _lagZ, _nod, _roll, _drop, _lean;
    Spring _handX, _handY, _handZ, _handPitch, _handRoll;
    float _load, _step, _breath, _tired, _time, _air, _slide;
    bool _inhaling;
    uint _seed = 2463534242u;

    float Rnd(float a, float b)
    {
        _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5;
        return a + (b - a) * ((_seed & 0xFFFFFF) / 16777216f);
    }

    static float Sin(float x) => (float)Math.Sin(x);
    static float Cos(float x) => (float)Math.Cos(x);
    static float Ease(float rate, float h) => 1f - (float)Math.Exp(-rate * h);
    static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
    static float Lerp(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);
    static float Smooth(float t) { t = Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
    const float PI = (float)Math.PI;

    /// <summary>
    /// Nueva velocidad horizontal al querer ir a 'want'. Sale rápido (responde ya), coge la carrera poco a poco, frena en
    /// un paso y gira sin patinar: lo que va de lado se corta antes que lo que va hacia delante.
    /// </summary>
    public static Vector3 Accelerate(Vector3 v, Vector3 want, bool grounded, float load, float walk, float dt)
    {
        float goal = want.magnitude, have = v.magnitude;
        if (!grounded)
            return goal < 0.01f ? v : Vector3.Lerp(v, want, Ease(2.6f, dt));   // en el aire se conserva el impulso
        float heavy = Lerp(1f, 0.55f, load);
        if (goal < 0.01f)
        {
            v *= 1f - Ease(Lerp(12f, 8.5f, have / 5.4f) * heavy, dt);
            float left = v.magnitude, stop = 1.2f * dt;
            return left <= stop ? Vector3.zero : v * ((left - stop) / left);
        }
        var dir = want / goal;
        float along = Vector3.Dot(v, dir);
        var across = v - dir * along;
        float rate = along < 0f ? 12f                                            // media vuelta: clava el pie
                   : along > goal ? 7f                                           // de correr a andar
                   : Lerp(11f, 4.5f, (along - walk * 0.6f) / (walk * 0.4f));     // arranca ya; la carrera se coge en ~0,5 s
        if (goal <= walk * 1.05f && along <= goal) rate = 11f;
        along += (goal - along) * Ease(rate * heavy, dt);
        across *= 1f - Ease(9.5f * heavy, dt);
        return dir * along + across;
    }

    /// <summary>Metros por paso a esa velocidad.</summary>
    public static float StepLength(float speed, float crouch) => Lerp(0.75f, 0.62f, crouch) + 0.24f * speed;

    /// <summary>Al tocar el suelo cayendo a 'fall' m/s. Devuelve cuánta velocidad conserva (las piernas absorben el golpe).</summary>
    public float Land(float fall)
    {
        if (fall < 1.5f) return 1f;
        float k = Math.Min(fall, 15f);
        _legs.v -= k * 0.28f;
        _legsPitch.v += k * 6f;
        _joltRoll.v += Rnd(-1f, 1f) * k * 1.6f;
        _handY.v -= k * 0.10f;
        if (_gait < 0.05f) _phase = (float)Math.Ceiling(_phase) + 0.5f;     // tras caer, el siguiente paso tarda un poco
        return Lerp(1f, 0.35f, (fall - 4f) / 9f);
    }

    /// <summary>Al saltar: el cuerpo se estira y la cabeza se queda un instante abajo.</summary>
    public void Jump()
    {
        _legs.v -= 0.55f;
        _legsPitch.v -= 14f;
        _handY.v -= 0.5f;
    }

    /// <summary>Un escalón de golpe ('dy'): los ojos no saltan, suben con las piernas.</summary>
    public void StepUp(float dy) => _step = Clamp(_step - dy, -0.45f, 0.45f);

    /// <summary>Choca contra algo a 'speed' m/s viniendo por 'local' (x derecha, z delante).</summary>
    public void Bump(Vector3 local, float speed)
    {
        float k = Math.Min(speed, 7f);
        _nod.v += local.z * k * 7f;
        _roll.v -= local.x * k * 6f;
        _lagZ.v += local.z * k * 0.12f;
        _lagX.v += local.x * k * 0.12f;
        _handZ.v -= local.z * k * 0.12f;
    }

    /// <summary>Golpe de cabeza (grados: arriba, derecha) que vuelve solo.</summary>
    public void Kick(float up, float right)
    {
        _joltPitch.v -= up * 26f;
        _joltRoll.v -= right * 10f;
        _kickYaw.v += right * 26f;
    }
    Spring _kickYaw;

    /// <summary>Olvida la inercia (teletransporte, mapa nuevo).</summary>
    public void Reset()
    {
        _vel = Vector3.zero;
        _jolt = _joltPitch = _joltRoll = _legs = _legsPitch = _lagX = _lagZ = _nod = _roll = _lean = _kickYaw = default;
        _handX = _handY = _handZ = _handPitch = _handRoll = default;
        _step = _gait = 0f;
        _walking = _closing = false;
    }

    public void Tick(float dt, in Sense s)
    {
        if (dt <= 0f) return;
        int n = Math.Max(1, (int)Math.Ceiling(Math.Min(dt, 0.1f) * 240f));
        float h = Math.Min(dt, 0.1f) / n;
        for (int i = 0; i < n; i++) Step(h, s);
        Compose(s);
    }

    void Step(float h, in Sense s)
    {
        _time += h;
        _load += (s.load - _load) * Ease(6f, h);   // coger o soltar algo pesado no es un salto

        // ---------- aceleración que nota la cabeza ----------
        var a = (s.velocity - _vel) * 25f;
        _vel += (s.velocity - _vel) * Ease(25f, h);
        float ax = Clamp(Vector3.Dot(a, s.right), -45f, 45f), az = Clamp(Vector3.Dot(a, s.forward), -45f, 45f);
        float vx = Vector3.Dot(_vel, s.right), vz = Vector3.Dot(_vel, s.forward);

        // ---------- pisadas ----------
        bool moving = s.grounded && !s.sliding && s.walk > 0.35f;
        float runTo = s.crouch > 0.5f ? 0f : Clamp((s.walk - walkSpeed * 1.08f) / Math.Max(0.1f, (runSpeed - walkSpeed) * 0.8f), 0f, 1f);
        _run += (runTo - _run) * Ease(6f, h);
        _gait += ((moving ? Smooth(s.walk / (walkSpeed * 0.55f)) : 0f) - _gait) * Ease(moving ? 9f : 8f, h);
        if (moving)
        {
            // El primer apoyo llega pronto (solo desde parado: a medio paso, la cámara daría un salto).
            if (!_walking && _gait < 0.03f) _phase = (float)Math.Ceiling(_phase) + 0.42f;
            _walking = true;
            _closing = false;
            float before = _phase;
            _phase += s.walk / (StepLength(s.walk, s.crouch) * Lerp(1f, 0.85f, _load)) * h;
            if (Math.Floor(_phase) != Math.Floor(before)) Footfall(s, 1f);
        }
        else if (_walking)
        {
            _walking = false;
            _closing = s.grounded && !s.sliding && _phase - (float)Math.Floor(_phase) > 0.3f;
        }
        if (_closing)
        {
            // Se para a medio paso: el pie termina de llegar y junta los pies (un apoyo flojo).
            float end = (float)Math.Floor(_phase) + 1f;
            _phase += 2.6f * h;
            if (_phase >= end) { _phase = end; _closing = false; if (s.grounded) Footfall(s, 0.4f); }
        }
        if (_phase > 512f) _phase -= 512f;   // par: sigue tocando el mismo pie
        _amp += (_ampTo - _amp) * Ease(7f, h);
        _side += (_sideTo - _side) * Ease(7f, h);

        _jolt.Step(0f, 15f, 0.5f, h);
        _joltPitch.Step(0f, 17f, 0.55f, h);
        _joltRoll.Step(0f, 13f, 0.5f, h);
        _kickYaw.Step(0f, 17f, 0.6f, h);

        // ---------- piernas ----------
        _legs.Step(0f, 10.5f, 0.62f, h);
        _legs.x = Clamp(_legs.x, -0.42f, 0.06f);
        _legsPitch.Step(0f, 9.5f, 0.6f, h);
        _drop.Step(s.eyeDrop, 15f, 0.78f, h);
        _step -= _step * Ease(13f, h);

        // ---------- inercia ----------
        const float wl = 9f;
        _lagX.v -= ax * 0.13f * h;
        _lagZ.v -= az * 0.13f * h;
        _lagX.Step(0f, wl, 0.62f, h);
        _lagZ.Step(0f, wl, 0.62f, h);
        _nod.v -= az * 4.4f * h;                      // arranca: la cabeza se va atrás; frena: cae hacia delante
        _nod.Step(0f, 8.5f, 0.55f, h);
        _lean.Step(Clamp(vz / runSpeed, -0.5f, 1f) * Lerp(0.35f, 1.1f, _run), 6f, 0.9f, h);   // corriendo, algo echado adelante
        float curve = Clamp(s.yawRate * PI / 180f * vz * 0.10f, -2f, 2f);            // inclinarse hacia dentro de la curva
        float strafe = Clamp(vx * 0.36f, -1.7f, 1.7f);
        _roll.Step(s.grounded ? -(strafe + curve) : -strafe * 0.5f, 8f, 0.62f, h);
        _slide += ((s.sliding ? 1f : 0f) - _slide) * Ease(9f, h);
        _air += ((s.grounded ? 0f : Clamp(s.verticalSpeed, -9f, 7f)) - _air) * Ease(9f, h);

        // ---------- respiración ----------
        _tired += (s.tired - _tired) * Ease(s.tired > _tired ? 1.6f : 0.22f, h);     // se recupera el aliento despacio
        float was = _breath;
        _breath += Lerp(0.23f, 0.82f, _tired) * h;
        if (_breath >= 1f) _breath -= 1f;
        bool inhale = _breath < 0.42f;
        if (inhale != _inhaling)
        {
            _inhaling = inhale;
            if (_tired > 0.3f) Breath?.Invoke(inhale, Clamp((_tired - 0.3f) / 0.6f, 0f, 1f));
        }

        // ---------- manos: pesan, llegan tarde ----------
        float lookX = Clamp(-s.yawRate * 0.00013f, -0.055f, 0.055f), lookY = Clamp(-s.pitchRate * 0.00012f, -0.045f, 0.045f);
        _handX.v -= ax * 0.05f * h;
        _handZ.v -= az * 0.07f * h;
        _handX.Step(lookX, 12f, 0.5f, h);
        _handY.Step(lookY - _air * 0.006f, 11f, 0.42f, h);
        _handZ.Step(0f, 10f, 0.5f, h);
        _handPitch.Step(Clamp(s.pitchRate * 0.014f, -6f, 6f) + _air * 0.9f, 11f, 0.45f, h);
        _handRoll.Step(Clamp(s.yawRate * 0.016f, -7f, 7f) - vx * 0.7f, 10f, 0.45f, h);
    }

    void Footfall(in Sense s, float scale)
    {
        int foot = (int)((long)Math.Floor(_phase) & 1);
        float dir = foot == 1 ? 1f : -1f;
        float k = Lerp(0.45f, 1f, s.walk / walkSpeed) * Lerp(1f, 1.9f, _run) * Lerp(1f, 0.5f, s.crouch) * Lerp(1f, 0.6f, s.prone)
                  * (1f + 0.45f * _load) * (1f + Clamp(Math.Abs(s.slope), 0f, 1f) * (s.slope < 0f ? 0.7f : 0.35f)) * Rnd(0.84f, 1.16f) * scale;
        if (foot == 1) k *= 1.07f;   // nadie pisa igual con los dos pies
        _jolt.v -= 0.20f * k;
        _joltPitch.v += 7.5f * k;
        _joltRoll.v -= dir * 3.2f * k;
        _handY.v -= 0.075f * k;
        _handPitch.v += 9f * k;
        _ampTo = Rnd(0.86f, 1.14f);
        _sideTo = Rnd(0.75f, 1.25f);
        Contact?.Invoke(foot, k);
    }

    void Compose(in Sense s)
    {
        float p = _phase - (float)Math.Floor(_phase), low = Lerp(1f, 0.6f, s.crouch), g = _gait * low;
        // Andando la cabeza está abajo al apoyar y pasa por encima de la pierna; corriendo se hunde a mitad del apoyo y vuela.
        float tw = 2f * PI * (p - 0.08f), tr = 2f * PI * (p - 0.27f);
        float wave = Lerp(-Cos(tw) - 0.16f * Cos(2f * tw), -Cos(tr) - 0.07f * Cos(2f * tr), _run);
        float amp = Lerp(0.021f, 0.040f, _run) * Lerp(0.75f, 1f, s.walk / walkSpeed) * (1f + 0.25f * _load) * _amp * g;
        float over = Sin(PI * _phase);                                                 // de una pierna a la otra (dos pasos = 1 ciclo)
        float side = Lerp(0.019f, 0.026f, _run) * (1f + 0.6f * _load) * (1f + 0.8f * s.prone) * _side * g;
        float gaitY = wave * amp, gaitX = -over * side;

        // Aire: coger rápido, soltar despacio.
        float b = _breath < 0.42f ? Smooth(_breath / 0.42f) : 1f - Smooth((_breath - 0.42f) / 0.58f);
        float still = 1f - 0.55f * _gait;
        float breathY = (b - 0.5f) * Lerp(0.007f, 0.026f, _tired) * still;
        float driftX = (Sin(_time * 0.61f) + 0.6f * Sin(_time * 1.07f + 1.3f)) * 0.0022f * still;

        HeadPosition = new Vector3(
            gaitX + Clamp(_lagX.x, -0.08f, 0.08f) + driftX,
            gaitY + _jolt.x + _legs.x + _step + breathY,
            Clamp(_lagZ.x, -0.09f, 0.09f));

        // Los ojos compensan el balanceo: miran al mismo punto (a ~3,5 m) aunque la cabeza suba o vaya de lado.
        const float gaze = 180f / PI / 3.5f * 0.75f;
        float pitch = gaitY * gaze + _joltPitch.x + _legsPitch.x + _nod.x + _lean.x - (b - 0.5f) * Lerp(0.18f, 0.9f, _tired) * still
                      + Lerp(0.10f, 0.28f, _run) * Sin(2f * PI * p + 0.6f) * g;
        float yaw = -gaitX * gaze + _kickYaw.x + Lerp(0.10f, 0.22f, _run) * Cos(PI * _phase) * g + Sin(_time * 0.43f) * 0.10f * still;
        float roll = Lerp(0.34f, 0.62f, _run) * (1f + 0.5f * _load) * (1f + 1.2f * s.prone) * Sin(PI * (_phase - 0.12f)) * _side * g
                     + _joltRoll.x + _roll.x + Sin(_time * 0.37f + 2f) * 0.10f * still + 2.6f * _slide;
        HeadEuler = new Vector3(pitch, yaw, roll);
        EyeDrop = _drop.x;
        Surge = 1f + 0.05f * _gait * Lerp(1f, 0.7f, _run) * Cos(2f * PI * (p - 0.62f));
    }

    /// <summary>
    /// Desplazamiento y giro de una mano ('side' −1 izquierda, 1 derecha) en el espacio de la cámara. Cada brazo va al revés
    /// que la pierna de su lado; corriendo, los brazos bombean. 'free' 1 = suelta, 0 = sujeta (antorcha alzada).
    /// </summary>
    public void Hand(int side, float free, out Vector3 position, out Vector3 euler)
    {
        float g = _gait * free;
        float arm = Sin(PI * (_phase + 0.38f)) * side;                 // + delante al apoyar el pie contrario (algo tarde)
        float twice = Cos(2f * PI * (_phase - 0.30f));
        float swing = Lerp(0.020f, 0.058f, _run), lift = Lerp(0.009f, 0.030f, _run);
        // Las manos cuelgan de los hombros, no de los ojos: solo siguen a la cabeza a medias.
        position = new Vector3(
            _handX.x * (side < 0 ? 1.1f : 0.95f) - HeadPosition.x * 0.45f - side * Math.Abs(arm) * 0.012f * g * (0.4f + _run),
            _handY.x - (HeadPosition.y - _legs.x) * 0.35f + (arm * lift + twice * lift * 0.35f) * g - 0.045f * _run * free - 0.03f * _slide,
            _handZ.x + arm * swing * g - 0.03f * _run * free);
        euler = new Vector3(
            _handPitch.x - arm * Lerp(1.6f, 8.5f, _run) * g + 6f * _run * free,
            -_handX.x * 60f,
            _handRoll.x + side * twice * Lerp(0.5f, 1.6f, _run) * g);
        // Al respirar cansado suben los hombros.
        float b = _breath < 0.42f ? Smooth(_breath / 0.42f) : 1f - Smooth((_breath - 0.42f) / 0.58f);
        position.y += (b - 0.5f) * Lerp(0.004f, 0.018f, _tired);
    }
}
