using UnityEngine;

/// <summary>Manivela de una guillotina: mantén F para subir la reja.</summary>
public class GuillotineCrank : MonoBehaviour, IHoldInteractable
{
    public GuillotineDoor door;

    public string GetPrompt(Interactor who) =>
        door == null ? "" : door.IsOpen ? "Reja subida" : door.IsFalling ? "..." : "Mantén F: subir la reja";
    public bool CanInteract(Interactor who) => door != null;
    public void Interact(Interactor who) { }
    public void InteractHold(Interactor who, float dt)
    {
        if (door != null) GuillotineDoor.RaiseRequest(door, dt);
    }
}
