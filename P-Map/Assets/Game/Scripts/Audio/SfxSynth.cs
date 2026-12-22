using System;

/// <summary>Sonidos del juego (2026-12-18). Añadir siempre al final: el número se guarda en SfxLibrary.</summary>
public enum SfxId
{
    Step, StepSoft, Land, MonsterStep, Swing, SwordHit, Impact, Metal, Explosion, Ignite,
    FireLoop, FuseLoop, PlateClick, Spikes, Dart, FireJet, Lever, DoorCreak, DoorBang, CrankLoop,
    RopeSnap, ChestOpen, Coins, Pickup, Shatter, Splash, Hiss, FloorCrack, Growl, Roar,
    MonsterHurt, MonsterDeath, Bite, PlayerHurt, SpellCast, Lightning, Chime, AmbientDrone, Drip, Rumble,
    Chains, Wind,
    BreathIn, BreathOut, Slide,   // 2026-12-22: el cuerpo del jugador
}

/// <summary>
/// Efectos de sonido sintetizados (2026-12-18): C# puro (sin Unity), mono a 44,1 kHz, varias variantes por sonido.
/// Son provisionales: <see cref="SfxLibrary"/> permite cambiar cualquiera por grabaciones de verdad.
/// La misma (id, variante) da siempre el mismo sonido.
/// </summary>
public static class SfxSynth
{
    public const int Rate = 44100;
    const double TwoPi = Math.PI * 2.0;

    public static readonly int Count = Enum.GetValues(typeof(SfxId)).Length;

    /// <summary>Cuántas variantes tiene cada sonido (se elige una al azar al sonar).</summary>
    public static int Variants(SfxId id)
    {
        switch (id)
        {
            case SfxId.Step: case SfxId.StepSoft: case SfxId.Impact: case SfxId.MonsterStep: case SfxId.Drip: return 5;
            case SfxId.FireLoop: case SfxId.FuseLoop: case SfxId.CrankLoop: case SfxId.AmbientDrone:
            case SfxId.Lightning: case SfxId.FireJet: case SfxId.MonsterDeath: return 1;
            default: return 3;
        }
    }

    /// <summary>Se reproduce en bucle (el final empalma con el principio).</summary>
    public static bool IsLoop(SfxId id) =>
        id == SfxId.FireLoop || id == SfxId.FuseLoop || id == SfxId.CrankLoop || id == SfxId.AmbientDrone;

    public static float[] Generate(SfxId id, int variant)
    {
        var o = Raw(id, variant);
        float before = Peak(o);
        // Nada de la mazmorra necesita más de ~11 kHz: quita el siseo digital del ruido blanco.
        var lp = new Biquad(); lp.LowPass(id == SfxId.Hiss || id == SfxId.FuseLoop ? 14000 : 11000, 0.7);
        var lp2 = lp;
        var hp = new Biquad(); hp.HighPass(35, 0.7);   // y lo que no se oye (solo resta volumen)
        for (int i = 0; i < o.Length; i++) o[i] = (float)hp.Run(lp2.Run(lp.Run(o[i])));
        float after = Peak(o), k = Math.Min(before, 0.97f) / Math.Max(1e-6f, after);
        for (int i = 0; i < o.Length; i++) o[i] *= k;
        return o;
    }

    static float Peak(float[] o) { float m = 0; foreach (var v in o) m = Math.Max(m, Math.Abs(v)); return m; }

    static float[] Raw(SfxId id, int variant)
    {
        var g = new Gen(1000 * (int)id + variant * 7919 + 17);
        switch (id)
        {
            case SfxId.Step: return g.Step(false);
            case SfxId.StepSoft: return g.Step(true);
            case SfxId.Land: return g.Land();
            case SfxId.MonsterStep: return g.MonsterStep();
            case SfxId.Swing: return g.Swing();
            case SfxId.SwordHit: return g.SwordHit();
            case SfxId.Impact: return g.Impact();
            case SfxId.Metal: return g.Metal();
            case SfxId.Explosion: return g.Explosion();
            case SfxId.Ignite: return g.Ignite();
            case SfxId.FireLoop: return g.FireLoop();
            case SfxId.FuseLoop: return g.FuseLoop();
            case SfxId.PlateClick: return g.PlateClick();
            case SfxId.Spikes: return g.Spikes();
            case SfxId.Dart: return g.Dart();
            case SfxId.FireJet: return g.FireJet();
            case SfxId.Lever: return g.Lever();
            case SfxId.DoorCreak: return g.Creak(1.0, 620, 1250, 2100);
            case SfxId.DoorBang: return g.WoodBang(0.7, 1.0);
            case SfxId.CrankLoop: return g.CrankLoop();
            case SfxId.RopeSnap: return g.RopeSnap();
            case SfxId.ChestOpen: return g.ChestOpen();
            case SfxId.Coins: return g.Coins();
            case SfxId.Pickup: return g.Pickup();
            case SfxId.Shatter: return g.Shatter();
            case SfxId.Splash: return g.Splash();
            case SfxId.Hiss: return g.Hiss();
            case SfxId.FloorCrack: return g.FloorCrack();
            case SfxId.Growl: return g.Voice(1.4, 62, 80, 1.0, 0.30, 0.45, 0.25, 0.15);
            case SfxId.Roar: return g.Voice(1.0, 105, 135, 0.82, 0.05, 0.35, 0.45, 0.3);
            case SfxId.MonsterHurt: return g.Voice(0.55, 150, 175, 0.6, 0.015, 0.25, 0.35, 0.2);
            case SfxId.MonsterDeath: return g.Death();
            case SfxId.Bite: return g.Bite();
            case SfxId.PlayerHurt: return g.PlayerHurt();
            case SfxId.SpellCast: return g.SpellCast();
            case SfxId.Lightning: return g.Lightning(3.0);
            case SfxId.Chime: return g.Chime();
            case SfxId.AmbientDrone: return g.Drone();
            case SfxId.Drip: return g.Drip();
            case SfxId.Rumble: return g.Rumble();
            case SfxId.Chains: return g.Chains();
            case SfxId.Wind: return g.Wind();
            case SfxId.BreathIn: return g.Breath(true);
            case SfxId.BreathOut: return g.Breath(false);
            case SfxId.Slide: return g.Slide();
        }
        return new float[1];
    }

