using UnityEngine;

public class Stick : MonoBehaviour
{
    public float bobHeight = 0.2f;
    public float bobSpeed = 1.6f;
    public float spinSpeed = 45f;

    public bool IsCarried { get; private set; }

    Vector3 home;
    float timeOffset;

    void Start()
    {
        home = transform.position;
        timeOffset = Random.value * 10f;
    }

    void Update()
    {
        if (IsCarried) return;

        float bob = Mathf.Sin((Time.time + timeOffset) * bobSpeed) * bobHeight;
        transform.position = home + Vector3.up * bob;
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
    }

    public void PickUp()
    {
        IsCarried = true;
        gameObject.SetActive(false);
    }

    // used when a hawk knocks the bird and the sticks fall back to the ground
    public void DropAt(Vector3 position)
    {
        home = position;
        transform.position = position;
        IsCarried = false;
        gameObject.SetActive(true);
    }
}
