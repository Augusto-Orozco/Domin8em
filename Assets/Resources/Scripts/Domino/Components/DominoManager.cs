using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-300)]
public class DominoManager : MonoBehaviour
{
    public static DominoManager Instance { get; private set; }

    [Header("Datos de fichas")]
    [SerializeField] private DominoSetData dominoSet;
    [SerializeField] private string resourcesFallbackPath = "Prefabs/Domino";

    [Header("Partida")]
    [SerializeField, Range(DominoMatch.MinPlayers, DominoMatch.MaxPlayers)] private int playerCount = 4;
    [SerializeField, Range(1, 28)] private int initialHandSize = 6;
    [SerializeField] private DominoDrawRule manualDrawRule = DominoDrawRule.Disabled;
    [SerializeField] private bool allowFreeStructures = false;

    [Header("Mula central")]
    [SerializeField] private bool spawnCenterDouble = true;
    [SerializeField] private Transform centerPoint;
    [SerializeField] private DominoStartOrientation centerOrientation = DominoStartOrientation.Vertical;
    [SerializeField] private bool centerIndestructible = true;

    [Header("Destrucción")]
    [SerializeField, Min(1f)] private float tileHealth = 100f;
    [SerializeField] private bool destroyedTilesToBag = true;

    [Header("Construcción")]
    [SerializeField, Min(0.5f)] private float maxBuildDistance = 8f;
    [SerializeField, Min(0.01f)] private float tileScale = 1f;
    [SerializeField] private LayerMask placementBlockingMask = Physics.DefaultRaycastLayers;
    [SerializeField, Range(0.5f, 1f)] private float overlapTolerance = 0.9f;
    [SerializeField] private bool forceKinematic = true;
    [SerializeField] private Transform structuresRoot;

    private readonly Dictionary<int, DominoGeometry> geometries = new Dictionary<int, DominoGeometry>();
    private readonly Dictionary<int, DominoTile> placedTiles = new Dictionary<int, DominoTile>();
    private readonly List<DominoEndRef> freedEnds = new List<DominoEndRef>();
    private readonly Collider[] overlapBuffer = new Collider[16];
    private List<DominoData> loadedSet;
    private bool isClearing;

    public DominoMatch Match { get; private set; }
    public bool IsReady => Match != null;
    public int PlayerCount => Match != null ? Match.PlayerCount : playerCount;
    public float MaxBuildDistance => maxBuildDistance;
    public bool AllowNewStructures => allowFreeStructures;
    public bool DrawEnabled => manualDrawRule != DominoDrawRule.Disabled;
    public bool BuildingLocked { get; private set; }