    /// <summary>Filtro biquad (RBJ). Se puede recalcular cada muestra para barridos.</summary>
    struct Biquad
    {
        double b0, b1, b2, a1, a2, x1, x2, y1, y2;

        void Set(double nb0, double nb1, double nb2, double a0, double na1, double na2)
        { b0 = nb0 / a0; b1 = nb1 / a0; b2 = nb2 / a0; a1 = na1 / a0; a2 = na2 / a0; }

        public void LowPass(double f, double q)
        {
            double w = TwoPi * Clamp(f, 10, Rate * 0.45) / Rate, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
            Set((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al);
        }

        public void HighPass(double f, double q)
        {
            double w = TwoPi * Clamp(f, 10, Rate * 0.45) / Rate, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
            Set((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al);
        }

        public void BandPass(double f, double q)
        {
            double w = TwoPi * Clamp(f, 10, Rate * 0.45) / Rate, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
            Set(al, 0, -al, 1 + al, -2 * c, 1 - al);
        }

        public double Run(double x)
        {
            double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return y;
        }
    }

    static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;

    /// <summary>Envolvente: sube en 'attack' s y cae exponencialmente con constante 'decay' s.</summary>
    static double Env(double t, double attack, double decay)
    {
        if (t < 0) return 0;
        if (t < attack) return t / attack;
        return Math.Exp(-(t - attack) / decay);
    }

    sealed class Gen
    {
        readonly Random _r;
        double _brown;

        public Gen(int seed) { _r = new Random(seed); }

        double R(double a, double b) => a + (b - a) * _r.NextDouble();
        double W() => _r.NextDouble() * 2 - 1;
        // Ruido rojo con codo en ~200 Hz (con más memoria casi todo queda por debajo de lo audible).
        double Brown() { _brown = (_brown + 0.04 * W()) * 0.97; return _brown * 6; }
        static float[] Buf(double sec) => new float[Math.Max(1, (int)(sec * Rate))];
        static double T(int i) => (double)i / Rate;

        // ---------- piezas ----------

        /// <summary>Ruido filtrado en banda con envolvente, sumado en 'start'.</summary>
        void NoiseBand(float[] o, double start, double len, double f, double q, double attack, double decay, double amp, int kind = 1)
        {
            var bq = new Biquad();
            if (kind == 0) bq.LowPass(f, q); else if (kind == 1) bq.BandPass(f, q); else bq.HighPass(f, q);
            int s0 = (int)(start * Rate), n = (int)(len * Rate);
            for (int i = 0; i < n && s0 + i < o.Length; i++)
                o[s0 + i] += (float)(bq.Run(W()) * amp * Env(T(i), attack, decay));
        }

        /// <summary>Seno (con caída de tono de f0 a f1) con envolvente.</summary>
        void Tone(float[] o, double start, double len, double f0, double f1, double attack, double decay, double amp)
        {
            int s0 = (int)(start * Rate), n = (int)(len * Rate);
            double ph = 0;
            for (int i = 0; i < n && s0 + i < o.Length; i++)
            {
                double k = (double)i / n;
                double f = f0 * Math.Pow(f1 / f0, k);
                ph += TwoPi * f / Rate;
                o[s0 + i] += (float)(Math.Sin(ph) * amp * Env(T(i), attack, decay));
            }
        }

        /// <summary>Golpe metálico: parciales inarmónicos que se apagan (los agudos antes).</summary>
        void Ring(float[] o, double start, double f0, double[] ratios, double decay, double amp)
        {
            int s0 = (int)(start * Rate);
            for (int p = 0; p < ratios.Length; p++)
            {
                double f = f0 * ratios[p] * R(0.99, 1.01);
                if (f > Rate * 0.45) continue;
                double d = decay / (1 + p * 0.6), a = amp / (1 + p * 0.7), ph = R(0, TwoPi);
                int n = (int)(d * 6 * Rate);
                for (int i = 0; i < n && s0 + i < o.Length; i++)
                    o[s0 + i] += (float)(Math.Sin(ph + TwoPi * f * T(i)) * a * Env(T(i), 0.0005, d));
            }
        }

        /// <summary>Chasquidos sueltos (gravilla, crepitar, escombros): 'rate' por segundo, en una banda que empieza en 'hp'.</summary>
        void Crackle(float[] o, double start, double len, double rate, double rateEnd, double hp, double amp, double clickLen = 0.002)
        {
            var bq = new Biquad(); bq.BandPass(hp * 1.8, 0.7);
            int s0 = (int)(start * Rate), n = (int)(len * Rate);
            double a = 0, tau = clickLen;
            for (int i = 0; i < n && s0 + i < o.Length; i++)
            {
                double k = (double)i / n, rt = rate + (rateEnd - rate) * k;
                if (_r.NextDouble() < rt / Rate) { double x = _r.NextDouble(); a = amp * x * x; tau = clickLen * R(0.5, 2); }
                a *= Math.Exp(-1.0 / (tau * Rate));
                o[s0 + i] += (float)(bq.Run(W() * a));
            }
        }

        static void Normalize(float[] o, double peak)
        {
            double m = 1e-9;
            foreach (var v in o) m = Math.Max(m, Math.Abs(v));
            float k = (float)(peak / m);
            for (int i = 0; i < o.Length; i++) o[i] *= k;
        }

        static void SoftClip(float[] o, double drive)
        {
            for (int i = 0; i < o.Length; i++) o[i] = (float)Math.Tanh(o[i] * drive);
        }

        /// <summary>Quita el clic del final con un fundido corto.</summary>
        static void FadeOut(float[] o, double sec)
        {
            int n = Math.Min(o.Length, (int)(sec * Rate));
            for (int i = 0; i < n; i++) o[o.Length - 1 - i] *= (float)i / n;
        }

        /// <summary>Bucle sin salto: genera 'extra' de más y lo funde con el principio.</summary>
        static float[] MakeLoop(float[] raw, double extra)
        {
            int x = (int)(extra * Rate), n = raw.Length - x;
            var o = new float[n];
            Array.Copy(raw, o, n);
            for (int i = 0; i < x; i++)
            {
                double k = (double)i / x;
                o[i] = (float)(raw[n + i] * Math.Sqrt(1 - k) + raw[i] * Math.Sqrt(k));
            }
            return o;
        }

        /// <summary>Eco de cueva sencillo (para gotas): copias retrasadas, más apagadas y más oscuras.</summary>
        static void Echo(float[] o, double[] delays, double[] gains)
        {
            var src = (float[])o.Clone();
            for (int e = 0; e < delays.Length; e++)
            {
                int d = (int)(delays[e] * Rate);
                var lp = new Biquad(); lp.LowPass(2500 - e * 500, 0.7);
                for (int i = 0; i + d < o.Length; i++) o[i + d] += (float)(lp.Run(src[i]) * gains[e]);
            }
        }

        // ---------- sonidos ----------

        public float[] Step(bool soft)
        {
            var o = Buf(0.28);
            double f = R(80, 115);
            Tone(o, 0, 0.12, f, f * 0.8, 0.002, 0.025, 0.55);                 // talón
            NoiseBand(o, 0, 0.12, R(900, 1700), 0.8, 0.002, 0.035, 0.9);      // roce
            NoiseBand(o, 0, 0.02, 4000, 0.7, 0.0005, 0.006, 0.35, 2);         // clic
            double toe = R(0.03, 0.05);
            NoiseBand(o, toe, 0.1, R(1200, 2200), 0.9, 0.002, 0.025, 0.45);  // puntera
            Crackle(o, 0.01, 0.14, 120, 10, 2200, 0.25);                       // gravilla
            if (soft)
            {
                var lp = new Biquad(); lp.LowPass(1400, 0.7);
                for (int i = 0; i < o.Length; i++) o[i] = (float)lp.Run(o[i]);
            }
            Normalize(o, soft ? 0.5 : 0.8);
            FadeOut(o, 0.02);
            return o;
        }

        public float[] Land()
        {
            var o = Buf(0.45);
            Tone(o, 0, 0.3, 75, 55, 0.002, 0.06, 1.0);
            NoiseBand(o, 0, 0.3, 500, 0.7, 0.002, 0.07, 0.9, 0);
            NoiseBand(o, 0.01, 0.15, 1500, 0.8, 0.002, 0.04, 0.5);
            Crackle(o, 0.02, 0.25, 160, 10, 1800, 0.3);
            Normalize(o, 0.9);
            FadeOut(o, 0.03);
            return o;
        }

        public float[] MonsterStep()
        {
            var o = Buf(0.7);
            double f = R(38, 52);
            Tone(o, 0, 0.5, f * 1.5, f, 0.003, 0.12, 1.0);
            NoiseBand(o, 0, 0.5, 260, 0.7, 0.004, 0.13, 0.9, 0);
            NoiseBand(o, 0, 0.1, 900, 0.8, 0.002, 0.03, 0.35);
            Crackle(o, 0.02, 0.45, 90, 5, 1400, 0.3, 0.003);                  // piedrecitas
            SoftClip(o, 1.3);
            Normalize(o, 0.95);
            FadeOut(o, 0.05);
            return o;
        }

        public float[] Swing()
        {
            double len = R(0.26, 0.34);
            var o = Buf(len + 0.05);
            var bq = new Biquad();
            double peak = R(0.35, 0.5), fTop = R(1800, 2600);
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i), k = Math.Min(1, t / len);
                double shape = k < peak ? Math.Sin(Math.PI * 0.5 * k / peak) : Math.Cos(Math.PI * 0.5 * (k - peak) / (1 - peak));
                bq.BandPass(450 + fTop * shape * shape, 1.3);
                o[i] = (float)(bq.Run(W()) * shape * shape);
            }
            Normalize(o, 0.7);
            FadeOut(o, 0.03);
            return o;
        }

