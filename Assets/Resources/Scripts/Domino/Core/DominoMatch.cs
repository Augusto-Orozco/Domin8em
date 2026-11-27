using System;
using System.Collections.Generic;

[Serializable]
public struct DominoMatchSettings
{
    public int PlayerCount;
    public int HandSize;
    public int Seed;
    public DominoDrawRule DrawRule;
    public bool AllowNewStructures;
    public bool CenterDouble;

    public DominoMatchSettings(int playerCount, int handSize, int seed, DominoDrawRule drawRule, bool allowNewStructures, bool centerDouble = false)
    {
        CenterDouble = centerDouble;
        PlayerCount = playerCount;
        HandSize = handSize;
        Seed = seed;
        DrawRule = drawRule;
        AllowNewStructures = allowNewStructures;
    }
}

public sealed class DominoMatch
{
    public const int MinPlayers = 1;
    public const int MaxPlayers = 4;

    private readonly DominoData[] tilesById;
    private readonly DominoInventory[] inventories;
    private readonly List<DominoData> reserve = new List<DominoData>();
    private readonly Dictionary<int, DominoStructure> structures = new Dictionary<int, DominoStructure>();
    private readonly Dictionary<int, DominoStructure> structureByTile = new Dictionary<int, DominoStructure>();
    private readonly Dictionary<int, int> ownerByTile = new Dictionary<int, int>();
    private readonly HashSet<int> removedTiles = new HashSet<int>();
    private readonly List<DominoEndRef> endsBuffer = new List<DominoEndRef>();
    private readonly Random random;
    private int nextStructureId = 1;

    public DominoMatchSettings Settings { get; }
    public int PlayerCount => inventories.Length;
    public int ReserveCount => reserve.Count;
    public int CenterTileId { get; private set; } = -1;
    public int PlacedCount => structureByTile.Count;
    public int RemovedCount => removedTiles.Count;
    public IReadOnlyList<DominoData> AllTiles => tilesById;
    public IReadOnlyCollection<DominoStructure> Structures => structures.Values;

    public event Action<int> InventoryChanged;
    public event Action ReserveChanged;
    public event Action<int, int, int> TilePlaced;
    public event Action<int> TileRemoved;

    private DominoMatch(IReadOnlyList<DominoData> set, DominoMatchSettings settings)
    {
        Settings = settings;
        random = new Random(settings.Seed);
        tilesById = new DominoData[set.Count];
        foreach (DominoData tile in set)
        {
            tilesById[tile.Id] = tile;
        }

        inventories = new DominoInventory[settings.PlayerCount];
        for (int i = 0; i < inventories.Length; i++)
        {
            inventories[i] = new DominoInventory(i);
            inventories[i].Changed += inventory => InventoryChanged?.Invoke(inventory.PlayerIndex);
        }

        Deal();
    }

    public static bool TryCreate(IReadOnlyList<DominoData> set, DominoMatchSettings settings, out DominoMatch match, out string error)
    {
        match = null;
        if (set == null || set.Count != DominoSetGenerator.DoubleSixTileCount)
        {
            error = string.Format("El set debe tener exactamente {0} fichas (tiene {1}).",
                DominoSetGenerator.DoubleSixTileCount, set == null ? 0 : set.Count);
            return false;
        }

        bool[] seen = new bool[set.Count];
        foreach (DominoData tile in set)
        {
            if (tile == null || tile.Id < 0 || tile.Id >= set.Count || seen[tile.Id] ||
                DominoSetGenerator.GetCanonicalId(tile.LeftValue, tile.RightValue) != tile.Id)
            {
                error = "El set contiene fichas nulas, duplicadas o con ids no canónicos. Genéralo con DominoSetGenerator.";
                return false;
            }

            seen[tile.Id] = true;
        }

        if (settings.PlayerCount < MinPlayers || settings.PlayerCount > MaxPlayers)
        {
            error = string.Format("La cantidad de jugadores debe estar entre {0} y {1}.", MinPlayers, MaxPlayers);
            return false;
        }

        int needed = settings.PlayerCount * settings.HandSize + (settings.CenterDouble ? 1 : 0);
        if (settings.HandSize < 1 || needed > set.Count)
        {
            error = string.Format("No se pueden repartir {0} fichas a {1} jugadores{2} con un set de {3}.",
                settings.HandSize, settings.PlayerCount, settings.CenterDouble ? " más la mula central" : string.Empty, set.Count);
            return false;
        }

        match = new DominoMatch(set, settings);
        error = null;
        return true;
    }

    public bool IsValidPlayer(int player)
    {
        return player >= 0 && player < inventories.Length;
    }

