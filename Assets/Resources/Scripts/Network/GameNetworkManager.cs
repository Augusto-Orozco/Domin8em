using System;
using System.Collections;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PhotonView))]
[DefaultExecutionOrder(-200)]
public class GameNetworkManager : MonoBehaviourPunCallbacks, IDominoNetworkBridge
{
    [SerializeField] private DominoManager dominoManager;
    [SerializeField] private DominoGameMode gameMode;
    [Tooltip("Ruta en Resources del prefab del jugador (sin extensión). Debe tener PhotonView y PlayerNetwork.")]
    [SerializeField] private string playerPrefabPath = "Prefabs/Player/Player";
    [Tooltip("Un punto por jugador: J1 usa el 0, J2 el 1...")]
    [SerializeField] private Transform[] spawnPoints;
    [Tooltip("Escena a la que se vuelve al salir de la partida.")]
    [SerializeField] private string menuSceneName = "Start";
    [Tooltip("Segundos mostrando el resultado antes de volver todos al lobby.")]
    [SerializeField, Min(1f)] private float returnToLobbyDelay = 8f;
    [Tooltip("Sonido al colocar una ficha (si está vacío se carga de Resources/Imports).")]
    [SerializeField] private AudioClip placeSound;
    [SerializeField, Range(0f, 1f)] private float placeVolume = 0.8f;

    private bool matchStarted;

    public static GameNetworkManager Instance { get; private set; }

    public bool HasAuthority => PhotonNetwork.IsMasterClient;

    public float ReturnToLobbyTime { get; private set; } = -1f;

    private static ExitGames.Client.Photon.Hashtable RoomProperties => PhotonNetwork.CurrentRoom.CustomProperties;

    private void Awake()
    {
        if (dominoManager == null)
        {
            dominoManager = DominoManager.Instance;
        }

        if (gameMode == null)
        {
            gameMode = DominoGameMode.Instance;
        }

        Instance = this;
        DominoNetwork.Bridge = this;
    }

    public override void OnEnable()
    {
        base.OnEnable();
        gameMode.GameEnded += OnGameEnded;
    }

    public override void OnDisable()
    {
        base.OnDisable();
        gameMode.GameEnded -= OnGameEnded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (ReferenceEquals(DominoNetwork.Bridge, this))
        {
            DominoNetwork.Bridge = null;
        }
    }

    private void Start()
    {
        if (!PhotonNetwork.InRoom)
        {
            SceneManager.LoadScene(menuSceneName);
            return;
        }

        EnsureMatchStarted();
        int localIndex = GetPlayerIndex(PhotonNetwork.LocalPlayer);
        if (localIndex < 0)
        {
            Debug.LogWarning("GameNetworkManager: este jugador no está en el orden de la sala (entró tarde).", this);
            return;
        }

        Transform point = spawnPoints != null && spawnPoints.Length > 0 ? spawnPoints[Mathf.Min(localIndex, spawnPoints.Length - 1)] : null;
        Pose spawn = point != null
            ? new Pose(point.position, point.rotation)
            : new Pose(transform.position + Vector3.right * (localIndex * 3f), transform.rotation);
        PhotonNetwork.Instantiate(playerPrefabPath, spawn.position, spawn.rotation, 0, new object[] { localIndex });
    }

    private void OnGameEnded(DominoScoreboard scoreboard)
    {
        if (ReturnToLobbyTime < 0f)
        {
            ReturnToLobbyTime = Time.time + returnToLobbyDelay;
            StartCoroutine(ReturnToLobbyAfterDelay());
        }
    }

    private IEnumerator ReturnToLobbyAfterDelay()
    {
        yield return new WaitForSeconds(returnToLobbyDelay);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (PhotonNetwork.IsMasterClient)
        {
            DominoNetwork.Bridge = null;
            PhotonNetwork.DestroyAll();
            PhotonNetwork.LoadLevel(menuSceneName);
        }
    }

    public override void OnLeftRoom()
    {
        DominoNetwork.Bridge = null;
        SceneManager.LoadScene(menuSceneName);
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        int index = GetPlayerIndex(otherPlayer);
        if (index >= 0)
        {
            SendAuthoritative(nameof(RpcPlayerLeft), index);
        }
    }

    public void RequestPlacement(DominoPlacementRequest r)
    {
        photonView.RPC(nameof(RpcRequestPlacement), RpcTarget.MasterClient,
            r.PlayerIndex, r.TileId, (int)r.Mode, r.Target.TileId, (int)r.Target.End, (int)r.AttachEnd,
            r.BendAngle, r.TiltAngle, r.TwistAngle, r.GroundPoint, r.Facing, (int)r.StartOrientation, r.StartYaw,
            r.BuilderPosition);
    }

    public void RequestDraw(int player) => photonView.RPC(nameof(RpcRequestDraw), RpcTarget.MasterClient, player);

    public void ReportTileDestroyed(int tileId) => SendAuthoritative(nameof(RpcDestroyTile), tileId);

    public void ReportKill(int killer, int victim) => SendAuthoritative(nameof(RpcKill), killer, victim);

    public void ReportTimeUp() => SendAuthoritative(nameof(RpcTimeUp));

    private void SendAuthoritative(string method, params object[] args)
    {
        if (HasAuthority)
        {
            photonView.RPC(method, RpcTarget.AllBufferedViaServer, args);
        }
    }

