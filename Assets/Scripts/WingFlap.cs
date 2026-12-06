using UnityEngine;

public class WingFlap : MonoBehaviour
{
    public Transform leftWing;
    public Transform rightWing;

    // whatever is steering the bird changes these
    public float flapSpeed = 20f;   // radians per second
    public float flapAngle = 35f;
    public float restAngle = 10f;   // average droop of the wings, 90 = hanging straight down

    float phase;
    float curSpeed;
    float curAngle;
    float curRest;

    void Start()
    {
        curSpeed = flapSpeed;
        curAngle = flapAngle;
        curRest = restAngle;
    }

    void Update()
    {
        if (leftWing == null || rightWing == null) return;

        float k = 1f - Mathf.Exp(-6f * Time.deltaTime);
        curSpeed = Mathf.Lerp(curSpeed, flapSpeed, k);
        curAngle = Mathf.Lerp(curAngle, flapAngle, k);
        curRest = Mathf.Lerp(curRest, restAngle, k);

        phase += curSpeed * Time.deltaTime;
        float a = curRest + Mathf.Sin(phase) * curAngle;

        // positive angle drops the wing, so the right one is mirrored
        leftWing.localRotation = Quaternion.Euler(0f, 0f, a);
        rightWing.localRotation = Quaternion.Euler(0f, 0f, -a);
    }
}
