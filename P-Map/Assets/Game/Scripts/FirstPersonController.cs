using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Controlador en primera persona sencillo (Input System).
/// WASD mover · Shift correr · Espacio saltar · ratón mirar · Esc soltar el ratón · clic para volver a capturarlo.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    public Transform cameraPivot;
    public float walkSpeed = 4f;
    public float runSpeed = 7f;
    public float jumpHeight = 1.1f;
    public float gravity = -20f;
    public float mouseSensitivity = 0.1f;

    CharacterController _cc;
    float _pitch;
    float _verticalSpeed;

    void Awake() => _cc = GetComponent<CharacterController>();

    void OnEnable() => SetCursorLocked(true);

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        if (kb.escapeKey.wasPressedThisFrame) SetCursorLocked(false);
        else if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) SetCursorLocked(true);

        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 look = mouse.delta.ReadValue() * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);
            _pitch = Mathf.Clamp(_pitch - look.y, -85f, 85f);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        Vector2 input = new Vector2(
            (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f),
            (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
        if (input.sqrMagnitude > 1f) input.Normalize();
        float speed = kb.leftShiftKey.isPressed ? runSpeed : walkSpeed;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        if (_cc.isGrounded)
        {
            if (_verticalSpeed < 0f) _verticalSpeed = -2f;
            if (kb.spaceKey.wasPressedThisFrame) _verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }
        _verticalSpeed += gravity * Time.deltaTime;
        move.y = _verticalSpeed;

        if (_cc.enabled) _cc.Move(move * Time.deltaTime);
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
