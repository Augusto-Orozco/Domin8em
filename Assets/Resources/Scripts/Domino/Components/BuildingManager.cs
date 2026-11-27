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

    public int LocalPlayerIndex => localPlayerIndex;
    public int SelectedTileId => selectedTileId;
    public bool HasSelection => selectedTileId >= 0;
    public bool IsPreviewValid => hasRequest && currentResolution.IsValid;
    public string StatusMessage { get; private set; } = string.Empty;
    public DominoManager Manager => dominoManager;

    public static BuildingManager Local { get; private set; }

    public static event Action<BuildingManager> LocalReady;

    public event Action<int> SelectionChanged;
    public event Action<int> LocalPlayerChanged;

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
            if (dominoManager == null)
            {
                Debug.LogError("BuildingManager: asigna un DominoManager en el Inspector.", this);
                enabled = false;
                return;
            }

            Debug.LogWarning("BuildingManager: DominoManager no estaba asignado; se encontró uno en la escena.", this);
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
            dominoManager.MatchStarted += OnMatchStarted;
        }

        Local = this;
        LocalReady?.Invoke(this);
    }

    private void OnDisable()
    {
        if (dominoManager != null)
        {
            dominoManager.InventoryChanged -= OnInventoryChanged;
            dominoManager.MatchStarted -= OnMatchStarted;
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

        HandleInput();
        UpdatePreview();

        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            ConfirmPlacement();
        }
    }

    public DominoInventory GetLocalInventory()
    {
        return dominoManager != null ? dominoManager.GetInventory(localPlayerIndex) : null;
    }

    public bool SelectTile(int tileId)
    {
        DominoInventory inventory = GetLocalInventory();
        if (inventory == null || !inventory.Contains(tileId))
        {
            StatusMessage = "Esa ficha no está en tu inventario.";
            return false;
        }

        if (selectedTileId != tileId)
        {
            selectedTileId = tileId;
            ResetRotation();
            SelectionChanged?.Invoke(selectedTileId);
        }

        return true;
    }

    public void Deselect()
    {
        if (selectedTileId < 0)
        {
            return;
        }

        selectedTileId = -1;
        HidePreview();
        SelectionChanged?.Invoke(-1);
    }

    public void ToggleSlot(int slotIndex)
    {
        DominoInventory inventory = GetLocalInventory();
        if (inventory == null || slotIndex < 0 || slotIndex >= inventory.Count)
        {
            return;
        }

        int tileId = inventory.Tiles[slotIndex].Id;
        if (tileId == selectedTileId)
        {
            Deselect();
        }
        else
        {
            SelectTile(tileId);
        }
    }

    public void CycleSelection(int direction)
    {
        DominoInventory inventory = GetLocalInventory();
        if (inventory == null || inventory.Count == 0)
        {
            return;
        }

        int current = selectedTileId >= 0 ? inventory.IndexOf(selectedTileId) : (direction > 0 ? -1 : 0);
        int next = ((current + direction) % inventory.Count + inventory.Count) % inventory.Count;
        SelectTile(inventory.Tiles[next].Id);
    }

    public void SetLocalPlayerIndex(int playerIndex)
    {
        int clamped = Mathf.Clamp(playerIndex, 0, Mathf.Max(0, dominoManager.PlayerCount - 1));
        if (clamped == localPlayerIndex)
        {
            return;
        }

        Deselect();
        localPlayerIndex = clamped;
        LocalPlayerChanged?.Invoke(localPlayerIndex);
    }

    public void ShowStatus(string message)
    {
        StatusMessage = message;
    }

    public DominoError TryDraw()
    {
        if (DominoNetwork.IsOnline)
        {
            DominoNetwork.Bridge.RequestDraw(localPlayerIndex);
            StatusMessage = "Robando ficha...";
            return DominoError.None;
        }

        DominoError error = dominoManager.TryDraw(localPlayerIndex, out DominoData drawn);
        StatusMessage = error == DominoError.None ? "Robaste la ficha " + drawn + "." : error.ToMessage();
        return error;
    }

    private void HandleInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            for (int i = 0; i < SlotKeys.Length; i++)
            {
                if (keyboard[SlotKeys[i]].wasPressedThisFrame)
                {
                    ToggleSlot(i);
                    break;
                }
            }

            if (keyboard[deselectKey].wasPressedThisFrame)
            {
                Deselect();
            }

            if (dominoManager.DrawEnabled && keyboard[drawKey].wasPressedThisFrame)
            {
                TryDraw();
            }

            if (HasSelection)
            {
                float rotate = ((keyboard[rotateRightKey].isPressed ? 1f : 0f) -
                                (keyboard[rotateLeftKey].isPressed ? 1f : 0f)) * Time.deltaTime;
                bool toggle = keyboard[toggleKey].wasPressedThisFrame;
                bool connecting = hasRequest && currentRequest.Mode == DominoPlacementMode.Connect;

                if (keyboard[resetRotationKey].wasPressedThisFrame)
                {
                    ResetRotation();
                }

                if (connecting)
                {
                    float limit = DominoPlacementSolver.MaxBendAngle;
                    float tilt = ((keyboard[tiltUpKey].isPressed ? 1f : 0f) -
                                  (keyboard[tiltDownKey].isPressed ? 1f : 0f)) * Time.deltaTime;
                    bendAngle = Mathf.Clamp(bendAngle + rotate * bendSpeed, -limit, limit);
                    tiltAngle = Mathf.Clamp(tiltAngle + tilt * tiltSpeed, -limit, limit);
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
        }

        Mouse mouse = Mouse.current;
        if (useScrollWheel && mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                CycleSelection(scroll > 0f ? -1 : 1);
            }
        }
    }

    private void UpdatePreview()
    {
        hasRequest = false;
        if (!HasSelection)
        {
            HidePreview();
            StatusMessage = string.Empty;
            return;
        }

        DominoInventory inventory = GetLocalInventory();
        if (inventory == null || !inventory.TryGet(selectedTileId, out DominoData selected))
        {
            Deselect();
            return;
        }

        Camera cameraToUse = GetCamera();
        if (cameraToUse == null)
        {
            HidePreview();
            StatusMessage = "No hay cámara: asigna Build Camera o etiqueta una cámara como MainCamera.";
            return;
        }

        Ray ray = cameraToUse.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!TryBuildRequest(ray, selected, out currentRequest, out string status))
        {
            HidePreview();
            StatusMessage = status;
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

        StatusMessage = currentResolution.IsValid ? status : currentResolution.Error.ToMessage();
    }

    private bool TryBuildRequest(Ray ray, DominoData selected, out DominoPlacementRequest request, out string status)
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
            bool matches = DominoValidator.TryGetMatchingEnd(selected, targetValue, DominoEnd.Left, out DominoEnd attachEnd);
            request = DominoPlacementRequest.Connect(
                localPlayerIndex, selected.Id, target, attachEnd, bendAngle, tiltAngle, twistAngle, ray.origin);
            status = matches
                ? string.Format(
                    "Conectar {0} al {1}. Doblar {2:0}° (Q/E) · Inclinar {3:0}° (Z/C) · Girar {4:0}° (T) · V enderezar · Clic derecho colocar.",
                    selected, targetValue, bendAngle, tiltAngle, twistAngle)
                : string.Format("La ficha {0} no tiene el valor {1}.", selected, targetValue);
            return true;
        }

        if (hitTile != null)
        {
            status = "Esa ficha no tiene extremos libres.";
            return false;
        }

        if (!dominoManager.AllowNewStructures)
        {
            status = "Apunta a un extremo libre de una estructura para conectar tu ficha.";
            return false;
        }

        if (hasHit && hit.normal.y >= minGroundNormalY)
        {
            Vector3 facing = -ray.direction;
            request = DominoPlacementRequest.NewStructure(localPlayerIndex, selected.Id, hit.point, facing, startOrientation, startYaw, ray.origin);
            status = string.Format("Nueva estructura con {0} ({1}). Clic derecho para colocar (Q/E girar, T orientación).",
                selected, startOrientation == DominoStartOrientation.Vertical ? "vertical" : "horizontal");
            return true;
        }

        status = hasHit
            ? "Superficie demasiado inclinada para apoyar una ficha."
            : "Apunta a un extremo libre o al suelo dentro del alcance.";
        return false;
    }

    private bool TryFindTargetEnd(Ray ray, Vector3 hitPoint, DominoTile hitTile, float maxDistance, out DominoEndRef best, out int bestValue)
    {
        best = default;
        bestValue = -1;
        float bestScore = float.MaxValue;
        dominoManager.GetAvailableEnds(endBuffer);

        foreach (DominoEndRef end in endBuffer)
        {
            if (!dominoManager.TryGetPlacedTile(end.TileId, out DominoTile tile))
            {
                continue;
            }

            Vector3 point = tile.GetEndWorldPosition(end.End);
            Vector3 toPoint = point - ray.origin;
            if (toPoint.magnitude > maxDistance)
            {
                continue;
            }

            float score;
            if (hitTile != null)
            {
                if (end.TileId != hitTile.TileId)
                {
                    continue;
                }

                score = Vector3.Distance(point, hitPoint);
            }
            else
            {
                float along = Vector3.Dot(toPoint, ray.direction);
                if (along < 0f)
                {
                    continue;
                }

                score = Vector3.Distance(point, ray.origin + ray.direction * along);
                if (score > connectionAimRadius)
                {
                    continue;
                }
            }

            if (score < bestScore && dominoManager.Match.TryGetEndValue(end, out int value))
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
        int count = Physics.RaycastNonAlloc(ray, hitBuffer, maxDistance, aimMask, QueryTriggerInteraction.Ignore);
        float closestDistance = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hitBuffer[i];
            if (builderRoot != null && hit.collider.transform.IsChildOf(builderRoot))
            {
                continue;
            }

            if (hit.distance < closestDistance)
            {
                closestDistance = hit.distance;
                closest = hit;
                found = true;
            }
        }

        return found;
    }

    private void ConfirmPlacement()
    {
        if (!HasSelection || !hasRequest)
        {
            return;
        }

        int tileId = selectedTileId;
        if (DominoNetwork.IsOnline)
        {
            if (!currentResolution.IsValid)
            {
                StatusMessage = currentResolution.Error.ToMessage();
                return;
            }

            DominoNetwork.Bridge.RequestPlacement(currentRequest);
            placementPreview.Release(tileId);
            Deselect();
            StatusMessage = "Colocando ficha...";
            return;
        }

        DominoError error = dominoManager.SubmitPlacement(currentRequest, out DominoTile placed);
        if (error != DominoError.None)
        {
            StatusMessage = error.ToMessage();
            return;
        }

        placementPreview.Release(tileId);
        Deselect();
        StatusMessage = "Ficha " + placed.Data + " colocada.";
    }

    private void ResetRotation()
    {
        bendAngle = 0f;
        tiltAngle = 0f;
        twistAngle = 0f;
    }

    private Camera GetCamera()
    {
        if (buildCamera == null || !buildCamera.isActiveAndEnabled)
        {
            buildCamera = Camera.main;
        }

        return buildCamera;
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
        if (player != localPlayerIndex || selectedTileId < 0)
        {
            return;
        }

        DominoInventory inventory = GetLocalInventory();
        if (inventory == null || !inventory.Contains(selectedTileId))
        {
            Deselect();
        }
    }

    private void OnMatchStarted()
    {
        localPlayerIndex = Mathf.Clamp(localPlayerIndex, 0, dominoManager.PlayerCount - 1);
        Deselect();
        LocalPlayerChanged?.Invoke(localPlayerIndex);
    }
}