    public DominoInventory GetInventory(int player)
    {
        if (!IsValidPlayer(player))
        {
            throw new ArgumentOutOfRangeException(nameof(player), player, "Jugador inválido.");
        }

        return inventories[player];
    }

    public bool TryGetTile(int tileId, out DominoData tile)
    {
        tile = tileId >= 0 && tileId < tilesById.Length ? tilesById[tileId] : null;
        return tile != null;
    }

    public bool IsPlaced(int tileId)
    {
        return structureByTile.ContainsKey(tileId);
    }

    public bool TryGetStructureOf(int tileId, out DominoStructure structure)
    {
        return structureByTile.TryGetValue(tileId, out structure);
    }

    public bool TryGetOwner(int tileId, out int player)
    {
        return ownerByTile.TryGetValue(tileId, out player);
    }

    public bool IsEndFree(DominoEndRef end)
    {
        return structureByTile.TryGetValue(end.TileId, out DominoStructure structure) && structure.IsEndFree(end);
    }

    public bool TryGetEndValue(DominoEndRef end, out int value)
    {
        value = -1;
        return structureByTile.TryGetValue(end.TileId, out DominoStructure structure) &&
               structure.TryGetEndValue(end, out value);
    }

    public void GetAvailableEnds(List<DominoEndRef> results)
    {
        results.Clear();
        foreach (DominoStructure structure in structures.Values)
        {
            structure.GetAvailableEnds(results);
        }
    }

