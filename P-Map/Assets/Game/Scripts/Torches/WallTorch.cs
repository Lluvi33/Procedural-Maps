using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Antorcha de pared. El fuego lo lleva su <see cref="Flammable"/>: se enciende acercándole cualquier fuego
/// (la antorcha de la mano, un brasero...) y, encendida, sirve para volver a encender la tuya.
/// 2026-12-23 (petición: "que se puedan coger las antorchas de la pared"): con F sale del soporte a la mano, tal como esté
/// (encendida o apagada), y la pared se queda sin ella. Si llevas una apagada, se cambian. No tiene collider: la encuentra
/// <see cref="Interactor"/> por cercanía a la mira.
/// <see cref="Id"/> es estable (mismo mapa + semilla = mismos ids) para identificarla por red.
/// </summary>
[RequireComponent(typeof(Flammable))]
public class WallTorch : MonoBehaviour, IPickup, IInteractHint
{
    /// <summary>Qué pasa al pedir cogerla. Por defecto: en local (online lo decide el host).</summary>
    public static Func<WallTorch, HandTorch, bool> TakeRequest = (t, hand) => t.Take(hand);

    /// <summary>Antorchas de pared activas.</summary>
    public static readonly List<WallTorch> All = new List<WallTorch>();

    Flammable _fire;
    public Flammable Fire => _fire != null ? _fire : (_fire = GetComponent<Flammable>());

    public int Id { get; set; } = -1;
    public bool IsLit => Fire.IsBurning;
    public GameObject Flame => Fire.flame;
    public Vector3 FlamePosition => Fire.FirePosition;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    public void SetLit(bool lit, bool instant = false) { if (!Taken) Fire.SetBurning(lit, instant); }

    /// <summary>Ya se la han llevado: solo queda el soporte.</summary>
    public bool Taken { get; private set; }
    /// <summary>El objeto que sale al cogerla (lo pone <see cref="TorchPlacer"/>).</summary>
    [NonSerialized] public TorchItem itemPrefab;

    static bool HasFire(HandTorch h) => h.Current != null && (h.Ember || h.Current.IsLit);

    // ---- IInteractable
    public bool CanInteract(Interactor who)
    {
        var hand = who != null ? who.Hand : null;
        if (Taken || itemPrefab == null || hand == null) return false;
        return hand.Current == null || (IsLit && !HasFire(hand));
    }

    public string GetPrompt(Interactor who) => who.Hand.Current != null ? "Cambiar tu antorcha por la encendida" : IsLit ? "Coger la antorcha" : "Coger la antorcha (apagada)";
    public string GetHint(Interactor who) => Taken || who.Hand == null || who.Hand.Current == null ? null :
        IsLit ? "Ya llevas una antorcha" : HasFire(who.Hand) ? "Mantén clic izquierdo apuntándole para encenderla" : "Ya llevas una antorcha";
    public void Interact(Interactor who) => TakeRequest(this, who.Hand);

    public bool Take(HandTorch hand)
    {
        if (Taken || hand == null) return false;
        if (hand.Current != null)
        {
            // Cambio: la encendida a la mano y la apagada al soporte.
            if (!IsLit || HasFire(hand)) return false;
            if (hand.IsStored) hand.ToggleStore();
            hand.Current.Fire.SetBurning(true);
            Fire.SetBurning(false);
            PlaytestLog.Write("ANTORCHA", "Cambia la suya, apagada, por la encendida de una pared.");
            return true;
        }
        if (itemPrefab == null) return false;
        bool lit = IsLit;
        var t = Instantiate(itemPrefab, FlamePosition, transform.rotation);
        t.name = "Torch_FromWall";
        Fire.SetBurning(false);
        Fire.canIgnite = false;
        Taken = true;
        var stick = transform.Find("Tilt");
        if (stick != null) stick.gameObject.SetActive(false);
        hand.Equip(t, lit);
        PlaytestLog.Write("ANTORCHA", $"Coge una antorcha de la pared ({(lit ? "encendida" : "apagada")}).");
        return true;
    }

    /// <summary>La antorcha de pared más cercana a la mira, a la vista y a ≤ 'reach'.</summary>
    public static WallTorch Aimed(Vector3 from, Vector3 dir, float reach, float assist, Transform ignore)
    {
        WallTorch found = null;
        float best = float.MaxValue;
        foreach (var t in All)
        {
            if (t == null || t.Taken) continue;
            var to = t.FlamePosition - t.transform.up * 0.2f - from;   // a media asta
            float along = Vector3.Dot(to, dir);
            if (along <= 0f || along > reach) continue;
            float off = Vector3.Cross(dir, to).magnitude;
            if (off > assist || off >= best) continue;
            float len = to.magnitude;
            if (len > 0.15f && Interactor.Nearest(from, to / len, len - 0.1f, ignore, out _)) continue;
            best = off;
            found = t;
        }
        return found;
    }
}