        public float[] SwordHit()
        {
            var o = Buf(0.7);
            Tone(o, 0, 0.2, 140, 90, 0.001, 0.035, 0.8);
            NoiseBand(o, 0, 0.1, R(700, 1100), 0.9, 0.001, 0.03, 1.0);
            NoiseBand(o, 0, 0.02, 5000, 0.7, 0.0003, 0.004, 0.5, 2);
            Ring(o, 0.002, R(900, 1300), new[] { 1, 2.76, 5.40, 8.93 }, 0.18, 0.25);
            SoftClip(o, 1.5);
            Normalize(o, 0.85);
            FadeOut(o, 0.05);
            return o;
        }

        public float[] Impact()
        {
            var o = Buf(0.5);
            double f = R(170, 330);
            NoiseBand(o, 0, 0.2, 900, 0.7, 0.001, 0.035, 0.8, 0);
            NoiseBand(o, 0, 0.4, f, 7, 0.001, 0.1, 3.0);
            Tone(o, 0, 0.3, f, f * 0.9, 0.001, 0.06, 0.4);
            NoiseBand(o, 0, 0.02, 3500, 0.7, 0.0004, 0.005, 0.3, 2);
            Normalize(o, 0.85);
            FadeOut(o, 0.04);
            return o;
        }