    private bool IsValidRequest(int player, PhotonMessageInfo info)
    {
        return HasAuthority && EnsureMatchStarted() && GetPlayerIndex(info.Sender) == player;
    }

    private static DominoPlacementRequest CreateRequest(int player, int tileId, int mode, int targetTile, int targetEnd, int attachEnd)
    {
        return new DominoPlacementRequest
        {
            PlayerIndex = player,
            TileId = tileId,
            Mode = (DominoPlacementMode)mode,
            Target = new DominoEndRef(targetTile, (DominoEnd)targetEnd),
            AttachEnd = (DominoEnd)attachEnd
        };
    }

    [PunRPC]
    private void RpcRequestPlacement(int player, int tileId, int mode, int targetTile, int targetEnd, int attachEnd,
        float bend, float tilt, float twist, Vector3 ground, Vector3 facing, int orientation, float yaw,
        Vector3 builder, PhotonMessageInfo info)
    {
        if (!IsValidRequest(player, info))
        {
            return;
        }

        DominoPlacementRequest request = CreateRequest(player, tileId, mode, targetTile, targetEnd, attachEnd);
        request.BendAngle = bend;
        request.TiltAngle = tilt;
        request.TwistAngle = twist;
        request.GroundPoint = ground;
        request.Facing = facing;
        request.StartOrientation = (DominoStartOrientation)orientation;
        request.StartYaw = yaw;
        request.BuilderPosition = builder;

        DominoPlacementResolution resolution = dominoManager.ResolvePlacement(request);
        if (resolution.IsValid)
        {
            photonView.RPC(nameof(RpcApplyPlacement), RpcTarget.AllBufferedViaServer,
                player, tileId, mode, targetTile, targetEnd, attachEnd, resolution.Pose.position, resolution.Pose.rotation);
        }
    }

    [PunRPC]
    private void RpcRequestDraw(int player, PhotonMessageInfo info)
    {
        if (IsValidRequest(player, info) && dominoManager.Match.ValidateDraw(player) == DominoError.None)
        {
            photonView.RPC(nameof(RpcApplyDraw), RpcTarget.AllBufferedViaServer, player);
        }
    }

    [PunRPC]
    private void RpcApplyPlacement(int player, int tileId, int mode, int targetTile, int targetEnd, int attachEnd,
        Vector3 position, Quaternion rotation)
    {
        if (EnsureMatchStarted())
        {
            dominoManager.ApplyAuthoritativePlacement(
                CreateRequest(player, tileId, mode, targetTile, targetEnd, attachEnd), new Pose(position, rotation), out _);
            if (placeSound == null)
            {
                placeSound = Resources.Load<AudioClip>("Imports/u_scysdwddsp-wood-effect-254997");
            }

            if (placeSound != null)
            {
                AudioSource.PlayClipAtPoint(placeSound, position, placeVolume);
            }
        }
    }

    [PunRPC]
    private void RpcApplyDraw(int player)
    {
        if (EnsureMatchStarted())
        {
            dominoManager.TryDraw(player, out _);
        }
    }

    [PunRPC]
    private void RpcDestroyTile(int tileId)
    {
        if (EnsureMatchStarted())
        {
            dominoManager.DestroyPlacedTile(tileId);
        }
    }

    [PunRPC]
    private void RpcKill(int killer, int victim)
    {
        if (!EnsureMatchStarted())
        {
            return;
        }

        gameMode.ReportKill(killer, victim);
        if (gameMode.Scoreboard.IsEliminated(victim) && PlayerNetwork.TryGet(victim, out PlayerNetwork avatar))
        {
            avatar.HandleDeath();
        }
    }

    [PunRPC]
    private void RpcPlayerLeft(int player)
    {
        if (EnsureMatchStarted())
        {
            gameMode.ReportLeave(player);
        }
    }

    [PunRPC]
    private void RpcTimeUp()
    {
        if (EnsureMatchStarted())
        {
            gameMode.EndByTime();
        }
    }

    private bool EnsureMatchStarted()
    {
        if (matchStarted)
        {
            return dominoManager.IsReady;
        }

        matchStarted = true;
        if (!(RoomProperties.TryGetValue(LobbyMenu.SeedKey, out object seedValue) && seedValue is int seed))
        {
            seed = 17;
            foreach (char c in PhotonNetwork.CurrentRoom.Name)
            {
                seed = seed * 31 + c;
            }
        }

        if (!dominoManager.StartMatch(seed))
        {
            return false;
        }

        gameMode.SetParticipants(TryGetOrder(out int[] order) ? order.Length : PhotonNetwork.CurrentRoom.PlayerCount);
        return true;
    }

    private static bool TryGetOrder(out int[] order)
    {
        order = null;
        return PhotonNetwork.CurrentRoom != null && RoomProperties.TryGetValue(LobbyMenu.OrderKey, out object value) &&
               (order = value as int[]) != null;
    }

    public static int GetPlayerIndex(Player player)
    {
        if (player == null || PhotonNetwork.CurrentRoom == null)
        {
            return -1;
        }

        if (TryGetOrder(out int[] order))
        {
            return Array.IndexOf(order, player.ActorNumber);
        }

        return Array.FindAll(PhotonNetwork.PlayerList, other => other.ActorNumber < player.ActorNumber).Length;
    }
}
