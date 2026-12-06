using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class BirdController : MonoBehaviour
{
    [Header("Flight")]
    public float cruiseSpeed = 9f;
    public float boostSpeed = 16f;
    public float climbSpeed = 6f;
    public float walkSpeed = 3f;
    public float acceleration = 5f;
    public float turnSharpness = 8f;
    public float maxAltitude = 70f;

    [Header("Stamina")]
    public float maxStamina = 100f;
    public float boostCost = 30f;
    public float staminaRegen = 20f;

    [Header("Sticks")]
    public int maxCarry = 3;
    public float weightPenalty = 0.07f;
    public float pickupRadius = 1.3f;
    public Transform[] carrySlots;

    [Header("Setup")]
    public Transform model;
    public Transform cam;
    public Nest nest;
    public WingFlap wings;
    public float hitImmunity = 3f;

    CharacterController controller;
    Renderer[] renderers;
    readonly List<Stick> carried = new List<Stick>();
    readonly Collider[] overlaps = new Collider[32];

    Vector3 velocity;
    Vector3 knockback;
    float stamina;
    bool exhausted;
    float immunityTimer;
    float lastHitTime = -100f;
    float nextEdgeMessage;

    public float StaminaFraction { get { return stamina / maxStamina; } }
    public int Carrying { get { return carried.Count; } }
    public bool Immune { get { return immunityTimer > 0f; } }
    public float TimeSinceHit { get { return Time.time - lastHitTime; } }

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        controller.minMoveDistance = 0f;   // otherwise very small steps at high frame rates get ignored
        stamina = maxStamina;
        if (model != null) renderers = model.GetComponentsInChildren<Renderer>();
    }

    void Start()
    {
        if (nest == null) nest = FindFirstObjectByType<Nest>();
        if (cam == null && Camera.main != null) cam = Camera.main.transform;
        UpdateCarryVisuals();
    }

    void Update()
    {
        float dt = Time.deltaTime;

        Vector2 move = Vector2.zero;
        float lift = 0f;
        bool wantsBoost = false;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed) move.y += 1f;
            if (kb.sKey.isPressed) move.y -= 1f;
            if (kb.dKey.isPressed) move.x += 1f;
            if (kb.aKey.isPressed) move.x -= 1f;
            if (kb.spaceKey.isPressed) lift += 1f;
            if (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) lift -= 1f;
            wantsBoost = kb.leftShiftKey.isPressed;
        }

        // movement is relative to where the camera is looking
        float camYaw = cam != null ? cam.eulerAngles.y : transform.eulerAngles.y;
        Vector3 wish = Quaternion.Euler(0f, camYaw, 0f) * new Vector3(move.x, 0f, move.y);
        wish = Vector3.ClampMagnitude(wish, 1f);
        bool moving = wish.sqrMagnitude > 0.01f;

        float heightAboveGround = transform.position.y - Ground.HeightAt(transform.position);
        bool landed = lift <= 0f && heightAboveGround < controller.height * 0.5f + 0.2f;

        bool boosting = wantsBoost && moving && !landed && !exhausted;
        UpdateStamina(boosting, dt);

        float speed = landed ? walkSpeed : (boosting ? boostSpeed : cruiseSpeed);
        speed *= Mathf.Max(0.6f, 1f - weightPenalty * carried.Count);

        Vector3 targetVelocity = wish * speed;
        targetVelocity.y = lift * climbSpeed;
        velocity = Vector3.Lerp(velocity, targetVelocity, 1f - Mathf.Exp(-acceleration * dt));
        knockback = Vector3.Lerp(knockback, Vector3.zero, 1f - Mathf.Exp(-3f * dt));

        Vector3 motion = (velocity + knockback) * dt;

        float ceiling = Ground.HeightAt(transform.position) + maxAltitude;
        if (transform.position.y + motion.y > ceiling && motion.y > 0f) motion.y = 0f;

        if (Ground.LimitMotion(transform.position, ref motion, 8f) && Time.time > nextEdgeMessage)
        {
            nextEdgeMessage = Time.time + 6f;
            ShowMessage("That's the edge of the forest, turn back");
        }

        controller.Move(motion);

        // the bird always faces where the camera is looking
        float yaw = Mathf.LerpAngle(transform.eulerAngles.y, camYaw, 1f - Mathf.Exp(-turnSharpness * dt));
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        AnimateModel(landed, boosting, moving || Mathf.Abs(lift) > 0.1f, dt);
        UpdateImmunity(dt);

        PickUpSticks();
        DropOffAtNest();
    }

    void UpdateStamina(bool boosting, float dt)
    {
        if (boosting) stamina -= boostCost * dt;
        else stamina += staminaRegen * dt;
        stamina = Mathf.Clamp(stamina, 0f, maxStamina);

        if (stamina <= 0f) exhausted = true;
        else if (exhausted && stamina > maxStamina * 0.25f) exhausted = false;
    }

    void AnimateModel(bool landed, bool boosting, bool active, float dt)
    {
        if (model != null)
        {
            // lean into the direction of travel
            Vector3 local = transform.InverseTransformDirection(velocity);
            float roll = -local.x / boostSpeed * 30f;
            float pitch = local.z / boostSpeed * 20f - velocity.y / climbSpeed * 12f;
            Quaternion tilt = Quaternion.Euler(pitch, 0f, roll);
            model.localRotation = Quaternion.Slerp(model.localRotation, tilt, 1f - Mathf.Exp(-8f * dt));
        }

        if (wings == null) return;

        if (landed)
        {
            wings.flapSpeed = 2f;
            wings.flapAngle = 3f;
            wings.restAngle = 70f;
        }
        else
        {
            wings.flapSpeed = boosting ? 34f : (active ? 26f : 20f);
            wings.flapAngle = boosting ? 45f : 36f;
            wings.restAngle = 10f;
        }
    }

    void UpdateImmunity(float dt)
    {
        if (immunityTimer <= 0f) return;

        immunityTimer -= dt;
        bool visible = immunityTimer <= 0f || Mathf.FloorToInt(Time.time * 12f) % 2 == 0;
        if (renderers == null) return;
        foreach (Renderer r in renderers)
            r.enabled = visible;
    }

    void PickUpSticks()
    {
        if (carried.Count >= maxCarry) return;

        int count = Physics.OverlapSphereNonAlloc(transform.position, pickupRadius, overlaps, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count && carried.Count < maxCarry; i++)
        {
            Stick stick = overlaps[i].GetComponentInParent<Stick>();
            if (stick == null || stick.IsCarried) continue;

            stick.PickUp();
            carried.Add(stick);
            UpdateCarryVisuals();

            if (carried.Count >= maxCarry)
                ShowMessage("Claws full, take the sticks back to the nest");
            else
                ShowMessage("Got a stick (" + carried.Count + " / " + maxCarry + ")", 1.5f);
        }
    }

    void DropOffAtNest()
    {
        if (carried.Count == 0 || nest == null) return;
        if (!nest.Contains(transform.position)) return;

        nest.Deliver(carried.Count);
        carried.Clear();
        UpdateCarryVisuals();
    }

    // called by a hawk when it catches the bird
    public bool Snatched(Vector3 hawkPosition)
    {
        if (Immune) return false;

        immunityTimer = hitImmunity;
        lastHitTime = Time.time;

        bool hadSticks = carried.Count > 0;
        ScatterSticks();

        Vector3 away = transform.position - hawkPosition;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = -transform.forward;
        knockback = away.normalized * 14f + Vector3.up * 3f;

        ShowMessage(hadSticks ? "The hawk knocked your sticks loose!" : "A hawk hit you, get away from it!", 3f);
        return true;
    }

    void ScatterSticks()
    {
        foreach (Stick stick in carried)
        {
            Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(2f, 5f);
            Vector3 p = transform.position + new Vector3(offset.x, 0f, offset.y);
            p.y = Ground.HeightAt(p) + 0.7f;
            stick.DropAt(p);
        }
        carried.Clear();
        UpdateCarryVisuals();
    }

    void UpdateCarryVisuals()
    {
        if (carrySlots == null) return;
        for (int i = 0; i < carrySlots.Length; i++)
            carrySlots[i].gameObject.SetActive(i < carried.Count);
    }

    void ShowMessage(string text, float seconds = 3f)
    {
        if (GameManager.Instance != null)
            GameManager.Instance.ShowMessage(text, seconds);
    }
}