        public float[] Metal()
        {
            var o = Buf(2.0);
            Tone(o, 0, 0.4, 70, 50, 0.002, 0.09, 0.7);
            NoiseBand(o, 0, 0.05, 3000, 0.7, 0.0005, 0.015, 0.6, 2);
            Ring(o, 0.001, R(210, 320), new[] { 1, 1.58, 2.33, 2.92, 3.73, 4.85, 6.1 }, 0.9, 0.5);
            Ring(o, 0.02, R(500, 700), new[] { 1, 2.1, 3.4 }, 0.3, 0.2);
            Crackle(o, 0.05, 0.4, 60, 5, 2500, 0.2);
            Normalize(o, 0.85);
            FadeOut(o, 0.1);
            return o;
        }

        public float[] Explosion()
        {
            var o = Buf(3.2);
            var lp = new Biquad();
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                lp.LowPass(150 + 3800 * Math.Exp(-t / 0.25), 0.7);
                double env = Env(t, 0.004, 0.5) * 0.8 + Env(t, 0.004, 1.3) * 0.25;
                o[i] = (float)(lp.Run(Brown() + 0.5 * W()) * env);
            }
            Tone(o, 0, 1.5, 70, 32, 0.004, 0.35, 1.3);
            NoiseBand(o, 0, 0.05, 2000, 0.7, 0.0005, 0.01, 0.8, 2);           // chasquido inicial
            Crackle(o, 0.15, 2.0, 70, 3, 1200, 0.45, 0.004);                   // escombros
            SoftClip(o, 1.8);
            Normalize(o, 0.97);
            FadeOut(o, 0.3);
            return o;
        }

