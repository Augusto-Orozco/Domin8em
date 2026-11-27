using System.Collections.Generic;
using System.Linq;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LobbyMenu : MonoBehaviourPunCallbacks
{
    public const string SeedKey = "seed";
    public const string OrderKey = "order";

    [Header("Photon")]
    [SerializeField] private string gameVersion = "0.1";
    [SerializeField, Range(1, 4)] private byte maxPlayers = 4;
    [Tooltip("Jugadores mínimos para que el anfitrión pueda iniciar (1 permite probar solo).")]
    [SerializeField, Range(1, 4)] private int minPlayersToStart = 2;
    [Tooltip("Nombre exacto de la escena de juego (debe estar en File > Build Profiles).")]
    [SerializeField] private string gameSceneName = "GameScene";

    [Header("Panel 1: lobbys disponibles")]
    [Tooltip("Panel inicial: lista de lobbys abiertas + botón Crear.")]
    [UnityEngine.Serialization.FormerlySerializedAs("joinPanel")]
    [SerializeField] private GameObject lobbyListPanel;
    [Tooltip("Contenedor (con Vertical Layout Group) donde aparece un botón por cada lobby.")]
    [SerializeField] private Transform roomListContent;
    [Tooltip("Botón con un texto TMP hijo; se usa como plantilla para cada lobby de la lista.")]
    [SerializeField] private Button roomButtonTemplate;
    [Tooltip("Opcional: texto que se muestra cuando no hay lobbys abiertas.")]
    [SerializeField] private TMP_Text emptyListText;
    [SerializeField] private Button createButton;
    [Tooltip("Largo del código de sala que se genera automáticamente.")]
    [SerializeField, Range(4, 8)] private int roomCodeLength = 5;
    [Tooltip("Opcional: unirse escribiendo el código (para lobbys que no salgan en la lista).")]
    [SerializeField] private TMP_InputField joinRoomNameInput;
    [SerializeField] private Button joinButton;

    [Header("Panel 2: dentro de la lobby")]
    [Tooltip("Se muestra al crear o entrar a una lobby: código, jugadores y botón para iniciar.")]
    [SerializeField] private GameObject roomPanel;
    [Tooltip("Muestra el código de la sala para compartirlo.")]
    [SerializeField] private TMP_Text roomCodeText;
    [SerializeField] private TMP_Text playersText;
    [SerializeField] private Button startGameButton;
    [SerializeField] private Button leaveRoomButton;

    [Header("General (opcional)")]
    [SerializeField] private TMP_InputField playerNameInput;
    [SerializeField] private TMP_Text statusText;

    private bool waitingToStart;
    private readonly Dictionary<string, RoomInfo> rooms = new Dictionary<string, RoomInfo>();
    private readonly List<GameObject> roomButtons = new List<GameObject>();

    private void Start()
    {
        PhotonNetwork.AutomaticallySyncScene = true;

        AddListener(createButton, CreateRoom);
        AddListener(joinButton, JoinRoomByName);
        AddListener(startGameButton, StartGame);
        AddListener(leaveRoomButton, LeaveRoom);
        if (roomButtonTemplate != null)
        {
            roomButtonTemplate.gameObject.SetActive(false);
        }

        PlaceEmptyListText();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (PhotonNetwork.InRoom)
        {
            if (PhotonNetwork.IsMasterClient)
            {
                PhotonNetwork.CurrentRoom.IsOpen = true;
                PhotonNetwork.CurrentRoom.IsVisible = true;
            }

            SetStatus("Partida terminada. Estás en la lobby " + PhotonNetwork.CurrentRoom.Name + ".");
        }
        else if (!PhotonNetwork.IsConnected)
        {
            SetStatus("Conectando a Photon...");
            PhotonNetwork.GameVersion = gameVersion;
            PhotonNetwork.ConnectUsingSettings();
        }
        else if (!PhotonNetwork.InLobby)
        {
            PhotonNetwork.JoinLobby();
        }

        RefreshUi();
    }

    private void Update()
    {
        bool inRoom = PhotonNetwork.InRoom;
        bool listWrong = lobbyListPanel != null && lobbyListPanel.activeSelf == inRoom;
        bool roomWrong = roomPanel != null && roomPanel.activeSelf != inRoom;
        if (listWrong || roomWrong)
        {
            RefreshUi();
        }
    }

    public void CreateRoom()
    {
        if (!CanUseRooms())
        {
            return;
        }

        ApplyNickName();
        string code = GenerateRoomCode();
        RoomOptions options = new RoomOptions { MaxPlayers = maxPlayers, IsVisible = true, IsOpen = true };
        SetStatus("Creando sala " + code + "...");
        PhotonNetwork.CreateRoom(code, options);
    }

    private string GenerateRoomCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        char[] code = new char[roomCodeLength];
        for (int i = 0; i < code.Length; i++)
        {
            code[i] = chars[Random.Range(0, chars.Length)];
        }

        return new string(code);
    }

    public void JoinRoomByName()
    {
        string roomName = ReadInput(joinRoomNameInput).ToUpperInvariant();
        if (string.IsNullOrEmpty(roomName))
        {
            SetStatus("Escribe el código de la sala.");
            return;
        }

        JoinRoom(roomName);
    }

    public void JoinRoom(string roomName)
    {
        if (!CanUseRooms())
        {
            return;
        }

        ApplyNickName();
        SetStatus("Entrando a '" + roomName + "'...");
        PhotonNetwork.JoinRoom(roomName);
    }

    public void LeaveRoom()
    {
        if (PhotonNetwork.InRoom)
        {
            PhotonNetwork.LeaveRoom();
        }
    }

    public void StartGame()
    {
        Room room = PhotonNetwork.CurrentRoom;
        if (room == null || !PhotonNetwork.IsMasterClient)
        {
            return;
        }

        if (room.PlayerCount < minPlayersToStart)
        {
            SetStatus(string.Format("Se necesitan al menos {0} jugadores.", minPlayersToStart));
            return;
        }

        int[] order = PhotonNetwork.PlayerList.Select(p => p.ActorNumber).OrderBy(n => n).ToArray();
        ExitGames.Client.Photon.Hashtable props = new ExitGames.Client.Photon.Hashtable
        {
            { SeedKey, Random.Range(int.MinValue, int.MaxValue) },
            { OrderKey, order }
        };
        room.SetCustomProperties(props);
        room.IsOpen = false;
        room.IsVisible = false;

        waitingToStart = true;
        SetStatus("Iniciando partida...");
    }

    public override void OnRoomPropertiesUpdate(ExitGames.Client.Photon.Hashtable changed)
    {
        if (waitingToStart && PhotonNetwork.IsMasterClient && changed.ContainsKey(SeedKey))
        {
            waitingToStart = false;
            PhotonNetwork.LoadLevel(gameSceneName);
        }
    }

    public override void OnConnectedToMaster()
    {
        SetStatus("Conectado (región " + PhotonNetwork.CloudRegion + "). Entrando al lobby...");
        PhotonNetwork.JoinLobby();
    }

    public override void OnJoinedLobby()
    {
        SetStatus("Listo: elige una lobby o crea una.");
        RebuildRoomList();
        RefreshUi();
    }

    public override void OnRoomListUpdate(List<RoomInfo> roomList)
    {
        foreach (RoomInfo info in roomList)
        {
            if (info.RemovedFromList || !info.IsOpen || !info.IsVisible)
            {
                rooms.Remove(info.Name);
            }
            else
            {
                rooms[info.Name] = info;
            }
        }

        RebuildRoomList();
    }

    public override void OnCreateRoomFailed(short returnCode, string message)
    {
        if (returnCode == ErrorCode.GameIdAlreadyExists)
        {
            CreateRoom();
            return;
        }

        SetStatus("No se pudo crear la sala: " + message);
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        SetStatus("No se pudo entrar: " + message);
    }

    public override void OnJoinedRoom()
    {
        rooms.Clear();
        RebuildRoomList();
        SetStatus("Estás en la sala " + PhotonNetwork.CurrentRoom.Name + ".");
        RefreshUi();
    }

    public override void OnLeftRoom()
    {
        SetStatus("Saliste de la sala.");
        RefreshUi();
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        RefreshUi();
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        RefreshUi();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        RefreshUi();
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        SetStatus("Desconectado de Photon: " + cause);
        RefreshUi();
    }

    private void RefreshUi()
    {
        bool inRoom = PhotonNetwork.InRoom;
        bool ready = PhotonNetwork.IsConnectedAndReady && !inRoom;

        SetActive(lobbyListPanel, !inRoom);
        SetActive(roomPanel, inRoom);
        SetInteractable(createButton, ready);
        SetInteractable(joinButton, ready);
        SetInteractable(leaveRoomButton, inRoom);

        if (startGameButton != null)
        {
            startGameButton.gameObject.SetActive(inRoom && PhotonNetwork.IsMasterClient);
            startGameButton.interactable = inRoom && PhotonNetwork.CurrentRoom.PlayerCount >= minPlayersToStart;
        }

        if (roomCodeText != null)
        {
            roomCodeText.text = inRoom ? "Código: " + PhotonNetwork.CurrentRoom.Name : string.Empty;
        }

        if (playersText != null)
        {
            if (!inRoom)
            {
                playersText.text = string.Empty;
            }
            else
            {
                Room room = PhotonNetwork.CurrentRoom;
                System.Text.StringBuilder builder = new System.Text.StringBuilder();
                builder.AppendFormat("Jugadores: {0}/{1}\n", room.PlayerCount, room.MaxPlayers);
                foreach (Player player in PhotonNetwork.PlayerList.OrderBy(p => p.ActorNumber))
                {
                    builder.Append("• ").Append(DisplayName(player));
                    if (player.IsMasterClient)
                    {
                        builder.Append(" (anfitrión)");
                    }

                    if (player.IsLocal)
                    {
                        builder.Append(" ← tú");
                    }

                    builder.Append('\n');
                }

                if (!PhotonNetwork.IsMasterClient)
                {
                    builder.Append("Esperando a que el anfitrión inicie...");
                }

                playersText.text = builder.ToString();
            }
        }
    }

    private void RebuildRoomList()
    {
        if (emptyListText != null)
        {
            emptyListText.text = rooms.Count == 0 ? "No hay lobbys abiertas. ¡Crea una!" : string.Empty;
        }

        if (roomListContent == null || roomButtonTemplate == null)
        {
            return;
        }

        foreach (GameObject button in roomButtons)
        {
            Destroy(button);
        }

        roomButtons.Clear();
        foreach (RoomInfo info in rooms.Values.OrderBy(r => r.Name))
        {
            Button button = Instantiate(roomButtonTemplate, roomListContent);
            button.gameObject.SetActive(true);
            string roomName = info.Name;
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.text = string.Format("Lobby {0}   ·   {1}/{2} jugadores", roomName, info.PlayerCount, info.MaxPlayers);
            }

            button.onClick.AddListener(() => JoinRoom(roomName));
            roomButtons.Add(button.gameObject);
        }
    }

    private void PlaceEmptyListText()
    {
        if (emptyListText == null || roomListContent == null)
        {
            return;
        }

        ScrollRect scroll = roomListContent.GetComponentInParent<ScrollRect>(true);
        RectTransform area = scroll != null ? (RectTransform)scroll.transform : (RectTransform)roomListContent;
        RectTransform rect = emptyListText.rectTransform;
        rect.SetParent(area.parent, false);
        rect.SetSiblingIndex(area.GetSiblingIndex() + 1);
        rect.anchorMin = area.anchorMin;
        rect.anchorMax = area.anchorMax;
        rect.pivot = area.pivot;
        rect.anchoredPosition = area.anchoredPosition;
        rect.sizeDelta = area.sizeDelta;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;

        emptyListText.alignment = TextAlignmentOptions.Center;
        emptyListText.textWrappingMode = TextWrappingModes.Normal;
        emptyListText.enableAutoSizing = true;
        emptyListText.fontSizeMin = 14f;
        emptyListText.fontSizeMax = 32f;
        emptyListText.margin = new Vector4(20f, 0f, 20f, 0f);
        emptyListText.raycastTarget = false;
        emptyListText.text = string.Empty;
    }

    private bool CanUseRooms()
    {
        if (PhotonNetwork.IsConnectedAndReady && !PhotonNetwork.InRoom)
        {
            return true;
        }

        SetStatus("Espera a que termine de conectar con Photon.");
        return false;
    }

    private void ApplyNickName()
    {
        string nick = ReadInput(playerNameInput);
        PhotonNetwork.NickName = string.IsNullOrEmpty(nick) ? "Jugador " + Random.Range(100, 999) : nick;
    }

    private static string DisplayName(Player player)
    {
        return string.IsNullOrEmpty(player.NickName) ? "Jugador " + player.ActorNumber : player.NickName;
    }

    private static string ReadInput(TMP_InputField input)
    {
        return input != null ? input.text.Trim() : string.Empty;
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }

        Debug.Log("[Lobby] " + message);
    }

    private static void AddListener(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null)
        {
            button.onClick.AddListener(action);
        }
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null)
        {
            target.SetActive(active);
        }
    }

    private static void SetInteractable(Button button, bool interactable)
    {
        if (button != null)
        {
            button.interactable = interactable;
        }
    }
}
