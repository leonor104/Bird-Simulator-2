using UnityEngine;

public class Hawk : MonoBehaviour
{
    enum State { Patrol, Chase, Recover }

    public BirdController prey;
    public Nest nest;
    public Transform model;
    public WingFlap wings;

    public float patrolRadius = 45f;
    public float cruiseHeight = 20f;
    public float patrolSpeed = 7f;
    public float chaseSpeed = 10.5f;
    public float patrolTurnRate = 70f;
    public float chaseTurnRate = 120f;
    public float detectRange = 26f;
    public float giveUpRange = 50f;
    public float catchRange = 1.6f;
    public float recoverTime = 4f;

    State state = State.Patrol;
    Vector3 home;
    Vector3 target;
    float recoverTimer;
    float lastYaw;
    float bank;

    // shared between all hawks so two of them don't announce at once
    static float nextAlert;

    void Start()
    {
        home = transform.position;
        if (prey == null) prey = FindFirstObjectByType<BirdController>();
        if (nest == null) nest = FindFirstObjectByType<Nest>();
        lastYaw = transform.eulerAngles.y;
        PickPatrolPoint();
    }

    void Update()
    {
        switch (state)
        {
            case State.Patrol:
                Fly(target, patrolSpeed, patrolTurnRate);
                if (FlatDistance(transform.position, target) < 6f) PickPatrolPoint();
                if (CanSeePrey())
                {
                    state = State.Chase;
                    if (Time.time > nextAlert && GameManager.Instance != null)
                    {
                        nextAlert = Time.time + 8f;
                        GameManager.Instance.ShowMessage("A hawk has spotted you!", 2.5f);
                    }
                }
                break;

            case State.Chase:
                if (!StillChasing())
                {
                    state = State.Patrol;
                    PickPatrolPoint();
                    break;
                }
                Fly(prey.transform.position, chaseSpeed, chaseTurnRate);
                if (Vector3.Distance(transform.position, prey.transform.position) < catchRange && prey.Snatched(transform.position))
                {
                    state = State.Recover;
                    recoverTimer = recoverTime;
                    target = home + Vector3.up * (cruiseHeight + 10f);
                }
                break;

            case State.Recover:
                Fly(target, patrolSpeed + 3f, patrolTurnRate * 1.5f);
                recoverTimer -= Time.deltaTime;
                if (recoverTimer <= 0f)
                {
                    state = State.Patrol;
                    PickPatrolPoint();
                }
                break;
        }

        AnimateWings();
    }

    bool PreyIsFairGame()
    {
        if (prey == null) return false;
        if (prey.Immune) return false;
        if (GameManager.Instance != null && GameManager.Instance.won) return false;
        if (nest != null && nest.InSafeZone(prey.transform.position)) return false;
        return true;
    }

    bool CanSeePrey()
    {
        return PreyIsFairGame() && Vector3.Distance(transform.position, prey.transform.position) < detectRange;
    }

    bool StillChasing()
    {
        return PreyIsFairGame() && Vector3.Distance(transform.position, prey.transform.position) < giveUpRange;
    }

    void PickPatrolPoint()
    {
        Vector2 offset = Random.insideUnitCircle * patrolRadius;
        Vector3 p = home + new Vector3(offset.x, 0f, offset.y);
        p.y = Ground.HeightAt(p) + cruiseHeight + Random.Range(-4f, 4f);
        target = p;
    }

    // hawks steer in arcs instead of sliding straight at the target
    void Fly(Vector3 point, float speed, float turnRate)
    {
        Vector3 to = point - transform.position;
        if (to.sqrMagnitude > 0.01f)
        {
            Quaternion want = Quaternion.LookRotation(to);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnRate * Time.deltaTime);
        }

        transform.position += transform.forward * speed * Time.deltaTime;

        float minY = Ground.HeightAt(transform.position) + 2f;
        if (transform.position.y < minY)
        {
            Vector3 p = transform.position;
            p.y = minY;
            transform.position = p;
        }

        // lean into turns
        float yaw = transform.eulerAngles.y;
        float yawRate = Mathf.DeltaAngle(lastYaw, yaw) / Mathf.Max(Time.deltaTime, 0.0001f);
        lastYaw = yaw;
        bank = Mathf.Lerp(bank, Mathf.Clamp(-yawRate * 0.3f, -35f, 35f), 1f - Mathf.Exp(-6f * Time.deltaTime));
        if (model != null) model.localRotation = Quaternion.Euler(0f, 0f, bank);
    }

    void AnimateWings()
    {
        if (wings == null) return;

        bool chasing = state == State.Chase;
        wings.flapSpeed = chasing ? 14f : 5f;
        wings.flapAngle = chasing ? 40f : 16f;
        wings.restAngle = chasing ? 8f : 4f;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