        public float[] Ignite()
        {
            var o = Buf(0.8);
            var bq = new Biquad();
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i), k = t / 0.8;
                bq.BandPass(260 + 1300 * Math.Sqrt(k), 0.9);
                o[i] = (float)(bq.Run(W()) * Env(t, 0.06, 0.22));
            }
            NoiseBand(o, 0.01, 0.6, 280, 0.7, 0.03, 0.2, 0.9, 0);
            Crackle(o, 0.15, 0.6, 30, 10, 1500, 0.4);
            Normalize(o, 0.75);
            FadeOut(o, 0.05);
            return o;
        }

        public float[] FireLoop()
        {
            const double len = 4.5, extra = 0.5;
            var o = Buf(len + extra);
            var lp = new Biquad(); lp.LowPass(480, 0.7);
            var hp = new Biquad(); hp.HighPass(3200, 0.7);
            double p1 = R(0, TwoPi), p2 = R(0, TwoPi);
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                double am = 0.65 + 0.2 * Math.Sin(TwoPi * 0.7 * t + p1) + 0.15 * Math.Sin(TwoPi * 1.9 * t + p2);
                o[i] = (float)(lp.Run(Brown()) * 0.5 * am + hp.Run(W()) * 0.04);
            }
            Crackle(o, 0, len + extra, 15, 15, 900, 0.9, 0.0018);
            Crackle(o, 0, len + extra, 50, 50, 2500, 0.25, 0.0008);
            Normalize(o, 0.7);
            return MakeLoop(o, extra);
        }

        public float[] FuseLoop()
        {
            const double len = 2.0, extra = 0.3;
            var o = Buf(len + extra);
            var hp = new Biquad(); hp.HighPass(2600, 0.7);
            double mod = 1, target = 1;
            for (int i = 0; i < o.Length; i++)
            {
                if (i % 900 == 0) target = R(0.4, 1.0);
                mod += (target - mod) * 0.002;
                o[i] = (float)(hp.Run(W()) * mod * 0.6);
            }
            Crackle(o, 0, len + extra, 40, 40, 2000, 0.8, 0.001);
            Normalize(o, 0.6);
            return MakeLoop(o, extra);
        }

        public float[] PlateClick()
        {
            var o = Buf(0.35);
            double gap = R(0.05, 0.08);
            foreach (double s in new[] { 0.0, gap })
            {
                NoiseBand(o, s, 0.05, R(2200, 2900), 2, 0.0005, 0.006, 1.0);
                NoiseBand(o, s, 0.08, R(600, 800), 3, 0.001, 0.02, 0.6);
            }
            Tone(o, gap, 0.15, 160, 120, 0.002, 0.04, 0.5);
            Normalize(o, 0.75);
            FadeOut(o, 0.03);
            return o;
        }

        public float[] Spikes()
        {
            var o = Buf(0.8);
            var bq = new Biquad();
            for (int i = 0; i < (int)(0.15 * Rate); i++)
            {
                double t = T(i);
                bq.BandPass(1500 + 18000 * t, 1.2);
                o[i] += (float)(bq.Run(W()) * Env(t, 0.003, 0.05));
            }
            for (int k = 0; k < 6; k++)
                Ring(o, R(0.04, 0.12), R(1800, 4500), new[] { 1, 2.4, 3.9 }, R(0.05, 0.14), 0.25);
            Tone(o, 0.05, 0.2, 110, 80, 0.002, 0.05, 0.6);
            NoiseBand(o, 0.05, 0.15, 800, 0.8, 0.001, 0.03, 0.5);
            Normalize(o, 0.85);
            FadeOut(o, 0.05);
            return o;
        }

        public float[] Dart()
        {
            var o = Buf(0.35);
            NoiseBand(o, 0, 0.02, 4000, 0.7, 0.0003, 0.004, 0.8, 2);
            Tone(o, 0, 0.2, R(200, 240), 170, 0.001, 0.05, 0.4);               // cuerda
            var bq = new Biquad();
            for (int i = 0; i < (int)(0.25 * Rate); i++)
            {
                double t = T(i);
                bq.BandPass(3600 * Math.Exp(-t / 0.08) + 700, 2);
                o[i] += (float)(bq.Run(W()) * Env(t, 0.01, 0.06) * 0.9);
            }
            Normalize(o, 0.75);
            FadeOut(o, 0.03);
            return o;
        }

        public float[] FireJet()
        {
            const double len = 3.2;
            var o = Buf(len);
            var bp = new Biquad(); var lp = new Biquad(); lp.LowPass(320, 0.7);
            double flutter = 0.5;
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                if (i % 1500 == 0) flutter = R(0.6, 1.0);
                double env = t < 0.45 ? t / 0.45 : t > 2.85 ? Math.Max(0, 1 - (t - 2.85) / 0.35) : 1;
                bp.BandPass(500 + 500 * flutter, 0.6);
                o[i] = (float)((bp.Run(W()) * 1.2 + lp.Run(Brown()) * 0.6) * env * (0.8 + 0.2 * flutter));
            }
            Crackle(o, 0.4, 2.6, 25, 25, 1000, 0.7, 0.002);
            SoftClip(o, 1.4);
            Normalize(o, 0.85);
            FadeOut(o, 0.1);
            return o;
        }

        public float[] Lever()
        {
            var o = Buf(0.8);
            for (int k = 0; k < 4; k++) NoiseBand(o, k * 0.045, 0.04, R(1600, 2100), 3, 0.0005, 0.006, 0.6);
            double c = 0.22;
            Tone(o, c, 0.4, 95, 75, 0.002, 0.08, 1.0);
            NoiseBand(o, c, 0.2, 1100, 0.7, 0.001, 0.03, 0.7, 0);
            Ring(o, c, R(380, 450), new[] { 1, 2.3, 3.6 }, 0.2, 0.25);
            Normalize(o, 0.8);
            FadeOut(o, 0.05);
            return o;
        }

        /// <summary>Crujido de bisagra: tren de pulsos de roce que pasa por resonancias de madera.</summary>
        public float[] Creak(double len, double f1, double f2, double f3)
        {
            var o = Buf(len);
            var r1 = new Biquad(); var r2 = new Biquad(); var r3 = new Biquad();
            double s = R(0.8, 1.2);
            r1.BandPass(f1 * s, 9); r2.BandPass(f2 * s, 11); r3.BandPass(f3 * s, 13);
            double next = 0, p = R(0, TwoPi), base_ = R(28, 45);
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i), x = 0;
                if (t >= next)
                {
                    x = R(0.6, 1.0);
                    next = t + 1.0 / (base_ + 25 * Math.Sin(TwoPi * 0.9 * t + p) + R(-4, 4));
                }
                double env = Math.Min(1, t / 0.08) * Math.Min(1, (len - t) / 0.15);
                o[i] = (float)((r1.Run(x) * 1.0 + r2.Run(x) * 0.7 + r3.Run(x) * 0.35) * env);
            }
            Normalize(o, 0.6);
            return o;
        }

        public float[] WoodBang(double len, double size)
        {
            var o = Buf(len);
            NoiseBand(o, 0, 0.1, 1500, 0.7, 0.001, 0.025, 0.8, 0);
            NoiseBand(o, 0, len, 110 / size, 5, 0.001, 0.12, 2.5);
            NoiseBand(o, 0, len, 235 / size, 6, 0.001, 0.08, 1.8);
            NoiseBand(o, 0, len, 420 / size, 8, 0.001, 0.05, 1.2);
            Tone(o, 0, 0.3, 70 / size, 55 / size, 0.002, 0.08, 0.8);
            SoftClip(o, 1.3);
            Normalize(o, 0.85);
            FadeOut(o, 0.05);
            return o;
        }

        public float[] CrankLoop()
        {
            const double len = 8.0 / 7.0;
            var o = Buf(len);
            for (int k = 0; k < 8; k++)
            {
                double s = k / 7.0 + R(-0.004, 0.004);
                if (s < 0) s = 0;
                NoiseBand(o, s, 0.04, R(2000, 2400), 3, 0.0005, 0.005, 0.8);
                NoiseBand(o, s, 0.05, R(850, 950), 6, 0.0005, 0.018, 0.6);
            }
            var c = Creak(len, 500, 1000, 1700);
            for (int i = 0; i < o.Length && i < c.Length; i++) o[i] += c[i] * 0.25f;
            Normalize(o, 0.7);
            return o;
        }

        public float[] RopeSnap()
        {
            var o = Buf(0.6);
            NoiseBand(o, 0, 0.03, 900, 0.7, 0.0002, 0.004, 1.0, 2);
            NoiseBand(o, 0.003, 0.04, 2500, 0.8, 0.0002, 0.003, 0.6, 2);
            Tone(o, 0, 0.3, 280, 170, 0.001, 0.08, 0.3);
            NoiseBand(o, 0.01, 0.4, 1400, 1, 0.01, 0.1, 0.35);
            Normalize(o, 0.85);
            FadeOut(o, 0.04);
            return o;
        }

        public float[] ChestOpen()
        {
            var o = Buf(0.95);
            var c = Creak(0.6, 900, 1700, 2600);
            for (int i = 0; i < c.Length; i++) o[i] += c[i] * 0.8f;
            var b = WoodBang(0.3, 0.6);
            int s = (int)(0.62 * Rate);
            for (int i = 0; i < b.Length && s + i < o.Length; i++) o[s + i] += b[i] * 0.5f;
            Normalize(o, 0.75);
            FadeOut(o, 0.04);
            return o;
        }

        public float[] Coins()
        {
            var o = Buf(0.8);
            int n = _r.Next(5, 8);
            for (int k = 0; k < n; k++)
            {
                double s = R(0, 0.25);
                NoiseBand(o, s, 0.01, 6000, 0.7, 0.0002, 0.002, 0.3, 2);
                Ring(o, s, R(2400, 5000), new[] { 1, 2.43, 3.91 }, R(0.12, 0.3), R(0.15, 0.3));
            }
            Normalize(o, 0.6);
            FadeOut(o, 0.05);
            return o;
        }

        public float[] Pickup()
        {
            var o = Buf(0.45);
            NoiseBand(o, 0, 0.15, 700, 0.8, 0.003, 0.04, 0.8);
            NoiseBand(o, 0.02, 0.1, 2500, 0.8, 0.003, 0.02, 0.3);
            Ring(o, 0.05, R(1300, 1700), new[] { 1, 2.0, 3.0 }, 0.15, 0.15);
            Normalize(o, 0.55);
            FadeOut(o, 0.04);
            return o;
        }

        public float[] Shatter()
        {
            var o = Buf(0.9);
            NoiseBand(o, 0, 0.05, 1500, 0.7, 0.0004, 0.02, 1.0, 2);
            Tone(o, 0, 0.15, 160, 110, 0.001, 0.035, 0.6);
            int n = _r.Next(9, 14);
            for (int k = 0; k < n; k++) Ring(o, R(0, 0.3), R(1500, 4500), new[] { 1, 2.3, 3.7 }, R(0.03, 0.1), R(0.15, 0.4));
            Crackle(o, 0.02, 0.6, 120, 5, 1200, 0.5, 0.003);
            Normalize(o, 0.85);
            FadeOut(o, 0.05);
            return o;
        }

        public float[] Splash()
        {
            var o = Buf(1.0);
            var lp = new Biquad();
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                lp.LowPass(400 + 1400 * Math.Exp(-t / 0.15), 0.8);
                o[i] = (float)(lp.Run(W()) * Env(t, 0.005, 0.16));
            }
            int n = _r.Next(6, 11);
            for (int k = 0; k < n; k++)
            {
                double s = R(0.04, 0.6), f = R(400, 900);
                Tone(o, s, 0.06, f, f * 1.6, 0.001, 0.02, R(0.1, 0.3));
            }
            Normalize(o, 0.75);
            FadeOut(o, 0.05);
            return o;
        }

        public float[] Hiss()
        {
            var o = Buf(1.5);
            NoiseBand(o, 0, 1.5, 2200, 0.7, 0.02, 0.45, 1.0, 2);
            NoiseBand(o, 0, 1.5, 4500, 1.5, 0.02, 0.3, 0.6);
            Crackle(o, 0, 0.9, 80, 10, 2500, 0.4, 0.001);
            Normalize(o, 0.6);
            FadeOut(o, 0.1);
            return o;
        }

        public float[] FloorCrack()
        {
            var o = Buf(2.8);
            NoiseBand(o, 0, 0.1, 700, 0.7, 0.0005, 0.03, 1.0, 2);
            Crackle(o, 0, 1.2, 300, 20, 800, 0.8, 0.003);
            var lp = new Biquad(); lp.LowPass(120, 0.7);
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                o[i] += (float)(lp.Run(Brown()) * Env(t, 0.05, 0.9) * 1.2);
            }
            int n = _r.Next(5, 9);
            for (int k = 0; k < n; k++) { double f = R(60, 120); Tone(o, R(0.35, 2.2), 0.25, f, f * 0.7, 0.002, 0.06, R(0.3, 0.6)); }
            SoftClip(o, 1.5);
            Normalize(o, 0.9);
            FadeOut(o, 0.2);
            return o;
        }

        /// <summary>Voz de monstruo: diente de sierra áspero por formantes (gruñido, rugido, dolor).</summary>
        public float[] Voice(double len, double fLo, double fHi, double fEnd, double attack, double release, double breath, double rough)
        {
            var o = Buf(len);
            double f0 = R(fLo, fHi), ph = 0, vp = R(0, TwoPi);
            var b1 = new Biquad(); var b2 = new Biquad(); var b3 = new Biquad(); var bn = new Biquad();
            double s = R(0.9, 1.1);
            b1.BandPass(340 * s, 3); b2.BandPass(780 * s, 4); b3.BandPass(2100 * s, 6); bn.BandPass(900 * s, 1.2);
            double jit = 0;
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i), k = t / len;
                if (i % 400 == 0) jit = R(-0.04, 0.04);
                double f = f0 * Math.Pow(fEnd, k) * (1 + 0.03 * Math.Sin(TwoPi * 5.5 * t + vp) + jit);
                ph += f / Rate; ph -= Math.Floor(ph);
                double saw = 2 * ph - 1;
                double am = 1 - rough + rough * (0.5 + 0.5 * Math.Sin(TwoPi * 31 * t));
                double x = saw * am + W() * breath;
                double env = Math.Min(1, t / attack) * Math.Min(1, (len - t) / release);
                o[i] = (float)((b1.Run(x) + b2.Run(x) * 0.6 + b3.Run(x) * 0.15 + bn.Run(W()) * breath * 0.8) * env);
            }
            SoftClip(o, 2.0);
            Normalize(o, 0.85);
            return o;
        }

        public float[] Death()
        {
            var o = Buf(2.6);
            var v = Voice(1.9, 95, 110, 0.45, 0.04, 0.8, 0.35, 0.35);
            for (int i = 0; i < v.Length; i++) o[i] += v[i];
            var c = FloorCrack();
            int s = (int)(1.1 * Rate);
            for (int i = 0; i < c.Length && s + i < o.Length; i++) o[s + i] += c[i] * 0.45f;
            Normalize(o, 0.85);
            FadeOut(o, 0.2);
            return o;
        }

        public float[] Bite()
        {
            var o = Buf(0.6);
            var a = WoodBang(0.25, 0.5);
            for (int i = 0; i < a.Length; i++) o[i] += a[i] * 0.7f;
            int s = (int)(0.12 * Rate);
            for (int i = 0; i < a.Length && s + i < o.Length; i++) o[s + i] += a[i];
            NoiseBand(o, 0.12, 0.03, 3500, 0.7, 0.0003, 0.004, 0.6, 2);
            var g = Voice(0.5, 140, 170, 0.7, 0.02, 0.2, 0.4, 0.3);
            for (int i = 0; i < g.Length && i < o.Length; i++) o[i] += g[i] * 0.35f;
            Normalize(o, 0.85);
            FadeOut(o, 0.04);
            return o;
        }

        public float[] PlayerHurt()
        {
            var o = Buf(0.5);
            Tone(o, 0, 0.25, 85, 60, 0.002, 0.06, 1.0);
            NoiseBand(o, 0, 0.2, 800, 0.7, 0.002, 0.05, 0.7, 0);
            var v = new Biquad(); var v2 = new Biquad(); v.BandPass(620, 5); v2.BandPass(1050, 6);
            double ph = 0;
            for (int i = 0; i < (int)(0.3 * Rate); i++)
            {
                double t = T(i), f = R(135, 145) * Math.Pow(0.78, t / 0.3);
                ph += f / Rate; ph -= Math.Floor(ph);
                double x = 2 * ph - 1 + W() * 0.3;
                o[i] += (float)((v.Run(x) + v2.Run(x) * 0.6) * Env(t, 0.015, 0.1) * 0.6);
            }
            Normalize(o, 0.75);
            FadeOut(o, 0.04);
            return o;
        }

        /// <summary>Aliento: aire por la boca (dos formantes). Coger aire suena más agudo y sube; soltarlo, más grave y cae.</summary>
        public float[] Breath(bool inhale)
        {
            double len = inhale ? R(0.36, 0.44) : R(0.48, 0.58);
            var o = Buf(len + 0.03);
            var a = new Biquad(); var b = new Biquad();
            double f1 = inhale ? R(950, 1100) : R(620, 760), f2 = inhale ? R(2300, 2700) : R(1500, 1800);
            for (int i = 0; i < o.Length; i++)
            {
                double k = Math.Min(1, T(i) / len), slide = inhale ? 0.88 + 0.24 * k : 1.12 - 0.28 * k;
                a.BandPass(f1 * slide, 2.2); b.BandPass(f2 * slide, 2.6);
                double env = inhale ? Math.Pow(Math.Sin(Math.PI * Math.Pow(k, 1.35)), 1.3) : Math.Pow(Math.Sin(Math.PI * Math.Pow(k, 0.55)), 1.4);
                double n = W();
                o[i] = (float)((a.Run(n) + 0.55 * b.Run(n) + 0.05 * n) * env);
            }
            Normalize(o, 0.6);
            FadeOut(o, 0.03);
            return o;
        }

        /// <summary>Deslizarse por la piedra: golpe del cuerpo, roce que se va apagando y gravilla.</summary>
        public float[] Slide()
        {
            var o = Buf(0.85);
            Tone(o, 0, 0.2, 90, 65, 0.003, 0.05, 0.6);
            NoiseBand(o, 0, 0.8, R(700, 950), 0.7, 0.03, 0.26, 0.9);
            NoiseBand(o, 0, 0.7, R(2200, 2800), 0.8, 0.04, 0.18, 0.4);
            Crackle(o, 0.02, 0.7, 260, 20, 1900, 0.4);
            Normalize(o, 0.75);
            FadeOut(o, 0.08);
            return o;
        }

        public float[] SpellCast()
        {
            var o = Buf(1.2);
            double[] scale = { 1, 9 / 8.0, 5 / 4.0, 3 / 2.0, 5 / 3.0, 2 };
            double root = R(600, 900);
            for (int k = 0; k < 6; k++)
            {
                double s = k * R(0.02, 0.04), f = root * scale[_r.Next(scale.Length)] * (k > 2 ? 2 : 1);
                Tone(o, s, 0.9, f, f * 1.25, 0.04, 0.3, 0.25);
            }
            NoiseBand(o, 0, 1.0, 3200, 1.5, 0.05, 0.3, 0.6);
            Normalize(o, 0.6);
            FadeOut(o, 0.1);
            return o;
        }

        public float[] Lightning(double len)
        {
            var o = Buf(len);
            var hp = new Biquad(); hp.HighPass(1800, 0.7);
            var bp = new Biquad(); bp.BandPass(1400, 1.5);
            double gate = 1, ph = 0;
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                if (i % 660 == 0) gate = R(0.25, 1.0);
                ph += R(95, 105) / Rate; ph -= Math.Floor(ph);
                double buzz = ph < 0.5 ? 1 : -1;
                double env = Math.Min(1, t / 0.02) * Math.Min(1, (len - t) / 0.25);
                o[i] = (float)((buzz * 0.25 + bp.Run(W()) * 0.8 + hp.Run(W()) * 0.3) * gate * env);
            }
            Crackle(o, 0, len, 60, 60, 2500, 1.2, 0.0015);
            NoiseBand(o, 0, 0.08, 1500, 0.7, 0.0003, 0.02, 1.5, 2);
            SoftClip(o, 1.6);
            Normalize(o, 0.8);
            return o;
        }

        public float[] Chime()
        {
            var o = Buf(2.2);
            double f = R(780, 980);
            Ring(o, 0, f, new[] { 1, 2.0, 3.0, 4.2, 5.4 }, 1.2, 0.5);
            Ring(o, 0.14, f * 1.5, new[] { 1, 2.0, 3.0 }, 1.0, 0.35);
            NoiseBand(o, 0, 1.0, 5000, 1.5, 0.1, 0.4, 0.15);
            Normalize(o, 0.55);
            FadeOut(o, 0.2);
            return o;
        }

        public float[] Drone()
        {
            const double len = 16, extra = 2;
            var o = Buf(len + extra);
            var lp = new Biquad(); lp.LowPass(170, 0.7);
            var wind = new Biquad();
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                double lfo = 0.75 + 0.25 * Math.Sin(TwoPi * 0.07 * t);
                double tone = 0.09 * Math.Sin(TwoPi * 55 * t) + 0.09 * Math.Sin(TwoPi * 55.37 * t) + 0.035 * Math.Sin(TwoPi * 82.5 * t);
                if (i % 64 == 0) wind.BandPass(300 + 150 * Math.Sin(TwoPi * 0.05 * t) + 60 * Math.Sin(TwoPi * 0.13 * t), 1.5);
                o[i] = (float)(lp.Run(Brown()) * 0.5 * lfo + tone * lfo + wind.Run(W()) * 0.07);
            }
            Normalize(o, 0.5);
            return MakeLoop(o, extra);
        }

        public float[] Drip()
        {
            var o = Buf(1.3);
            double f = R(650, 1000);
            int n = (int)(0.12 * Rate);
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                double t = T(i), fr = f * (1 + 1.4 * (1 - Math.Exp(-t / 0.012)));
                ph += TwoPi * fr / Rate;
                o[i] += (float)(Math.Sin(ph) * Env(t, 0.001, 0.035) * 0.8);
            }
            NoiseBand(o, 0, 0.01, 3000, 1, 0.0005, 0.002, 0.2);
            Echo(o, new[] { 0.11, 0.23, 0.37, 0.55 }, new[] { 0.35, 0.22, 0.12, 0.06 });
            Normalize(o, 0.5);
            FadeOut(o, 0.1);
            return o;
        }

        public float[] Rumble()
        {
            var o = Buf(4.5);
            var lp = new Biquad(); lp.LowPass(90, 0.7);
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                double env = Math.Min(1, t / 1.0) * Math.Min(1, (4.5 - t) / 2.5);
                o[i] = (float)(lp.Run(Brown()) * env);
            }
            Crackle(o, 0.5, 3, 20, 5, 300, 0.2, 0.004);
            Normalize(o, 0.8);
            return o;
        }

        public float[] Chains()
        {
            var o = Buf(2.2);
            int groups = _r.Next(2, 4);
            for (int g = 0; g < groups; g++)
            {
                double s = R(0, 1.2);
                int n = _r.Next(4, 8);
                for (int k = 0; k < n; k++)
                {
                    double tt = s + k * R(0.04, 0.09);
                    Ring(o, tt, R(1500, 3500), new[] { 1, 2.6, 4.1 }, R(0.05, 0.15), R(0.15, 0.35) * (1 - (double)k / n * 0.6));
                    NoiseBand(o, tt, 0.02, 4000, 0.7, 0.0003, 0.003, 0.15, 2);
                }
            }
            Normalize(o, 0.55);
            FadeOut(o, 0.1);
            return o;
        }

        public float[] Wind()
        {
            const double len = 7;
            var o = Buf(len);
            var bp = new Biquad();
            double p1 = R(0, TwoPi), p2 = R(0, TwoPi);
            for (int i = 0; i < o.Length; i++)
            {
                double t = T(i);
                if (i % 32 == 0) bp.BandPass(380 + 180 * Math.Sin(TwoPi * 0.17 * t + p1) + 80 * Math.Sin(TwoPi * 0.41 * t + p2), 5);
                double env = Math.Min(1, t / 2.0) * Math.Min(1, (len - t) / 3.0);
                o[i] = (float)(bp.Run(W()) * env);
            }
            Normalize(o, 0.5);
            return o;
        }
    }
}