    public event Action MatchStarted;
    public event Action<int> InventoryChanged;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        isClearing = true;
        foreach (DominoTile tile in placedTiles.Values)
        {
            if (tile != null)
            {
                tile.Unbind();
            }
        }
    }

    public bool StartMatch(int seed)
    {
        if (!EnsureSetLoaded())
        {
            return false;
        }

        ClearPlacedTiles();
        BuildingLocked = false;
        DominoMatchSettings settings = new DominoMatchSettings(
            playerCount, initialHandSize, seed, manualDrawRule, allowFreeStructures, spawnCenterDouble);
        if (!DominoMatch.TryCreate(loadedSet, settings, out DominoMatch match, out string error))
        {
            Debug.LogError("DominoManager: " + error, this);
            Match = null;
            return false;
        }

        Match = match;
        Match.InventoryChanged += player => InventoryChanged?.Invoke(player);

        if (Match.CenterTileId >= 0 && !SpawnCenterTile())
        {
            Match = null;
            return false;
        }

        Debug.Log(string.Format("Dominó: partida iniciada (semilla {0}). {1} jugadores × {2} fichas, bolsa: {3}.",
            seed, playerCount, initialHandSize, Match.ReserveCount), this);

        MatchStarted?.Invoke();
        return true;
    }

    public DominoInventory GetInventory(int player)
    {
        return Match != null && Match.IsValidPlayer(player) ? Match.GetInventory(player) : null;
    }

    public bool TryGetGeometry(int tileId, out DominoGeometry geometry)
    {
        return geometries.TryGetValue(tileId, out geometry);
    }

    public bool TryGetPlacedTile(int tileId, out DominoTile tile)
    {
        return placedTiles.TryGetValue(tileId, out tile) && tile != null;
    }

    public void GetAvailableEnds(List<DominoEndRef> results)
    {
        results.Clear();
        Match?.GetAvailableEnds(results);
    }

    public void SetBuildingLocked(bool locked)
    {
        BuildingLocked = locked;
    }

    public int RefillHand(int player, int targetHandSize)
    {
        return Match == null ? 0 : Match.RefillFromBag(player, targetHandSize);
    }

    public DominoError TryDraw(int player, out DominoData drawnTile)
    {
        drawnTile = null;
        return Match == null ? DominoError.MatchNotReady : Match.TryDraw(player, out drawnTile);
    }

    public DominoPlacementResolution ResolvePlacement(DominoPlacementRequest request)
    {
        DominoPlacementResolution resolution = new DominoPlacementResolution { Error = DominoError.MatchNotReady };
        if (Match == null)
        {
            return resolution;
        }

        if (BuildingLocked)
        {
            resolution.Error = DominoError.MatchOver;
            return resolution;
        }

        if (!Match.TryGetTile(request.TileId, out DominoData data) || !geometries.TryGetValue(request.TileId, out DominoGeometry geometry))
        {
            resolution.Error = DominoError.UnknownTile;
            return resolution;
        }

        resolution.Scale = GetTileScale(data);
        Vector3 anchorPoint;

        if (request.Mode == DominoPlacementMode.Connect)
        {
            resolution.Error = Match.ValidateConnection(request.PlayerIndex, request.TileId, request.AttachEnd, request.Target);
            if (!TryGetPlacedTile(request.Target.TileId, out DominoTile targetTile))
            {
                resolution.Error = DominoError.TargetNotFound;
                return resolution;
            }

            anchorPoint = targetTile.GetEndWorldPosition(request.Target.End);
            resolution.Pose = DominoPlacementSolver.SolveConnected(
                anchorPoint,
                targetTile.GetEndWorldOutward(request.Target.End),
                targetTile.WorldFaceNormal,
                geometry,
                request.AttachEnd,
                resolution.Scale,
                request.BendAngle,
                request.TiltAngle,
                request.TwistAngle);
        }
        else
        {
            resolution.Error = Match.ValidateNewStructure(request.PlayerIndex, request.TileId);
            anchorPoint = request.GroundPoint;
            resolution.Pose = DominoPlacementSolver.SolveStart(
                request.GroundPoint,
                request.Facing,
                geometry,
                resolution.Scale,
                request.StartOrientation,
                request.StartYaw);
        }

        resolution.HasPose = true;
        if (resolution.Error != DominoError.None)
        {
            return resolution;
        }

        if (Vector3.Distance(request.BuilderPosition, anchorPoint) > maxBuildDistance)
        {
            resolution.Error = DominoError.OutOfRange;
            return resolution;
        }

        if (IsBlocked(resolution.Pose, geometry, resolution.Scale))
        {
            resolution.Error = DominoError.Blocked;
        }

        return resolution;
    }

    public DominoError ApplyAuthoritativePlacement(DominoPlacementRequest request, Pose pose, out DominoTile placedTile)
    {
        placedTile = null;
        if (Match == null)
        {
            return DominoError.MatchNotReady;
        }

        if (!Match.TryGetTile(request.TileId, out DominoData data) || !geometries.ContainsKey(request.TileId))
        {
            return DominoError.UnknownTile;
        }

        return CommitPlacement(request, pose, GetTileScale(data), out placedTile);
    }

    private DominoError CommitPlacement(DominoPlacementRequest request, Pose pose, Vector3 scale, out DominoTile placedTile)
    {
        placedTile = null;
        Match.TryGetTile(request.TileId, out DominoData data);
        DominoGeometry geometry = geometries[request.TileId];

        if (!TryInstantiateTile(data, geometry, pose, scale, request.PlayerIndex, out DominoTile tile))
        {
            return DominoError.PrefabInvalid;
        }

        DominoError commitError = request.Mode == DominoPlacementMode.Connect
            ? Match.CommitConnection(request.PlayerIndex, request.TileId, request.AttachEnd, request.Target)
            : Match.CommitNewStructure(request.PlayerIndex, request.TileId, out _);
        if (commitError != DominoError.None)
        {
            tile.Unbind();
            Destroy(tile.gameObject);
            return commitError;
        }

        RegisterTile(tile, false);
        if (request.Mode == DominoPlacementMode.Connect && TryGetPlacedTile(request.Target.TileId, out DominoTile target))
        {
            target.RefreshPointStates();
        }

        placedTile = tile;
        return DominoError.None;
    }

    public bool DestroyPlacedTile(int tileId)
    {
        if (!TryGetPlacedTile(tileId, out DominoTile tile))
        {
            return false;
        }

        HandleTileDestroyed(tile);
        tile.Unbind();
        Destroy(tile.gameObject);
        return true;
    }

    internal void HandleTileDestroyed(DominoTile tile)
    {
        if (isClearing || Match == null)
        {
            return;
        }

        int tileId = tile.TileId;
        placedTiles.Remove(tileId);
        freedEnds.Clear();
        if (Match.RemovePlacedTile(tileId, destroyedTilesToBag, freedEnds))
        {
            foreach (DominoEndRef end in freedEnds)
            {
                if (TryGetPlacedTile(end.TileId, out DominoTile neighbor))
                {
                    neighbor.RefreshPointStates();
                }
            }
        }
    }

    private bool EnsureSetLoaded()
    {
        if (loadedSet != null)
        {
            return true;
        }

        List<DominoData> set;
        string error;
        bool loaded = dominoSet != null
            ? DominoSetGenerator.TryCreate(dominoSet.Tiles, true, out set, out error)
            : DominoSetGenerator.TryCreateFromResources(resourcesFallbackPath, out set, out error);
        if (!loaded)
        {
            Debug.LogError("DominoManager: " + error, this);
            return false;
        }

        for (int i = 0; i < set.Count; i++)
        {
            DominoData original = set[i];
            if (DominoGeometry.TryReadPointValues(original.Prefab, out int pointLeft, out int pointRight) &&
                DominoValidator.IsValidPip(pointLeft) && DominoValidator.IsValidPip(pointRight) &&
                pointLeft == original.RightValue && pointRight == original.LeftValue && !original.IsDouble)
            {
                set[i] = new DominoData(original.Id, pointLeft, pointRight, original.Prefab);
            }
        }

        List<string> errors = new List<string>();
        List<string> warnings = new List<string>();
        geometries.Clear();
        foreach (DominoData data in set)
        {
            if (DominoGeometry.TryCreateFromPrefab(data.Prefab, data, out DominoGeometry geometry, out string geometryError))
            {
                geometries.Add(data.Id, geometry);
                if (!string.IsNullOrEmpty(geometry.Warning))
                {
                    warnings.Add(data.Prefab.name);
                }
            }
            else
            {
                errors.Add(geometryError);
            }
        }

        if (errors.Count > 0)
        {
            geometries.Clear();
            Debug.LogError("DominoManager: prefabs de dominó mal configurados:\n- " + string.Join("\n- ", errors) +
                           "\nTools > Domin8em > Dominó > Validar prefabs para ver el detalle.", this);
            return false;
        }

        if (warnings.Count > 0)
        {
            Debug.LogWarning("DominoManager: en estos prefabs los puntos de conexión no están en el eje largo: " +
                             string.Join(", ", warnings) +
                             ".Tools > Domin8em > Dominó > Colocar puntos de conexión en el eje largo.", this);
        }

        loadedSet = set;
        return true;
    }

    private bool TryInstantiateTile(DominoData data, DominoGeometry geometry, Pose pose, Vector3 scale, int owner, out DominoTile tile)
    {
        GameObject instance = Instantiate(data.Prefab, pose.position, pose.rotation);
        instance.transform.localScale = scale;
        instance.name = "Domino_" + data.Key;

        tile = GetOrAdd<DominoTile>(instance);

        if (!tile.Initialize(this, data, geometry, owner, out string error))
        {
            Debug.LogError("DominoManager: " + error, data.Prefab);
            Destroy(instance);
            tile = null;
            return false;
        }

        if (forceKinematic)
        {
            foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>())
            {
                body.isKinematic = true;
            }
        }

        return true;
    }

    private void RegisterTile(DominoTile tile, bool indestructible)
    {
        if (structuresRoot != null)
        {
            tile.transform.SetParent(structuresRoot, true);
        }

        GetOrAdd<DominoTileHealth>(tile.gameObject).Configure(tileHealth, indestructible);
        placedTiles[tile.TileId] = tile;
        tile.MarkRegistered();

        Physics.SyncTransforms();
    }

    private bool SpawnCenterTile()
    {
        Match.TryGetTile(Match.CenterTileId, out DominoData data);
        DominoGeometry geometry = geometries[data.Id];
        Transform anchor = centerPoint != null ? centerPoint : transform;
        Vector3 scale = GetTileScale(data);
        Pose pose = DominoPlacementSolver.SolveStart(anchor.position, anchor.forward, geometry, scale, centerOrientation, 0f);

        if (!TryInstantiateTile(data, geometry, pose, scale, -1, out DominoTile tile))
        {
            return false;
        }

        RegisterTile(tile, centerIndestructible);
        return true;
    }

    private static T GetOrAdd<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }

    private Vector3 GetTileScale(DominoData data)
    {
        return data.Prefab.transform.localScale * tileScale;
    }

    private bool IsBlocked(Pose pose, DominoGeometry geometry, Vector3 scale)
    {
        DominoPlacementSolver.GetWorldBox(pose, geometry, scale, out Vector3 center, out Vector3 halfExtents);
        return Physics.OverlapBoxNonAlloc(center, halfExtents * overlapTolerance, overlapBuffer, pose.rotation,
            placementBlockingMask, QueryTriggerInteraction.Ignore) > 0;
    }

    private void ClearPlacedTiles()
    {
        isClearing = true;
        foreach (DominoTile tile in placedTiles.Values)
        {
            if (tile != null)
            {
                tile.Unbind();
                Destroy(tile.gameObject);
            }
        }

        placedTiles.Clear();
        isClearing = false;
    }
}
