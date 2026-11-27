using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GameHud : MonoBehaviour
{
    [SerializeField] private DominoGameMode gameMode;
    [SerializeField] private GameNetworkManager networkManager;

    [Header("Tu UI")]
    [Tooltip("Imagen con Image Type = Filled (el Timer).")]
    [SerializeField] private Image timerFill;
    [Tooltip("Texto de munición (el Text (TMP) dentro de Balas).")]
    [SerializeField] private TMP_Text ammoText;
    [Tooltip("Opcional: imagen Filled de la vida (Vida).")]
    [SerializeField] private Image healthFill;

    [Header("Pantalla de fin (opcional; se genera si está vacía)")]
    [SerializeField] private GameObject endScreen;
    [SerializeField] private TMP_Text endTitle;
    [SerializeField] private TMP_Text endDetail;
    [SerializeField] private Color loseColor = new Color(0.9f, 0.15f, 0.15f);
    [SerializeField] private Color winColor = new Color(1f, 0.85f, 0.2f);

    private PlayerMovement player;
    private PlayerHealth health;
    private int lastSeconds = -1;
    private int localIndex = -1;
    private bool wasEliminated;
    private bool resultLocked;
    private bool localWon;

    private void Awake()
    {
        if (gameMode == null)
        {
            gameMode = FindAnyObjectByType<DominoGameMode>();
        }

        if (networkManager == null)
        {
            networkManager = FindAnyObjectByType<GameNetworkManager>();
        }

        if (endScreen == null)
        {
            BuildEndScreen();
        }

        endScreen.SetActive(false);
    }

    private void OnEnable()
    {
        PlayerMovement.LocalReady += Bind;
        if (PlayerMovement.Local != null)
        {
            Bind(PlayerMovement.Local);
        }
    }

    private void OnDisable()
    {
        PlayerMovement.LocalReady -= Bind;
        Unbind();
    }

    private void Bind(PlayerMovement local)
    {
        if (local == player)
        {
            return;
        }

        Unbind();
        player = local;
        health = local.GetComponent<PlayerHealth>();
        if (health != null)
        {
            localIndex = health.PlayerIndex;
        }

        player.AmmoChanged += RefreshAmmo;
        if (health != null)
        {
            health.HealthChanged += RefreshHealth;
            RefreshHealth(health);
        }

        RefreshAmmo(player);
    }

    private void Unbind()
    {
        if (player != null)
        {
            player.AmmoChanged -= RefreshAmmo;
        }

        if (health != null)
        {
            health.HealthChanged -= RefreshHealth;
        }

        player = null;
        health = null;
    }

    private void Update()
    {
        RefreshTimer();
        RefreshEndScreen();
    }

    private void RefreshTimer()
    {
        if (timerFill == null || gameMode == null || gameMode.Scoreboard == null)
        {
            return;
        }

        timerFill.fillAmount = gameMode.MatchDuration > 0f ? Mathf.Clamp01(gameMode.TimeRemaining / gameMode.MatchDuration) : 0f;
    }

    private void RefreshAmmo(PlayerMovement source)
    {
        if (ammoText == null)
        {
            return;
        }

        if (source.IsSpectating)
        {
            ammoText.text = "-";
        }
        else if (source.IsReloading)
        {
            ammoText.text = "Recargando...";
        }
        else
        {
            ammoText.text = string.Format("{0}/{1}  x{2}", source.AmmoInMagazine, source.magazineSize, source.SpareMagazines);
        }
    }

    private void RefreshHealth(PlayerHealth source)
    {
        if (healthFill != null)
        {
            healthFill.fillAmount = source.MaxHealth > 0f ? Mathf.Clamp01(source.CurrentHealth / source.MaxHealth) : 0f;
        }
    }

    private void RefreshEndScreen()
    {
        bool over = gameMode != null && gameMode.IsOver;
        if (health != null)
        {
            localIndex = health.PlayerIndex;
            wasEliminated |= health.IsEliminated;
        }

        bool eliminated = wasEliminated;
        if (!over && !eliminated)
        {
            if (endScreen.activeSelf)
            {
                endScreen.SetActive(false);
            }

            return;
        }

        if (!endScreen.activeSelf)
        {
            endScreen.SetActive(true);
            lastSeconds = -1;
        }

        if (!over)
        {
            SetTitle("PERDISTE", loseColor);
            SetDetail("Observa la partida: WASD para moverte, Espacio/Ctrl para subir/bajar, Shift más rápido.");
            return;
        }

        if (!resultLocked)
        {
            resultLocked = true;
            localWon = localIndex >= 0 && gameMode.Scoreboard.Winners.Contains(localIndex);
        }

        bool won = localWon;
        SetTitle(won ? "¡GANASTE!" : "PERDISTE", won ? winColor : loseColor);

        float returnAt = networkManager != null ? networkManager.ReturnToLobbyTime : -1f;
        int seconds = returnAt > 0f ? Mathf.Max(0, Mathf.CeilToInt(returnAt - Time.time)) : 0;
        if (seconds != lastSeconds)
        {
            lastSeconds = seconds;
            SetDetail(gameMode.DescribeResult() + (returnAt > 0f ? "\nVolviendo al lobby en " + seconds + " s..." : string.Empty));
        }
    }

    private void SetTitle(string text, Color color)
    {
        if (endTitle != null && endTitle.text != text)
        {
            endTitle.text = text;
            endTitle.color = color;
        }
    }

    private void SetDetail(string text)
    {
        if (endDetail != null && endDetail.text != text)
        {
            endDetail.text = text;
        }
    }

    private void BuildEndScreen()
    {
        Canvas canvas = timerFill != null ? timerFill.canvas : GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObject = new GameObject("FinCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
        }

        endScreen = new GameObject("PantallaFin", typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)endScreen.transform;
        rect.SetParent(canvas.rootCanvas.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.SetAsLastSibling();
        Image background = endScreen.GetComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.45f);
        background.raycastTarget = false;

        endTitle = CreateText("Titulo", rect, 96f, new Vector2(0f, 0.5f), new Vector2(1f, 0.75f));
        endTitle.fontStyle = FontStyles.Bold;
        endDetail = CreateText("Detalle", rect, 32f, new Vector2(0.1f, 0.25f), new Vector2(0.9f, 0.5f));
    }

    private static TMP_Text CreateText(string name, RectTransform parent, float size, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rect = (RectTransform)textObject.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }
}
