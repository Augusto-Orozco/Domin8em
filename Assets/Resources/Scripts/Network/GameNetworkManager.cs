using System;
using System.Collections;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PhotonView))]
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
    [Tooltip("Sin sala de Photon, crear un jugador local para probar offline.")]
    [SerializeField] private bool spawnOfflinePlayer = true;
    [Tooltip("Segundos mostrando el resultado antes de volver todos al lobby.")]
    [SerializeField, Min(1f)] private float returnToLobbyDelay = 8f;

    private bool matchStarted;

    public int LocalPlayerIndex { get; private set; } = -1;

    public bool HasAuthority => PhotonNetwork.IsMasterClient;

    public float ReturnToLobbyTime { get; private set; } = -1f;

    public override void OnEnable()
    {
        base.OnEnable();
        if (gameMode != null)
        {
            gameMode.GameEnded += OnGameEnded;
        }
    }

    public override void OnDisable()
    {
        base.OnDisable();
        if (gameMode != null)
        {
            gameMode.GameEnded -= OnGameEnded;
        }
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

        if (!PhotonNetwork.InRoom)
        {
            SceneManager.LoadScene(menuSceneName);
            yield break;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            DominoNetwork.Bridge = null;
            PhotonNetwork.DestroyAll();
            PhotonNetwork.LoadLevel(menuSceneName);
        }
    }

    private void Awake()
    {
        if (dominoManager == null)
        {
            dominoManager = FindAnyObjectByType<DominoManager>();
        }

        if (gameMode == null)
        {
            gameMode = FindAnyObjectByType<DominoGameMode>();
        }

        if (PhotonNetwork.InRoom)
        {
            DominoNetwork.Bridge = this;
        }
    }

    private void OnDestroy()
    {
        if (ReferenceEquals(DominoNetwork.Bridge, this))
        {
            DominoNetwork.Bridge = null;
        }
    }

    private void Start()
    {
        if (!PhotonNetwork.InRoom)
        {
            if (spawnOfflinePlayer)
            {
                SpawnOffline();
            }

            return;
        }

        EnsureMatchStarted();
        LocalPlayerIndex = GetPlayerIndex(PhotonNetwork.LocalPlayer);
        if (LocalPlayerIndex < 0)
        {
            Debug.LogWarning("GameNetworkManager: este jugador no está en el orden de la sala (entró tarde).", this);
            return;
        }

        Pose spawn = GetSpawnPose(LocalPlayerIndex);
        PhotonNetwork.Instantiate(playerPrefabPath, spawn.position, spawn.rotation, 0, new object[] { LocalPlayerIndex });
    }

    public void LeaveGame()
    {
        if (PhotonNetwork.InRoom)
        {
            PhotonNetwork.LeaveRoom();
        }
        else
        {
            SceneManager.LoadScene(menuSceneName);
        }
    }

    public override void OnLeftRoom()
    {
        DominoNetwork.Bridge = null;
        SceneManager.LoadScene(menuSceneName);
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        Debug.Log(string.Format("Dominó: salió {0} (J{1}).", otherPlayer.NickName, GetPlayerIndex(otherPlayer) + 1), this);
    }

    public void RequestPlacement(DominoPlacementRequest r)
    {
        photonView.RPC(nameof(RpcRequestPlacement), RpcTarget.MasterClient,
            r.PlayerIndex, r.TileId, (int)r.Mode, r.Target.TileId, (int)r.Target.End, (int)r.AttachEnd,
            r.BendAngle, r.TiltAngle, r.TwistAngle, r.GroundPoint, r.Facing, (int)r.StartOrientation, r.StartYaw,
            r.BuilderPosition);
    }

    public void RequestDraw(int player)
    {
        photonView.RPC(nameof(RpcRequestDraw), RpcTarget.MasterClient, player);
    }

    public void ReportTileDestroyed(int tileId)
    {
        if (HasAuthority)
        {
            photonView.RPC(nameof(RpcDestroyTile), RpcTarget.AllBufferedViaServer, tileId);
        }
    }

    public void ReportKill(int killer, int victim)
    {
        if (HasAuthority)
        {
            photonView.RPC(nameof(RpcKill), RpcTarget.AllBufferedViaServer, killer, victim);
        }
    }

    public void ReportTimeUp()
    {
        if (HasAuthority)
        {
            photonView.RPC(nameof(RpcTimeUp), RpcTarget.AllBufferedViaServer);
        }
    }

    [PunRPC]
    private void RpcRequestPlacement(int player, int tileId, int mode, int targetTile, int targetEnd, int attachEnd,
        float bend, float tilt, float twist, Vector3 ground, Vector3 facing, int orientation, float yaw,
        Vector3 builder, PhotonMessageInfo info)
    {
        if (!HasAuthority || !EnsureMatchStarted())
        {
            return;
        }

        if (GetPlayerIndex(info.Sender) != player)
        {
            photonView.RPC(nameof(RpcRequestRejected), info.Sender, (int)DominoError.InvalidPlayer);
            return;
        }

        DominoPlacementRequest request = new DominoPlacementRequest
        {
            PlayerIndex = player,
            TileId = tileId,
            Mode = (DominoPlacementMode)mode,
            Target = new DominoEndRef(targetTile, (DominoEnd)targetEnd),
            AttachEnd = (DominoEnd)attachEnd,
            BendAngle = bend,
            TiltAngle = tilt,
            TwistAngle = twist,
            GroundPoint = ground,
            Facing = facing,
            StartOrientation = (DominoStartOrientation)orientation,
            StartYaw = yaw,
            BuilderPosition = builder
        };

        DominoPlacementResolution resolution = dominoManager.ResolvePlacement(request);
        if (!resolution.IsValid)
        {
            photonView.RPC(nameof(RpcRequestRejected), info.Sender, (int)resolution.Error);
            return;
        }

        photonView.RPC(nameof(RpcApplyPlacement), RpcTarget.AllBufferedViaServer,
            player, tileId, mode, targetTile, targetEnd, attachEnd, resolution.Pose.position, resolution.Pose.rotation);
    }

    [PunRPC]
    private void RpcRequestDraw(int player, PhotonMessageInfo info)
    {
        if (!HasAuthority || !EnsureMatchStarted())
        {
            return;
        }

        if (GetPlayerIndex(info.Sender) != player)
        {
            photonView.RPC(nameof(RpcRequestRejected), info.Sender, (int)DominoError.InvalidPlayer);
            return;
        }

        DominoError error = dominoManager.Match.ValidateDraw(player);
        if (error != DominoError.None)
        {
            photonView.RPC(nameof(RpcRequestRejected), info.Sender, (int)error);
            return;
        }

        photonView.RPC(nameof(RpcApplyDraw), RpcTarget.AllBufferedViaServer, player);
    }

    [PunRPC]
    private void RpcRequestRejected(int error)
    {
        ShowLocalStatus(((DominoError)error).ToMessage());
    }

    [PunRPC]
    private void RpcApplyPlacement(int player, int tileId, int mode, int targetTile, int targetEnd, int attachEnd,
        Vector3 position, Quaternion rotation)
    {
        if (!EnsureMatchStarted())
        {
            return;
        }

        DominoPlacementRequest request = new DominoPlacementRequest
        {
            PlayerIndex = player,
            TileId = tileId,
            Mode = (DominoPlacementMode)mode,
            Target = new DominoEndRef(targetTile, (DominoEnd)targetEnd),
            AttachEnd = (DominoEnd)attachEnd
        };

        DominoError error = dominoManager.ApplyAuthoritativePlacement(request, new Pose(position, rotation), out DominoTile tile);
        if (player == LocalPlayerIndex)
        {
            ShowLocalStatus(error == DominoError.None ? "Ficha " + tile.Data + " colocada." : error.ToMessage());
        }
    }

    [PunRPC]
    private void RpcApplyDraw(int player)
    {
        if (!EnsureMatchStarted())
        {
            return;
        }

        DominoError error = dominoManager.TryDraw(player, out DominoData drawn);
        if (player == LocalPlayerIndex)
        {
            ShowLocalStatus(error == DominoError.None ? "Robaste la ficha " + drawn + "." : error.ToMessage());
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

        if (gameMode != null)
        {
            gameMode.ReportKill(killer, victim);
        }

        bool eliminated = gameMode == null || gameMode.Scoreboard == null || gameMode.Scoreboard.IsEliminated(victim);
        if (eliminated && PlayerNetwork.TryGet(victim, out PlayerNetwork avatar))
        {
            avatar.HandleDeath();
        }
    }

    [PunRPC]
    private void RpcTimeUp()
    {
        if (EnsureMatchStarted() && gameMode != null)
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

        if (dominoManager == null)
        {
            Debug.LogError("GameNetworkManager: asigna el DominoManager en el Inspector.", this);
            return false;
        }

        matchStarted = true;
        object seedValue = null;
        PhotonNetwork.CurrentRoom?.CustomProperties.TryGetValue(LobbyMenu.SeedKey, out seedValue);
        if (!(seedValue is int seed))
        {
            seed = 17;
            foreach (char c in PhotonNetwork.CurrentRoom.Name)
            {
                seed = seed * 31 + c;
            }

            Debug.LogWarning("GameNetworkManager: la sala no tenía semilla; se usa una derivada del código.", this);
        }

        if (!dominoManager.StartMatch(seed))
        {
            return false;
        }

        if (gameMode != null)
        {
            int count = PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(LobbyMenu.OrderKey, out object orderValue) &&
                        orderValue is int[] order
                ? order.Length
                : PhotonNetwork.CurrentRoom.PlayerCount;
            gameMode.SetParticipants(count);
        }

        return true;
    }

    public static int GetPlayerIndex(Player player)
    {
        if (player == null || PhotonNetwork.CurrentRoom == null)
        {
            return -1;
        }

        if (PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(LobbyMenu.OrderKey, out object value) && value is int[] order)
        {
            return Array.IndexOf(order, player.ActorNumber);
        }

        int index = 0;
        foreach (Player other in PhotonNetwork.PlayerList)
        {
            if (other.ActorNumber < player.ActorNumber)
            {
                index++;
            }
        }

        return index;
    }

    private Pose GetSpawnPose(int index)
    {
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            Transform point = spawnPoints[Mathf.Clamp(index, 0, spawnPoints.Length - 1)];
            if (point != null)
            {
                return new Pose(point.position, point.rotation);
            }
        }

        return new Pose(transform.position + Vector3.right * (index * 3f), transform.rotation);
    }

    private void SpawnOffline()
    {
        GameObject prefab = Resources.Load<GameObject>(playerPrefabPath);
        if (prefab == null)
        {
            Debug.LogError("GameNetworkManager: no existe el prefab 'Resources/" + playerPrefabPath + "'.", this);
            return;
        }

        Pose spawn = GetSpawnPose(0);
        Instantiate(prefab, spawn.position, spawn.rotation);
    }

    private static void ShowLocalStatus(string message)
    {
        if (BuildingManager.Local != null)
        {
            BuildingManager.Local.ShowStatus(message);
        }
    }
}
