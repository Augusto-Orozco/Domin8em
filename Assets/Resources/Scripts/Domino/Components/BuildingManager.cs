using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class BuildingManager : MonoBehaviour
{
    private static readonly Key[] SlotKeys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
        Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9
    };

    [Header("Referencias")]
    [SerializeField] private DominoManager dominoManager;
    [Tooltip("Si está vacío se busca/agrega en este mismo GameObject.")]
    [SerializeField] private PlacementPreview placementPreview;
    [Tooltip("Cámara desde la que se apunta. Si está vacía se usa Camera.main.")]
    [SerializeField] private Camera buildCamera;
    [Tooltip("Raíz del jugador: sus colliders se ignoran al apuntar. Si está vacía se usa la raíz de este objeto.")]
    [SerializeField] private Transform builderRoot;

    [Header("Jugador local")]
    [SerializeField, Range(0, DominoMatch.MaxPlayers - 1)] private int localPlayerIndex;

    [Header("Apuntado")]
    [Tooltip("Distancia máxima entre el rayo de la mira y un extremo libre para considerarlo apuntado.")]
    [SerializeField, Min(0.1f)] private float connectionAimRadius = 1.5f;
    [SerializeField] private LayerMask aimMask = Physics.DefaultRaycastLayers;
    [Tooltip("Inclinación máxima del suelo para iniciar una estructura (1 = totalmente plano).")]
    [SerializeField, Range(0f, 1f)] private float minGroundNormalY = 0.7f;
    [Tooltip("Grados por segundo al girar una estructura nueva sobre el suelo mientras se mantiene Q/E.")]
    [SerializeField, Min(1f)] private float startYawSpeed = 90f;

    [Header("Rotación al conectar (mantener presionado)")]
    [Tooltip("Grados por segundo al doblar la ficha dentro del plano de la cara (mantener Q/E).")]
    [SerializeField, Range(5f, 360f)] private float bendSpeed = 60f;
    [Tooltip("Grados por segundo al inclinar la ficha fuera del plano (mantener Z/C).")]
    [SerializeField, Range(5f, 360f)] private float tiltSpeed = 60f;
    [Tooltip("Grados por pulsación al girar la ficha sobre su propio eje (T).")]
    [SerializeField, Range(1f, 180f)] private float twistStep = 90f;

    [Header("Controles")]
    [SerializeField] private Key deselectKey = Key.X;
    [SerializeField] private Key rotateLeftKey = Key.Q;
    [SerializeField] private Key rotateRightKey = Key.E;
    [SerializeField] private Key toggleKey = Key.T;
    [SerializeField] private Key tiltUpKey = Key.C;
    [SerializeField] private Key tiltDownKey = Key.Z;
    [SerializeField] private Key resetRotationKey = Key.V;
    [SerializeField] private Key drawKey = Key.R;
    [SerializeField] private bool useScrollWheel = true;

    private readonly RaycastHit[] hitBuffer = new RaycastHit[16];
    private readonly List<DominoEndRef> endBuffer = new List<DominoEndRef>();

    private int selectedTileId = -1;
    private float bendAngle;
    private float tiltAngle;
    private float twistAngle;
    private DominoStartOrientation startOrientation = DominoStartOrientation.Horizontal;
    private float startYaw;
    private bool hasRequest;
    private DominoPlacementRequest currentRequest;
    private DominoPlacementResolution currentResolution;

    public int SelectedTileId => selectedTileId;
    public bool HasSelection => selectedTileId >= 0;
    public DominoManager Manager => dominoManager;

    public static BuildingManager Local { get; private set; }

    public static event Action<BuildingManager> LocalReady;

    public event Action<int> SelectionChanged;

    private void Awake()
    {
        if (DominoNetwork.IsRemoteAvatar(this))
        {
            enabled = false;
            return;
        }

        if (dominoManager == null)
        {
            dominoManager = FindAnyObjectByType<DominoManager>();
        }

        if (dominoManager == null)
        {
            Debug.LogError("BuildingManager: no hay un DominoManager en la escena.", this);
            enabled = false;
            return;
        }

        if (placementPreview == null && !TryGetComponent(out placementPreview))
        {
            placementPreview = gameObject.AddComponent<PlacementPreview>();
        }

        if (builderRoot == null)
        {
            builderRoot = transform.root;
        }
    }

    private void OnEnable()
    {
        if (dominoManager != null)
        {
            dominoManager.InventoryChanged += OnInventoryChanged;
            dominoManager.MatchStarted += Deselect;
        }

        Local = this;
        LocalReady?.Invoke(this);
    }

    private void OnDisable()
    {
        if (dominoManager != null)
        {
            dominoManager.InventoryChanged -= OnInventoryChanged;
            dominoManager.MatchStarted -= Deselect;
        }

        if (Local == this)
        {
            Local = null;
        }

        HidePreview();
    }

    private void Update()
    {
        if (!dominoManager.IsReady)
        {
            HidePreview();
            return;
        }

        bool hasControl = Cursor.lockState == CursorLockMode.Locked;
        if (hasControl)
        {
            HandleInput();
        }

        UpdatePreview();

        if (hasControl && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            ConfirmPlacement();
        }
    }

    public DominoInventory GetLocalInventory()
    {
        return dominoManager != null ? dominoManager.GetInventory(localPlayerIndex) : null;
    }

    private void SetSelection(int tileId)
    {
        if (tileId == selectedTileId)
        {
            return;
        }

        selectedTileId = tileId;
        ResetRotation();
        if (tileId < 0)
        {
            HidePreview();
        }

        SelectionChanged?.Invoke(tileId);
    }

    public void Deselect() => SetSelection(-1);

    public void SetLocalPlayerIndex(int playerIndex)
    {
        Deselect();
        localPlayerIndex = Mathf.Clamp(playerIndex, 0, Mathf.Max(0, dominoManager.PlayerCount - 1));
        SelectionChanged?.Invoke(selectedTileId);
    }

    private void HandleInput()
    {
        DominoInventory inventory = GetLocalInventory();
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            int slot = Array.FindIndex(SlotKeys, key => keyboard[key].wasPressedThisFrame);
            if (slot >= 0 && inventory != null && slot < inventory.Count)
            {
                int tileId = inventory.Tiles[slot].Id;
                SetSelection(tileId == selectedTileId ? -1 : tileId);
            }

            if (keyboard[deselectKey].wasPressedThisFrame)
            {
                Deselect();
            }

            if (dominoManager.DrawEnabled && keyboard[drawKey].wasPressedThisFrame)
            {
                DominoNetwork.Bridge.RequestDraw(localPlayerIndex);
            }

            if (HasSelection)
            {
                HandleRotation(keyboard);
            }
        }

        Mouse mouse = Mouse.current;
        if (useScrollWheel && mouse != null && inventory != null && inventory.Count > 0)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                int direction = scroll > 0f ? -1 : 1;
                int current = HasSelection ? inventory.IndexOf(selectedTileId) : (direction > 0 ? -1 : 0);
                SetSelection(inventory.Tiles[(int)Mathf.Repeat(current + direction, inventory.Count)].Id);
            }
        }
    }

    private static float Axis(Keyboard keyboard, Key negative, Key positive)
    {
        return ((keyboard[positive].isPressed ? 1f : 0f) - (keyboard[negative].isPressed ? 1f : 0f)) * Time.deltaTime;
    }

    private void HandleRotation(Keyboard keyboard)
    {
        float rotate = Axis(keyboard, rotateLeftKey, rotateRightKey);
        bool toggle = keyboard[toggleKey].wasPressedThisFrame;

        if (keyboard[resetRotationKey].wasPressedThisFrame)
        {
            ResetRotation();
        }

        if (hasRequest && currentRequest.Mode == DominoPlacementMode.Connect)
        {
            float limit = DominoPlacementSolver.MaxBendAngle;
            bendAngle = Mathf.Clamp(bendAngle + rotate * bendSpeed, -limit, limit);
            tiltAngle = Mathf.Clamp(tiltAngle + Axis(keyboard, tiltDownKey, tiltUpKey) * tiltSpeed, -limit, limit);
            if (toggle)
            {
                twistAngle = Mathf.Repeat(twistAngle + twistStep, 360f);
            }
        }
        else
        {
            startYaw = Mathf.Repeat(startYaw + rotate * startYawSpeed, 360f);
            if (toggle)
            {
                startOrientation = startOrientation == DominoStartOrientation.Vertical
                    ? DominoStartOrientation.Horizontal
                    : DominoStartOrientation.Vertical;
            }
        }
    }

    private void UpdatePreview()
    {
        hasRequest = false;
        if (!HasSelection)
        {
            HidePreview();
            return;
        }

        DominoInventory inventory = GetLocalInventory();
        if (inventory == null || !inventory.TryGet(selectedTileId, out DominoData selected))
        {
            Deselect();
            return;
        }

        if (buildCamera == null || !buildCamera.isActiveAndEnabled)
        {
            buildCamera = Camera.main;
        }

        if (buildCamera == null || !TryBuildRequest(buildCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)), selected, out currentRequest))
        {
            HidePreview();
            return;
        }

        hasRequest = true;
        currentResolution = dominoManager.ResolvePlacement(currentRequest);
        if (currentResolution.HasPose)
        {
            placementPreview.Show(selected, currentResolution.Pose, currentResolution.Scale, currentResolution.IsValid);
        }
        else
        {
            placementPreview.Hide();
        }
    }

    private bool TryBuildRequest(Ray ray, DominoData selected, out DominoPlacementRequest request)
    {
        request = default;
        float maxDistance = dominoManager.MaxBuildDistance;
        bool hasHit = TryRaycast(ray, maxDistance, out RaycastHit hit);
        DominoTile hitTile = hasHit ? hit.collider.GetComponentInParent<DominoTile>() : null;
        if (hitTile != null && !hitTile.IsRegistered)
        {
            hitTile = null;
        }

        if (TryFindTargetEnd(ray, hasHit ? hit.point : Vector3.zero, hitTile, maxDistance, out DominoEndRef target, out int targetValue))
        {
            DominoValidator.TryGetMatchingEnd(selected, targetValue, DominoEnd.Left, out DominoEnd attachEnd);
            request = DominoPlacementRequest.Connect(
                localPlayerIndex, selected.Id, target, attachEnd, bendAngle, tiltAngle, twistAngle, ray.origin);
            return true;
        }

        if (hitTile != null || !dominoManager.AllowNewStructures || !hasHit || hit.normal.y < minGroundNormalY)
        {
            return false;
        }

        request = DominoPlacementRequest.NewStructure(localPlayerIndex, selected.Id, hit.point, -ray.direction, startOrientation, startYaw, ray.origin);
        return true;
    }

    private bool TryFindTargetEnd(Ray ray, Vector3 hitPoint, DominoTile hitTile, float maxDistance, out DominoEndRef best, out int bestValue)
    {
        best = default;
        bestValue = -1;
        float bestScore = float.MaxValue;
        dominoManager.GetAvailableEnds(endBuffer);

        foreach (DominoEndRef end in endBuffer)
        {
            if (!dominoManager.TryGetPlacedTile(end.TileId, out DominoTile tile) || (hitTile != null && end.TileId != hitTile.TileId))
            {
                continue;
            }

            Vector3 point = tile.GetEndWorldPosition(end.End);
            Vector3 toPoint = point - ray.origin;
            float along = Vector3.Dot(toPoint, ray.direction);
            if (toPoint.magnitude > maxDistance || (hitTile == null && along < 0f))
            {
                continue;
            }

            float score = hitTile != null
                ? Vector3.Distance(point, hitPoint)
                : Vector3.Distance(point, ray.origin + ray.direction * along);
            if ((hitTile != null || score <= connectionAimRadius) && score < bestScore &&
                dominoManager.Match.TryGetEndValue(end, out int value))
            {
                bestScore = score;
                best = end;
                bestValue = value;
            }
        }

        return bestValue >= 0;
    }

    private bool TryRaycast(Ray ray, float maxDistance, out RaycastHit closest)
    {
        closest = default;
        bool found = false;
        int count = Physics.RaycastNonAlloc(ray, hitBuffer, maxDistance, aimMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hitBuffer[i];
            if ((builderRoot == null || !hit.collider.transform.IsChildOf(builderRoot)) && (!found || hit.distance < closest.distance))
            {
                closest = hit;
                found = true;
            }
        }

        return found;
    }

    private void ConfirmPlacement()
    {
        if (!HasSelection || !hasRequest || !currentResolution.IsValid)
        {
            return;
        }

        DominoNetwork.Bridge.RequestPlacement(currentRequest);
        placementPreview.Release(selectedTileId);
        Deselect();
    }

    private void ResetRotation()
    {
        bendAngle = 0f;
        tiltAngle = 0f;
        twistAngle = 0f;
    }

    private void HidePreview()
    {
        hasRequest = false;
        if (placementPreview != null)
        {
            placementPreview.Hide();
        }
    }

    private void OnInventoryChanged(int player)
    {
        if (player == localPlayerIndex && HasSelection)
        {
            DominoInventory inventory = GetLocalInventory();
            if (inventory == null || !inventory.Contains(selectedTileId))
            {
                Deselect();
            }
        }
    }
}