    public bool HasAnyValidMove(int player)
    {
        if (!IsValidPlayer(player))
        {
            return false;
        }

        GetAvailableEnds(endsBuffer);
        foreach (DominoData tile in inventories[player].Tiles)
        {
            foreach (DominoEndRef end in endsBuffer)
            {
                if (TryGetEndValue(end, out int value) && DominoValidator.CanConnect(tile, value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public DominoError ValidateNewStructure(int player, int tileId)
    {
        DominoError error = ValidateOwnership(player, tileId);
        if (error != DominoError.None)
        {
            return error;
        }

        return Settings.AllowNewStructures ? DominoError.None : DominoError.NewStructuresDisabled;
    }

    public DominoError ValidateConnection(int player, int tileId, DominoEnd newEnd, DominoEndRef target)
    {
        DominoError error = ValidateOwnership(player, tileId);
        if (error != DominoError.None)
        {
            return error;
        }

        if (target.TileId == tileId)
        {
            return DominoError.SameTile;
        }

        if (!structureByTile.TryGetValue(target.TileId, out DominoStructure structure))
        {
            return DominoError.TargetNotFound;
        }

        structure.TryGetEndValue(target, out int targetValue);
        return DominoValidator.ValidateEnds(tilesById[tileId], newEnd, targetValue, structure.IsEndFree(target));
    }

    public DominoError ValidateDraw(int player)
    {
        if (!IsValidPlayer(player))
        {
            return DominoError.InvalidPlayer;
        }

        if (Settings.DrawRule == DominoDrawRule.Disabled)
        {
            return DominoError.DrawNotAllowed;
        }

        if (reserve.Count == 0)
        {
            return DominoError.ReserveEmpty;
        }

        if (Settings.DrawRule == DominoDrawRule.OnlyWhenNoValidMove && HasAnyValidMove(player))
        {
            return DominoError.DrawNotAllowed;
        }

        return DominoError.None;
    }

    public DominoError CommitNewStructure(int player, int tileId, out int structureId)
    {
        structureId = -1;
        DominoError error = ValidateNewStructure(player, tileId);
        if (error != DominoError.None)
        {
            return error;
        }

        DominoStructure structure = new DominoStructure(nextStructureId++);
        structure.AddRoot(tilesById[tileId]);
        structures.Add(structure.Id, structure);
        RegisterPlacement(player, tileId, structure);
        structureId = structure.Id;
        return DominoError.None;
    }

    public DominoError CommitConnection(int player, int tileId, DominoEnd newEnd, DominoEndRef target)
    {
        DominoError error = ValidateConnection(player, tileId, newEnd, target);
        if (error != DominoError.None)
        {
            return error;
        }

        DominoStructure structure = structureByTile[target.TileId];
        error = structure.Connect(tilesById[tileId], newEnd, target);
        if (error != DominoError.None)
        {
            return error;
        }

        RegisterPlacement(player, tileId, structure);
        return DominoError.None;
    }

    public DominoError TryDraw(int player, out DominoData drawnTile)
    {
        drawnTile = null;
        DominoError error = ValidateDraw(player);
        if (error != DominoError.None)
        {
            return error;
        }

        int last = reserve.Count - 1;
        drawnTile = reserve[last];
        reserve.RemoveAt(last);
        inventories[player].Add(drawnTile);
        ReserveChanged?.Invoke();
        return DominoError.None;
    }

    public int RefillFromBag(int player, int targetHandSize, List<DominoData> drawnTiles = null)
    {
        if (!IsValidPlayer(player))
        {
            return 0;
        }

        DominoInventory inventory = inventories[player];
        int received = 0;
        while (inventory.Count < targetHandSize && reserve.Count > 0)
        {
            int index = random.Next(reserve.Count);
            DominoData tile = reserve[index];
            reserve.RemoveAt(index);
            inventory.Add(tile);
            drawnTiles?.Add(tile);
            received++;
        }

        if (received > 0)
        {
            ReserveChanged?.Invoke();
        }

        return received;
    }

    public int GetHandPipTotal(int player)
    {
        int total = 0;
        foreach (DominoData tile in GetInventory(player).Tiles)
        {
            total += tile.LeftValue + tile.RightValue;
        }

        return total;
    }

    public bool RemovePlacedTile(int tileId, bool returnToReserve, List<DominoEndRef> freedEnds)
    {
        if (!structureByTile.TryGetValue(tileId, out DominoStructure structure))
        {
            return false;
        }

        structureByTile.Remove(tileId);
        ownerByTile.Remove(tileId);
        List<HashSet<int>> components = structure.RemoveTile(tileId, freedEnds);

        if (structure.TileCount == 0)
        {
            structures.Remove(structure.Id);
        }
        else if (components.Count > 1)
        {
            components.Sort((a, b) => b.Count.CompareTo(a.Count));
            for (int i = 1; i < components.Count; i++)
            {
                DominoStructure split = structure.ExtractComponent(components[i], nextStructureId++);
                structures.Add(split.Id, split);
                foreach (int movedTile in components[i])
                {
                    structureByTile[movedTile] = split;
                }
            }
        }

        if (returnToReserve)
        {
            reserve.Insert(0, tilesById[tileId]);
            ReserveChanged?.Invoke();
        }
        else
        {
            removedTiles.Add(tileId);
        }

        TileRemoved?.Invoke(tileId);
        return true;
    }

    public bool ValidateIntegrity(out string error)
    {
        int[] locations = new int[tilesById.Length];
        foreach (DominoInventory inventory in inventories)
        {
            foreach (DominoData tile in inventory.Tiles)
            {
                locations[tile.Id]++;
            }
        }

        foreach (DominoData tile in reserve)
        {
            locations[tile.Id]++;
        }

        foreach (int tileId in structureByTile.Keys)
        {
            locations[tileId]++;
        }

        foreach (int tileId in removedTiles)
        {
            locations[tileId]++;
        }

        for (int id = 0; id < locations.Length; id++)
        {
            if (locations[id] != 1)
            {
                error = string.Format("La ficha {0} aparece en {1} lugares.", tilesById[id], locations[id]);
                return false;
            }
        }

        error = null;
        return true;
    }

    private void Deal()
    {
        List<DominoData> deck = new List<DominoData>(tilesById);
        DominoSetGenerator.Shuffle(deck, random);

        if (Settings.CenterDouble)
        {
            int doubleIndex = deck.FindIndex(tile => tile.IsDouble);
            DominoData center = deck[doubleIndex];
            deck.RemoveAt(doubleIndex);

            DominoStructure structure = new DominoStructure(nextStructureId++);
            structure.AddRoot(center);
            structures.Add(structure.Id, structure);
            structureByTile[center.Id] = structure;
            ownerByTile[center.Id] = -1;
            CenterTileId = center.Id;
        }

        int next = 0;
        for (int round = 0; round < Settings.HandSize; round++)
        {
            for (int player = 0; player < inventories.Length; player++)
            {
                inventories[player].Add(deck[next++]);
            }
        }

        for (; next < deck.Count; next++)
        {
            reserve.Add(deck[next]);
        }
    }

    private DominoError ValidateOwnership(int player, int tileId)
    {
        if (!IsValidPlayer(player))
        {
            return DominoError.InvalidPlayer;
        }

        if (!TryGetTile(tileId, out _))
        {
            return DominoError.UnknownTile;
        }

        if (structureByTile.ContainsKey(tileId) || removedTiles.Contains(tileId))
        {
            return DominoError.TileAlreadyPlaced;
        }

        return inventories[player].Contains(tileId) ? DominoError.None : DominoError.TileNotInInventory;
    }

    private void RegisterPlacement(int player, int tileId, DominoStructure structure)
    {
        structureByTile[tileId] = structure;
        ownerByTile[tileId] = player;
        inventories[player].Remove(tileId);
        TilePlaced?.Invoke(tileId, player, structure.Id);
    }
}
