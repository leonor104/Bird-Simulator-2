using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Nest : MonoBehaviour
{
    public float radius = 5f;        // how close you have to get to drop sticks off
    public float safeRadius = 16f;   // hawks leave you alone inside this
    public Material twigMaterial;

    readonly List<Transform> pieces = new List<Transform>();
    int placed;

    const int PerRing = 7;

    void Start()
    {
        int total = GameManager.Instance != null ? GameManager.Instance.sticksNeeded : 12;
        for (int i = 0; i < total; i++)
            pieces.Add(MakePiece(i));
    }

    public bool Contains(Vector3 p)
    {
        return FlatDistance(p) < radius && p.y < transform.position.y + 12f;
    }

    public bool InSafeZone(Vector3 p)
    {
        return FlatDistance(p) < safeRadius;
    }

    public void Deliver(int count)
    {
        for (int i = 0; i < count && placed < pieces.Count; i++)
        {
            StartCoroutine(DropIn(pieces[placed], i * 0.3f));
            placed++;
        }

        if (GameManager.Instance != null)
            GameManager.Instance.StickDelivered(count);
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position;
        d.y = 0f;
        return d.magnitude;
    }

    Transform MakePiece(int index)
    {
        int ring = index / PerRing;
        int slot = index % PerRing;

        float angle = slot * (360f / PerRing) + ring * 28f + Random.Range(-8f, 8f);
        float r = Mathf.Max(0.5f, 1.25f - ring * 0.2f);
        Vector3 outward = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        Vector3 tangent = Vector3.Cross(Vector3.up, outward);

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "NestStick";
        Destroy(go.GetComponent<Collider>());

        Transform t = go.transform;
        t.SetParent(transform, false);
        t.position = transform.position + outward * r + Vector3.up * (0.18f + ring * 0.14f);
        t.rotation = Quaternion.AngleAxis(Random.Range(-12f, 12f), outward) * Quaternion.FromToRotation(Vector3.up, tangent);
        t.localScale = new Vector3(0.11f, 0.85f, 0.11f);

        if (twigMaterial != null)
            go.GetComponent<Renderer>().sharedMaterial = twigMaterial;

        go.SetActive(false);
        return t;
    }

    IEnumerator DropIn(Transform piece, float delay)
    {
        yield return new WaitForSeconds(delay);

        Vector3 end = piece.position;
        piece.position = end + Vector3.up * 2.5f;
        piece.gameObject.SetActive(true);

        float k = 0f;
        while (k < 1f)
        {
            k += Time.deltaTime / 0.45f;
            float e = Mathf.Clamp01(k);
            piece.position = Vector3.Lerp(end + Vector3.up * 2.5f, end, e * e);
            yield return null;
        }
        piece.position = end;
    }
}
