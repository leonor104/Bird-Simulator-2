using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public int sticksNeeded = 12;

    public int sticksDelivered { get; private set; }
    public float timeElapsed { get; private set; }
    public bool won { get; private set; }

    public string Message { get; private set; } = "";
    public float MessageTimeLeft { get; private set; }

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
    }

    void Start()
    {
        SetCursorLocked(true);
        ShowMessage("Collect sticks and carry them back to your nest", 5f);
    }

    void Update()
    {
        if (!won) timeElapsed += Time.deltaTime;
        if (MessageTimeLeft > 0f) MessageTimeLeft -= Time.deltaTime;

        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (kb != null)
        {
            // the editor frees the cursor on escape by itself, so just make sure it stays free
            if (kb.escapeKey.wasPressedThisFrame)
                SetCursorLocked(false);

            if (kb.rKey.wasPressedThisFrame)
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        // click to grab the mouse again (also needed on start if the game window wasn't focused yet)
        if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            SetCursorLocked(true);
    }

    public void StickDelivered(int count)
    {
        sticksDelivered = Mathf.Min(sticksNeeded, sticksDelivered + count);

        if (sticksDelivered >= sticksNeeded)
        {
            won = true;
            ShowMessage("The nest is finished!", 8f);
        }
        else
        {
            ShowMessage(sticksDelivered + " / " + sticksNeeded + " sticks in the nest", 2.5f);
        }
    }

    public void ShowMessage(string text, float seconds = 3f)
    {
        Message = text;
        MessageTimeLeft = seconds;
    }

    void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
