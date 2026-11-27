using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(PhotonView))]
public class PlayerNetwork : MonoBehaviourPun, IDominoAvatar, IPunObservable
{
    private static readonly Dictionary<int, PlayerNetwork> byIndex = new Dictionary<int, PlayerNetwork>();

    [Tooltip("Qué tan rápido siguen las copias remotas a la posición recibida.")]
    [SerializeField, Min(1f)] private float remoteLerpSpeed = 15f;
    [Tooltip("Si la distancia es mayor, se teletransporta (p. ej. al reaparecer).")]
    [SerializeField, Min(0.1f)] private float teleportDistance = 10f;

    private PlayerMovement movement;
    private PlayerHealth health;
    private BuildingManager building;
    private Vector3 networkPosition;
    private Quaternion networkRotation;
    private bool hasNetworkPose;

    public int PlayerIndex { get; private set; }

    public bool IsLocalAvatar => !PhotonNetwork.InRoom || photonView.IsMine;

    public static bool TryGet(int playerIndex, out PlayerNetwork avatar)
    {
        return byIndex.TryGetValue(playerIndex, out avatar) && avatar != null;
    }

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        health = GetComponent<PlayerHealth>();
        building = GetComponentInChildren<BuildingManager>(true);
        networkPosition = transform.position;
        networkRotation = transform.rotation;

        if (photonView.ObservedComponents == null)
        {
            photonView.ObservedComponents = new List<Component>();
        }

        if (!photonView.ObservedComponents.Contains(this))
        {
            photonView.ObservedComponents.Add(this);
        }

        object[] data = photonView.InstantiationData;
        PlayerIndex = data != null && data.Length > 0 && data[0] is int index ? index : 0;
        byIndex[PlayerIndex] = this;
        gameObject.name = (IsLocalAvatar ? "Player (local) J" : "Player J") + (PlayerIndex + 1);

        if (health != null)
        {
            health.SetPlayerIndex(PlayerIndex);
        }

        if (!IsLocalAvatar && movement != null)
        {
            movement.enabled = false;
            movement.EquipRemoteWeaponVisual();
        }
    }

    private void Start()
    {
        if (IsLocalAvatar && building != null && building.enabled && building.Manager != null)
        {
            building.SetLocalPlayerIndex(PlayerIndex);
        }
    }

    private void OnEnable()
    {
        if (movement != null)
        {
            movement.BulletFired += OnBulletFired;
        }

        if (health != null)
        {
            health.HealthChanged += OnHealthChanged;
            health.Eliminated += OnEliminated;
        }
    }

    private void OnDisable()
    {
        if (movement != null)
        {
            movement.BulletFired -= OnBulletFired;
        }

        if (health != null)
        {
            health.HealthChanged -= OnHealthChanged;
            health.Eliminated -= OnEliminated;
        }
    }

    private void OnDestroy()
    {
        if (TryGet(PlayerIndex, out PlayerNetwork current) && current == this)
        {
            byIndex.Remove(PlayerIndex);
        }
    }

    private void Update()
    {
        if (IsLocalAvatar || !hasNetworkPose)
        {
            return;
        }

        if (Vector3.Distance(transform.position, networkPosition) > teleportDistance)
        {
            transform.SetPositionAndRotation(networkPosition, networkRotation);
            return;
        }

        float t = 1f - Mathf.Exp(-remoteLerpSpeed * Time.deltaTime);
        transform.SetPositionAndRotation(
            Vector3.Lerp(transform.position, networkPosition, t),
            Quaternion.Slerp(transform.rotation, networkRotation, t));
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(transform.position);
            stream.SendNext(transform.rotation);
        }
        else
        {
            networkPosition = (Vector3)stream.ReceiveNext();
            networkRotation = (Quaternion)stream.ReceiveNext();
            hasNetworkPose = true;
        }
    }

    public void HandleDeath()
    {
        if (health != null)
        {
            health.Eliminate();
        }
    }

    private void OnEliminated(PlayerHealth eliminated)
    {
        if (!IsLocalAvatar)
        {
            return;
        }

        if (building != null)
        {
            building.enabled = false;
        }

        if (movement != null)
        {
            movement.EnterSpectatorMode();
        }
    }

    private void OnBulletFired(Vector3 position, Vector3 direction)
    {
        if (PhotonNetwork.InRoom && photonView.IsMine)
        {
            photonView.RPC(nameof(RpcBullet), RpcTarget.Others, position, direction);
        }
    }

    [PunRPC]
    private void RpcBullet(Vector3 position, Vector3 direction)
    {
        if (movement != null)
        {
            movement.SpawnNetworkBullet(position, direction);
        }
    }

    private void OnHealthChanged(PlayerHealth changed)
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient)
        {
            photonView.RPC(nameof(RpcHealth), RpcTarget.Others, changed.CurrentHealth);
        }
    }

    [PunRPC]
    private void RpcHealth(float value)
    {
        if (health != null && !PhotonNetwork.IsMasterClient)
        {
            health.SetHealth(value);
        }
    }
}
