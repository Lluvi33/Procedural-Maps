using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Antorcha en la mano (hija de la cámara). Mantén el clic izquierdo para alzarla.
/// Si su fuego está cerca del de una antorcha de pared apagada (y sin pared en medio) durante 'igniteTime' segundos, la enciende.
/// Se retira sola si va a atravesar una pared.
/// </summary>
public class HandTorch : MonoBehaviour
{
    public Transform flamePoint;

    [Header("Posición en pantalla (espacio de la cámara)")]
    public Vector3 restPosition = new Vector3(0.40f, -0.74f, 0.62f);
    public Vector3 restEuler = new Vector3(18f, 0f, 10f);
    public Vector3 raisedPosition = new Vector3(0.18f, -0.46f, 0.88f);
    public Vector3 raisedEuler = new Vector3(42f, 0f, 6f);
    public float raiseSpeed = 6f;
    public float bobAmount = 0.015f;

    [Header("Encendido")]
    public float igniteRadius = 0.5f;
    public float igniteTime = 0.3f;

    [Header("Paredes")]
    [Tooltip("Radio de la comprobación para que no atraviese paredes.")]
    public float wallProbeRadius = 0.06f;

    float _raise;
    Vector3 _lastPos;
    bool _hasLastPos;

    void Update()
    {
        var mouse = Mouse.current;
        bool hold = mouse != null && mouse.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
        _raise = Mathf.MoveTowards(_raise, hold ? 1f : 0f, Time.deltaTime * raiseSpeed);
        float k = Mathf.SmoothStep(0f, 1f, _raise);

        // Balanceo suave al andar.
        var parent = transform.parent;
        float speed = 0f;
        if (parent != null)
        {
            if (_hasLastPos) speed = (parent.position - _lastPos).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
            _lastPos = parent.position;
            _hasLastPos = true;
        }
        float bob = Mathf.Sin(Time.time * 9f) * bobAmount * Mathf.Clamp01(speed / 4f);

        transform.localPosition = Vector3.Lerp(restPosition, raisedPosition, k) + new Vector3(0f, bob, 0f);
        transform.localRotation = Quaternion.Slerp(Quaternion.Euler(restEuler), Quaternion.Euler(raisedEuler), k);
        AvoidWalls(parent);

        if (flamePoint != null)
            Ignite(flamePoint.position, WallTorch.All, igniteRadius, igniteTime, Time.deltaTime);
    }

    /// <summary>Si entre la cámara y el fuego hay una pared, retira la antorcha hacia la cámara.</summary>
    void AvoidWalls(Transform cam)
    {
        if (cam == null || flamePoint == null) return;
        Vector3 from = cam.position, to = flamePoint.position;
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 1e-3f) return;
        dir /= dist;
        if (Physics.SphereCast(from, wallProbeRadius, dir, out var hit, dist + wallProbeRadius, ~0, QueryTriggerInteraction.Ignore))
        {
            float back = dist + wallProbeRadius - hit.distance;
            transform.position -= dir * back;
        }
    }

    /// <summary>
    /// Avanza el contacto con las antorchas cercanas y enciende las que llegan a 'time'.
    /// Con lineOfSight, una pared entre los dos fuegos impide encenderla. Devuelve cuántas se pidieron encender.
    /// </summary>
    public static int Ignite(Vector3 flamePos, IList<WallTorch> torches, float radius, float time, float dt, bool lineOfSight = true)
    {
        int lit = 0;
        float r2 = radius * radius;
        for (int i = 0; i < torches.Count; i++)
        {
            var t = torches[i];
            if (t == null || t.IsLit) continue;
            var target = t.FlamePosition;
            bool near = (target - flamePos).sqrMagnitude <= r2
                        && (!lineOfSight || !Physics.Linecast(flamePos, target, ~0, QueryTriggerInteraction.Ignore));
            if (near)
            {
                t.contact += dt;
                if (t.contact >= time && WallTorch.IgniteRequest(t)) lit++;
            }
            else t.contact = Mathf.Max(0f, t.contact - dt);
        }
        return lit;
    }
}
