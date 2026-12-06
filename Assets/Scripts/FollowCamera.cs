using UnityEngine;
using UnityEngine.InputSystem;

public class FollowCamera : MonoBehaviour
{
    public Transform target;
    public Vector3 pivotOffset = new Vector3(0f, 0.5f, 0f);

    public float distance = 5.5f;
    public float minDistance = 2.5f;
    public float maxDistance = 12f;

    public float lookSensitivity = 0.1f;
    public float keyTurnSpeed = 110f;   // degrees per second with the arrow keys
    public float minPitch = -25f;
    public float maxPitch = 75f;
    public float followSharpness = 14f;
    public float collisionRadius = 0.25f;

    float yaw;
    float pitch = 15f;
    float currentDistance;
    Vector3 smoothPivot;

    void Start()
    {
        currentDistance = distance;
        if (target != null)
        {
            yaw = target.eulerAngles.y;
            smoothPivot = target.position + pivotOffset;
        }
    }

    // A few ways to look around, so it also works on a laptop trackpad:
    //  - move the mouse once the cursor is captured (click in the game window)
    //  - click and drag when it isn't captured
    //  - drag one finger (the Device Simulator turns the mouse into touch)
    //  - arrow keys
    void ReadLookInput()
    {
        Vector2 delta = Vector2.zero;

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            bool captured = Cursor.lockState == CursorLockMode.Locked;
            if (captured || mouse.leftButton.isPressed || mouse.rightButton.isPressed)
                delta += mouse.delta.ReadValue();

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * 0.6f, minDistance, maxDistance);
        }

        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.isPressed)
            delta += touch.primaryTouch.delta.ReadValue();

        // the first frame after the cursor locks can report a huge jump
        delta = Vector2.ClampMagnitude(delta, 200f);
        yaw += delta.x * lookSensitivity;
        pitch -= delta.y * lookSensitivity;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            float turn = (kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.leftArrowKey.isPressed ? 1f : 0f);
            float tilt = (kb.downArrowKey.isPressed ? 1f : 0f) - (kb.upArrowKey.isPressed ? 1f : 0f);
            yaw += turn * keyTurnSpeed * Time.deltaTime;
            pitch += tilt * keyTurnSpeed * 0.6f * Time.deltaTime;
        }

        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
    }

    void LateUpdate()
    {
        if (target == null) return;

        ReadLookInput();

        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        smoothPivot = Vector3.Lerp(smoothPivot, target.position + pivotOffset, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));

        // don't let the camera end up inside the hills or trees
        Vector3 back = rot * Vector3.back;
        float wanted = distance;
        if (Physics.SphereCast(smoothPivot, collisionRadius, back, out RaycastHit hit, distance, ~0, QueryTriggerInteraction.Ignore))
            wanted = Mathf.Max(hit.distance - 0.05f, 0.6f);

        if (wanted < currentDistance)
            currentDistance = wanted;
        else
            currentDistance = Mathf.Lerp(currentDistance, wanted, 1f - Mathf.Exp(-5f * Time.deltaTime));

        transform.SetPositionAndRotation(smoothPivot + back * currentDistance, rot);
    }
}
