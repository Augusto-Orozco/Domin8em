using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[DisallowMultipleComponent]
public class DominoManager : MonoBehaviour
{
    [Header("Datos de fichas")]
    [Tooltip("Opcional. Si está vacío se cargan los prefabs desde Resources/<ruta>.")]
    [SerializeField] private DominoSetData dominoSet;
    [SerializeField] private string resourcesFallbackPath = "Prefabs/Domino";

    [Header("Partida")]
    [SerializeField, Range(DominoMatch.MinPlayers, DominoMatch.MaxPlayers)] private int playerCount = 4;
    [Tooltip("Fichas iniciales por jugador. Con la mula central quedan 27: 4 × 6 = 24 y 3 van a la bolsa global.")]
    [SerializeField, Range(1, 28)] private int initialHandSize = 6;
    [SerializeField] private bool useRandomSeed = true;
    [SerializeField] private int fixedSeed = 12345;
    [Tooltip("Robo manual con la tecla de robar. Desactivado: las fichas se recuperan al matar.")]
    [SerializeField] private DominoDrawRule manualDrawRule = DominoDrawRule.Disabled;
    [Tooltip("Permite iniciar estructuras sueltas en el suelo. Desactivado: solo se conecta a extremos libres.")]
    [SerializeField] private bool allowFreeStructures = false;
    [SerializeField] private bool startMatchOnStart = true;

    [Header("Mula central")]
    [Tooltip("Al iniciar cada partida aparece una mula (doble) al azar en el centro.")]
    [SerializeField] private bool spawnCenterDouble = true;
    [Tooltip("Punto sobre el suelo donde aparece la mula. Si está vacío se usa la posición de este objeto.")]
    [SerializeField] private Transform centerPoint;
    [SerializeField] private DominoStartOrientation centerOrientation = DominoStartOrientation.Vertical;
    [Tooltip("La mula central no se puede destruir (si no, podría no quedar dónde construir).")]
    [SerializeField] private bool centerIndestructible = true;

    [Header("Destrucción")]
    [Tooltip("Vida de cada ficha colocada frente a las balas.")]
    [SerializeField, Min(1f)] private float tileHealth = 100f;
    [Tooltip("Las fichas destruidas vuelven a la bolsa global (de donde se recuperan al matar).")]
    [SerializeField] private bool destroyedTilesToBag = true;

    [Header("Construcción")]
    [SerializeField, Min(0.5f)] private float maxBuildDistance = 8f;
    [Tooltip("Multiplicador uniforme sobre la escala del prefab.")]
    [SerializeField, Min(0.01f)] private float tileScale = 1f;
    [Tooltip("Capas que impiden colocar una ficha si su volumen las atraviesa.")]
    [SerializeField] private LayerMask placementBlockingMask = Physics.DefaultRaycastLayers;
    [Tooltip("Factor (<1) que reduce la caja de prueba para permitir que las fichas se toquen.")]
    [SerializeField, Range(0.5f, 1f)] private float overlapTolerance = 0.9f;
    [Tooltip("Fuerza Rigidbody.isKinematic en las fichas colocadas para que funcionen como muros.")]
    [SerializeField] private bool forceKinematic = true;
    [Tooltip("Padre opcional para las fichas colocadas.")]
    [SerializeField] private Transform structuresRoot;

    private readonly Dictionary<int, DominoGeometry> geometries = new Dictionary<int, DominoGeometry>();
    private readonly Dictionary<int, DominoTile> placedTiles = new Dictionary<int, DominoTile>();
    private readonly List<DominoEndRef> freedEnds = new List<DominoEndRef>();
    private readonly Collider[] overlapBuffer = new Collider[16];
    private List<DominoData> loadedSet;
    private bool isClearing;

    public DominoMatch Match { get; private set; }
    public bool IsReady => Match != null;
    public IReadOnlyList<DominoData> LoadedSet => loadedSet;
    public int PlayerCount => Match != null ? Match.PlayerCount : playerCount;
    public int ReserveCount => Match != null ? Match.ReserveCount : 0;
    public float MaxBuildDistance => maxBuildDistance;
    public bool AllowNewStructures => allowFreeStructures;
    public bool DrawEnabled => manualDrawRule != DominoDrawRule.Disabled;
    public bool BuildingLocked { get; private set; }
    public int CurrentSeed { get; private set; }
    public IReadOnlyDictionary<int, DominoTile> PlacedTiles => placedTiles;

