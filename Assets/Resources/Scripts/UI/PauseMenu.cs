using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class PauseMenu : MonoBehaviour
{
    [SerializeField] private Key toggleKey = Key.Escape;

    [Header("Panel propio (opcional; se genera si está vacío)")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button leaveMatchButton;
    [SerializeField] private Button quitGameButton;

    public bool IsOpen => panel != null && panel.activeSelf;

    private void Awake()
    {
        if (panel == null)
        {
            BuildPanel();
        }

        resumeButton.onClick.AddListener(Close);
        leaveMatchButton.onClick.AddListener(LeaveMatch);
        quitGameButton.onClick.AddListener(QuitGame);
        panel.SetActive(false);
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current[toggleKey].wasPressedThisFrame)
        {
            if (IsOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }
    }

    public void Open()
    {
        panel.SetActive(true);
        panel.transform.SetAsLastSibling();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Close()
    {
        panel.SetActive(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    public void LeaveMatch()
    {
        panel.SetActive(false);
        PhotonNetwork.LeaveRoom();
    }

    public void QuitGame()
    {
        PhotonNetwork.Disconnect();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void BuildPanel()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            canvas = new GameObject("PausaCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        panel = new GameObject("PanelPausa", typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)panel.transform;
        rect.SetParent(canvas.rootCanvas.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);

        VerticalLayoutGroup layout = new GameObject("Opciones", typeof(RectTransform), typeof(VerticalLayoutGroup)).GetComponent<VerticalLayoutGroup>();
        RectTransform box = (RectTransform)layout.transform;
        box.SetParent(rect, false);
        box.sizeDelta = new Vector2(420f, 360f);
        layout.spacing = 20f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;

        TMP_Text title = CreateText(box, "PAUSA", 64f);
        title.fontStyle = FontStyles.Bold;
        title.gameObject.AddComponent<LayoutElement>().preferredHeight = 90f;

        resumeButton = CreateButton(box, "Continuar", new Color(0.2f, 0.55f, 0.25f));
        leaveMatchButton = CreateButton(box, "Salir al lobby", new Color(0.25f, 0.35f, 0.6f));
        quitGameButton = CreateButton(box, "Salir del juego", new Color(0.65f, 0.2f, 0.2f));
    }

    private static Button CreateButton(Transform parent, string label, Color color)
    {
        GameObject buttonObject = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        buttonObject.transform.SetParent(parent, false);
        buttonObject.GetComponent<Image>().color = color;
        buttonObject.GetComponent<LayoutElement>().preferredHeight = 70f;
        CreateText(buttonObject.transform, label, 32f);
        return buttonObject.GetComponent<Button>();
    }

    private static TMP_Text CreateText(Transform parent, string text, float size)
    {
        GameObject textObject = new GameObject("Texto", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rect = (RectTransform)textObject.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        TextMeshProUGUI label = textObject.GetComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }
}
