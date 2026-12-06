using UnityEngine;

public class Hud : MonoBehaviour
{
    BirdController bird;
    Nest nest;
    Stick[] sticks;

    GUIStyle text;
    GUIStyle big;

    void Start()
    {
        bird = FindFirstObjectByType<BirdController>();
        nest = FindFirstObjectByType<Nest>();
        sticks = FindObjectsByType<Stick>(FindObjectsSortMode.None);
    }

    void OnGUI()
    {
        GameManager gm = GameManager.Instance;
        if (bird == null || gm == null) return;

        float s = Screen.height / 1080f;
        SetupStyles(s);

        DrawHitFlash();
        DrawStats(gm, s);
        DrawMarkers(s);
        DrawMessage(gm, s);
        if (gm.won) DrawWinScreen(gm, s);
    }

    void SetupStyles(float s)
    {
        if (text == null)
        {
            text = new GUIStyle(GUI.skin.label);
            text.fontStyle = FontStyle.Bold;
            big = new GUIStyle(text);
            big.alignment = TextAnchor.MiddleCenter;
        }
        text.fontSize = Mathf.RoundToInt(24 * s);
        big.fontSize = Mathf.RoundToInt(64 * s);
    }

    void DrawStats(GameManager gm, float s)
    {
        float x = 24 * s;
        float y = 24 * s;
        float w = 360 * s;
        float pad = 14 * s;

        Fill(new Rect(x, y, w, 158 * s), new Color(0f, 0f, 0f, 0.35f));

        Shadowed(new Rect(x + pad, y + 8 * s, w, 34 * s), "Nest   " + gm.sticksDelivered + " / " + gm.sticksNeeded, text, Color.white);
        Bar(new Rect(x + pad, y + 46 * s, w - pad * 2, 14 * s), (float)gm.sticksDelivered / gm.sticksNeeded, new Color(0.55f, 0.85f, 0.4f));

        Shadowed(new Rect(x + pad, y + 64 * s, w, 34 * s), "Carrying", text, Color.white);
        for (int i = 0; i < bird.maxCarry; i++)
        {
            Rect slot = new Rect(x + pad + 130 * s + i * 34 * s, y + 70 * s, 26 * s, 22 * s);
            Fill(slot, new Color(1f, 1f, 1f, 0.2f));
            if (i < bird.Carrying)
                Fill(new Rect(slot.x + 3 * s, slot.y + 3 * s, slot.width - 6 * s, slot.height - 6 * s), new Color(0.85f, 0.6f, 0.3f));
        }

        Shadowed(new Rect(x + pad, y + 98 * s, w, 34 * s), "Stamina", text, Color.white);
        Color staminaColor = bird.StaminaFraction < 0.25f ? new Color(0.9f, 0.35f, 0.3f) : new Color(0.4f, 0.75f, 1f);
        Bar(new Rect(x + pad + 130 * s, y + 107 * s, w - pad * 2 - 130 * s, 14 * s), bird.StaminaFraction, staminaColor);

        // timer
        int total = Mathf.FloorToInt(gm.timeElapsed);
        string time = (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        text.alignment = TextAnchor.UpperRight;
        Shadowed(new Rect(Screen.width - 224 * s, 24 * s, 200 * s, 34 * s), time, text, Color.white);
        text.alignment = TextAnchor.UpperLeft;
    }

    void DrawMarkers(float s)
    {
        if (nest != null)
            DrawMarker(nest.transform.position + Vector3.up * 2f, "Nest", new Color(0.6f, 1f, 0.5f), s);

        if (bird.Carrying >= bird.maxCarry || sticks == null) return;

        Stick nearest = null;
        float best = float.MaxValue;
        foreach (Stick stick in sticks)
        {
            if (stick == null || stick.IsCarried) continue;
            float d = (stick.transform.position - bird.transform.position).sqrMagnitude;
            if (d < best)
            {
                best = d;
                nearest = stick;
            }
        }

        if (nearest != null)
            DrawMarker(nearest.transform.position + Vector3.up * 0.8f, "Stick", new Color(1f, 0.85f, 0.35f), s);
    }

    void DrawMarker(Vector3 world, string label, Color color, float s)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 sp = cam.WorldToScreenPoint(world);
        float margin = 60 * s;

        // behind the camera the projection is mirrored, so flip it and pin it to a side
        if (sp.z < 0f)
        {
            sp.x = Screen.width - sp.x;
            sp.x = sp.x > Screen.width * 0.5f ? Screen.width - margin : margin;
        }

        float x = Mathf.Clamp(sp.x, margin, Screen.width - margin);
        float y = Mathf.Clamp(Screen.height - sp.y, margin, Screen.height - margin);

        float size = 16 * s;
        Vector2 pivot = new Vector2(x, y);
        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, pivot);
        Fill(new Rect(x - size / 2, y - size / 2, size, size), color);
        GUI.matrix = old;

        float meters = Vector3.Distance(cam.transform.position, world);
        Shadowed(new Rect(x + 16 * s, y - 16 * s, 220 * s, 34 * s), label + "  " + Mathf.RoundToInt(meters) + "m", text, color);
    }

    void DrawMessage(GameManager gm, float s)
    {
        if (gm.MessageTimeLeft <= 0f || string.IsNullOrEmpty(gm.Message)) return;

        float alpha = Mathf.Clamp01(gm.MessageTimeLeft);
        text.alignment = TextAnchor.MiddleCenter;
        Shadowed(new Rect(0, 90 * s, Screen.width, 50 * s), gm.Message, text, new Color(1f, 1f, 1f, alpha));
        text.alignment = TextAnchor.UpperLeft;
    }

    void DrawHitFlash()
    {
        float t = bird.TimeSinceHit;
        if (t > 0.5f) return;
        Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.8f, 0.05f, 0.05f, 0.35f * (1f - t / 0.5f)));
    }

    void DrawWinScreen(GameManager gm, float s)
    {
        Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.5f));

        Shadowed(new Rect(0, Screen.height * 0.35f, Screen.width, 90 * s), "Nest complete!", big, Color.white);

        int total = Mathf.FloorToInt(gm.timeElapsed);
        string time = (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        text.alignment = TextAnchor.MiddleCenter;
        Shadowed(new Rect(0, Screen.height * 0.35f + 100 * s, Screen.width, 40 * s), "Time  " + time + "     Press R to play again", text, Color.white);
        text.alignment = TextAnchor.UpperLeft;
    }

    static void Fill(Rect r, Color c)
    {
        Color old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }

    static void Bar(Rect r, float amount, Color color)
    {
        Fill(r, new Color(1f, 1f, 1f, 0.2f));
        Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(amount), r.height), color);
    }

    static void Shadowed(Rect r, string s, GUIStyle style, Color color)
    {
        style.normal.textColor = new Color(0f, 0f, 0f, 0.7f * color.a);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), s, style);
        style.normal.textColor = color;
        GUI.Label(r, s, style);
    }
}