    public event Action MatchStarted;
    public event Action<int> InventoryChanged;
    public event Action ReserveChanged;
    public event Action<DominoTile> TilePlaced;
    public event Action<int> TileRemoved;

    private void Start()
    {
        if (startMatchOnStart && !DominoNetwork.IsOnline)
        {
            StartMatch();
        }
    }

    private void OnDestroy()
    {
        isClearing = true;
        foreach (DominoTile tile in placedTiles.Values)
        {
            if (tile != null)
            {
                tile.Unbind();
            }
        }
    }

    public bool StartMatch()
    {
        return StartMatch(useRandomSeed ? Environment.TickCount : fixedSeed);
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
        CurrentSeed = seed;
        Match.InventoryChanged += player => InventoryChanged?.Invoke(player);
        Match.ReserveChanged += () => ReserveChanged?.Invoke();

        if (Match.CenterTileId >= 0 && !SpawnCenterTile())
        {
            Match = null;
            return false;
        }

        Debug.Log(string.Format("Dominó: partida iniciada (semilla {0}). {1} jugadores × {2} fichas, bolsa global: {3}.",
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
        if (Match == null)
        {
            results.Clear();
            return;
        }

        Match.GetAvailableEnds(results);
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

    public DominoError SubmitPlacement(DominoPlacementRequest request, out DominoTile placedTile)
    {
        placedTile = null;
        DominoPlacementResolution resolution = ResolvePlacement(request);
        if (!resolution.IsValid)
        {
            return resolution.Error;
        }

        return CommitPlacement(request, resolution.Pose, resolution.Scale, out placedTile);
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
        TilePlaced?.Invoke(tile);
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

            TileRemoved?.Invoke(tileId);
        }
    }

    public string DescribeStructures()
    {
        if (Match == null || Match.Structures.Count == 0)
        {
            return "Sin estructuras.";
        }

        StringBuilder builder = new StringBuilder();
        foreach (DominoStructure structure in Match.Structures)
        {
            builder.AppendLine(structure.Describe());
        }

        return builder.ToString();
    }

    private bool EnsureSetLoaded()
    {
        if (loadedSet != null)
        {
            return true;
        }

        bool loaded;
        List<DominoData> set;
        string error;
        if (dominoSet != null)
        {
            loaded = DominoSetGenerator.TryCreate(dominoSet.Tiles, true, out set, out error);
        }
        else
        {
            loaded = DominoSetGenerator.TryCreateFromResources(resourcesFallbackPath, out set, out error);
        }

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
                           "\nUsa Tools > Domin8em > Dominó > Validar prefabs para ver el detalle.", this);
            return false;
        }

        if (warnings.Count > 0)
        {
            Debug.LogWarning("DominoManager: en estos prefabs los puntos de conexión no están en el eje largo: " +
                             string.Join(", ", warnings) +
                             ". Ejecuta Tools > Domin8em > Dominó > Colocar puntos de conexión en el eje largo.", this);
        }

        loadedSet = set;
        return true;
    }

    private bool TryInstantiateTile(DominoData data, DominoGeometry geometry, Pose pose, Vector3 scale, int owner, out DominoTile tile)
    {
        GameObject instance = Instantiate(data.Prefab, pose.position, pose.rotation);
        instance.transform.localScale = scale;
        instance.name = "Domino_" + data.Key;

        tile = instance.GetComponent<DominoTile>();
        if (tile == null)
        {
            tile = instance.AddComponent<DominoTile>();
        }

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

        DominoTileHealth health = tile.GetComponent<DominoTileHealth>();
        if (health == null)
        {
            health = tile.gameObject.AddComponent<DominoTileHealth>();
        }

        health.Configure(tileHealth, indestructible);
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
        Debug.Log("Dominó: mula central " + data + ".", tile);
        TilePlaced?.Invoke(tile);
        return true;
    }

    private Vector3 GetTileScale(DominoData data)
    {
        return data.Prefab.transform.localScale * tileScale;
    }

    private bool IsBlocked(Pose pose, DominoGeometry geometry, Vector3 scale)
    {
        DominoPlacementSolver.GetWorldBox(pose, geometry, scale, out Vector3 center, out Vector3 halfExtents);
        int count = Physics.OverlapBoxNonAlloc(
            center,
            halfExtents * overlapTolerance,
            overlapBuffer,
            pose.rotation,
            placementBlockingMask,
            QueryTriggerInteraction.Ignore);
        return count > 0;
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
