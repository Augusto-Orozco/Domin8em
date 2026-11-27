using System.Collections.Generic;
using System.Linq;
using System.Text;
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
    [UnityEngine.Serialization.FormerlySerializedAs("joinPanel")]
    [SerializeField] private GameObject lobbyListPanel;
    [Tooltip("Contenedor (con Vertical Layout Group) donde aparece un botón por cada lobby.")]
    [SerializeField] private Transform roomListContent;
    [Tooltip("Botón con un texto TMP hijo; se usa como plantilla para cada lobby de la lista.")]
    [SerializeField] private Button roomButtonTemplate;
    [SerializeField] private TMP_Text emptyListText;
    [SerializeField] private Button createButton;
    [Tooltip("Largo del código de sala que se genera automáticamente.")]
    [SerializeField, Range(4, 8)] private int roomCodeLength = 5;

    [Header("Panel 2: dentro de la lobby")]
    [SerializeField] private GameObject roomPanel;
    [SerializeField] private TMP_Text roomCodeText;
    [SerializeField] private TMP_Text playersText;
    [SerializeField] private Button startGameButton;
    [SerializeField] private Button leaveRoomButton;

    [Header("General")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button quitButton;

    private const string CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private bool waitingToStart;
    private readonly Dictionary<string, RoomInfo> rooms = new Dictionary<string, RoomInfo>();
    private readonly List<GameObject> roomButtons = new List<GameObject>();

    private void Start()
    {
        PhotonNetwork.AutomaticallySyncScene = true;
        createButton.onClick.AddListener(CreateRoom);
        startGameButton.onClick.AddListener(StartGame);
        leaveRoomButton.onClick.AddListener(() => PhotonNetwork.LeaveRoom());
        roomButtonTemplate.gameObject.SetActive(false);
        if (quitButton != null)
        {
            quitButton.onClick.AddListener(QuitGame);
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
        if (lobbyListPanel.activeSelf == PhotonNetwork.InRoom || roomPanel.activeSelf != PhotonNetwork.InRoom)
        {
            RefreshUi();
        }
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

    private bool CanUseRooms()
    {
        if (PhotonNetwork.IsConnectedAndReady && !PhotonNetwork.InRoom)
        {
            if (string.IsNullOrEmpty(PhotonNetwork.NickName))
            {
                PhotonNetwork.NickName = "Jugador " + Random.Range(100, 999);
            }

            return true;
        }

        SetStatus("Espera a que termine de conectar con Photon.");
        return false;
    }

    public void CreateRoom()
    {
        if (CanUseRooms())
        {
            string code = new string(Enumerable.Range(0, roomCodeLength).Select(_ => CodeChars[Random.Range(0, CodeChars.Length)]).ToArray());
            SetStatus("Creando sala " + code + "...");
            PhotonNetwork.CreateRoom(code, new RoomOptions { MaxPlayers = maxPlayers, IsVisible = true, IsOpen = true });
        }
    }

    public void JoinRoom(string roomName)
    {
        if (CanUseRooms())
        {
            SetStatus("Entrando a '" + roomName + "'...");
            PhotonNetwork.JoinRoom(roomName);
        }
    }

    public void StartGame()
    {
        Room room = PhotonNetwork.CurrentRoom;
        if (room == null || !PhotonNetwork.IsMasterClient || room.PlayerCount < minPlayersToStart)
        {
            return;
        }

        room.SetCustomProperties(new ExitGames.Client.Photon.Hashtable
        {
            { SeedKey, Random.Range(int.MinValue, int.MaxValue) },
            { OrderKey, PhotonNetwork.PlayerList.Select(p => p.ActorNumber).OrderBy(n => n).ToArray() }
        });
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
        }
        else
        {
            SetStatus("No se pudo crear la sala: " + message);
        }
    }

    public override void OnJoinRoomFailed(short returnCode, string message) => SetStatus("No se pudo entrar: " + message);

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

    public override void OnPlayerEnteredRoom(Player newPlayer) => RefreshUi();

    public override void OnPlayerLeftRoom(Player otherPlayer) => RefreshUi();

    public override void OnMasterClientSwitched(Player newMasterClient) => RefreshUi();

    public override void OnDisconnected(DisconnectCause cause)
    {
        SetStatus("Desconectado de Photon: " + cause);
        RefreshUi();
    }

    private void RefreshUi()
    {
        bool inRoom = PhotonNetwork.InRoom;
        lobbyListPanel.SetActive(!inRoom);
        roomPanel.SetActive(inRoom);
        createButton.interactable = PhotonNetwork.IsConnectedAndReady && !inRoom;
        leaveRoomButton.interactable = inRoom;
        startGameButton.gameObject.SetActive(inRoom && PhotonNetwork.IsMasterClient);
        startGameButton.interactable = inRoom && PhotonNetwork.CurrentRoom.PlayerCount >= minPlayersToStart;

        if (!inRoom)
        {
            roomCodeText.text = string.Empty;
            playersText.text = string.Empty;
            return;
        }

        Room room = PhotonNetwork.CurrentRoom;
        roomCodeText.text = "Código: " + room.Name;
        StringBuilder builder = new StringBuilder();
        builder.AppendFormat("Jugadores: {0}/{1}\n", room.PlayerCount, room.MaxPlayers);
        foreach (Player player in PhotonNetwork.PlayerList.OrderBy(p => p.ActorNumber))
        {
            builder.Append("• ")
                .Append(string.IsNullOrEmpty(player.NickName) ? "Jugador " + player.ActorNumber : player.NickName)
                .Append(player.IsMasterClient ? " (anfitrión)" : string.Empty)
                .Append(player.IsLocal ? " ← tú" : string.Empty)
                .Append('\n');
        }

        if (!PhotonNetwork.IsMasterClient)
        {
            builder.Append("Esperando a que el anfitrión inicie...");
        }

        playersText.text = builder.ToString();
    }

    private void RebuildRoomList()
    {
        emptyListText.text = rooms.Count == 0 ? "No hay lobbys abiertas. ¡Crea una!" : string.Empty;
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
            button.GetComponentInChildren<TMP_Text>(true).text =
                string.Format("Lobby {0}   ·   {1}/{2} jugadores", roomName, info.PlayerCount, info.MaxPlayers);
            button.onClick.AddListener(() => JoinRoom(roomName));
            roomButtons.Add(button.gameObject);
        }
    }

    private void PlaceEmptyListText()
    {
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

    private void SetStatus(string message)
    {
        statusText.text = message;
    }
}
