using System.Collections.Generic;
using System.Text;

public sealed class DominoStructure
{
    private readonly Dictionary<int, DominoData> tiles = new Dictionary<int, DominoData>();
    private readonly Dictionary<DominoEndRef, DominoEndRef> links = new Dictionary<DominoEndRef, DominoEndRef>();

    public int Id { get; }
    public int TileCount => tiles.Count;
    public int ConnectionCount => links.Count / 2;
    public IEnumerable<int> TileIds => tiles.Keys;

    internal DominoStructure(int id)
    {
        Id = id;
    }

    public bool Contains(int tileId)
    {
        return tiles.ContainsKey(tileId);
    }

    public bool TryGetTile(int tileId, out DominoData tile)
    {
        return tiles.TryGetValue(tileId, out tile);
    }

    public bool IsEndFree(DominoEndRef end)
    {
        return tiles.ContainsKey(end.TileId) && !links.ContainsKey(end);
    }

    public bool TryGetEndValue(DominoEndRef end, out int value)
    {
        if (tiles.TryGetValue(end.TileId, out DominoData tile))
        {
            value = tile.GetValue(end.End);
            return true;
        }

        value = -1;
        return false;
    }

    public bool TryGetLinkedEnd(DominoEndRef end, out DominoEndRef linkedEnd)
    {
        return links.TryGetValue(end, out linkedEnd);
    }

    public void GetAvailableEnds(List<DominoEndRef> results)
    {
        foreach (int tileId in tiles.Keys)
        {
            DominoEndRef left = new DominoEndRef(tileId, DominoEnd.Left);
            DominoEndRef right = new DominoEndRef(tileId, DominoEnd.Right);
            if (!links.ContainsKey(left))
            {
                results.Add(left);
            }

            if (!links.ContainsKey(right))
            {
                results.Add(right);
            }
        }
    }

    public int CountAvailableEnds()
    {
        return tiles.Count * 2 - links.Count;
    }

    public void GetNeighbors(int tileId, List<int> results)
    {
        if (links.TryGetValue(new DominoEndRef(tileId, DominoEnd.Left), out DominoEndRef left))
        {
            results.Add(left.TileId);
        }

        if (links.TryGetValue(new DominoEndRef(tileId, DominoEnd.Right), out DominoEndRef right))
        {
            results.Add(right.TileId);
        }
    }

    public bool AreConnected(int tileA, int tileB)
    {
        return (links.TryGetValue(new DominoEndRef(tileA, DominoEnd.Left), out DominoEndRef left) && left.TileId == tileB) ||
               (links.TryGetValue(new DominoEndRef(tileA, DominoEnd.Right), out DominoEndRef right) && right.TileId == tileB);
    }

    public string Describe()
    {
        StringBuilder builder = new StringBuilder();
        builder.AppendFormat("Estructura #{0}: {1} fichas, {2} conexiones, {3} extremos libres", Id, TileCount, ConnectionCount, CountAvailableEnds());
        HashSet<DominoEndRef> printed = new HashSet<DominoEndRef>();
        foreach (KeyValuePair<DominoEndRef, DominoEndRef> link in links)
        {
            if (printed.Contains(link.Key))
            {
                continue;
            }

            printed.Add(link.Value);
            builder.AppendFormat("\n  [{0}].{1} <-> [{2}].{3}",
                tiles[link.Key.TileId], link.Key.End, tiles[link.Value.TileId], link.Value.End);
        }

        return builder.ToString();
    }

    internal bool AddRoot(DominoData tile)
    {
        if (tile == null || tiles.Count > 0)
        {
            return false;
        }

        tiles.Add(tile.Id, tile);
        return true;
    }

    internal DominoError Connect(DominoData newTile, DominoEnd newEnd, DominoEndRef target)
    {
        if (newTile == null)
        {
            return DominoError.UnknownTile;
        }

        if (tiles.ContainsKey(newTile.Id))
        {
            return DominoError.TileAlreadyPlaced;
        }

        if (!tiles.TryGetValue(target.TileId, out DominoData targetTile))
        {
            return DominoError.TargetNotFound;
        }

        DominoError error = DominoValidator.ValidateEnds(newTile, newEnd, targetTile.GetValue(target.End), IsEndFree(target));
        if (error != DominoError.None)
        {
            return error;
        }

        DominoEndRef newRef = new DominoEndRef(newTile.Id, newEnd);
        tiles.Add(newTile.Id, newTile);
        links.Add(newRef, target);
        links.Add(target, newRef);
        return DominoError.None;
    }

    internal List<HashSet<int>> RemoveTile(int tileId, List<DominoEndRef> freedEnds)
    {
        if (!tiles.Remove(tileId))
        {
            return new List<HashSet<int>>();
        }

        UnlinkEnd(new DominoEndRef(tileId, DominoEnd.Left), freedEnds);
        UnlinkEnd(new DominoEndRef(tileId, DominoEnd.Right), freedEnds);
        return GetConnectedComponents();
    }

    internal DominoStructure ExtractComponent(HashSet<int> component, int newStructureId)
    {
        DominoStructure extracted = new DominoStructure(newStructureId);
        foreach (int tileId in component)
        {
            if (tiles.TryGetValue(tileId, out DominoData tile))
            {
                extracted.tiles.Add(tileId, tile);
                tiles.Remove(tileId);
            }
        }

        List<DominoEndRef> toMove = new List<DominoEndRef>();
        foreach (DominoEndRef key in links.Keys)
        {
            if (component.Contains(key.TileId))
            {
                toMove.Add(key);
            }
        }

        foreach (DominoEndRef key in toMove)
        {
            extracted.links.Add(key, links[key]);
            links.Remove(key);
        }

        return extracted;
    }

    internal List<HashSet<int>> GetConnectedComponents()
    {
        List<HashSet<int>> components = new List<HashSet<int>>();
        HashSet<int> visited = new HashSet<int>();
        Queue<int> pending = new Queue<int>();
        List<int> neighbors = new List<int>(2);

        foreach (int start in tiles.Keys)
        {
            if (!visited.Add(start))
            {
                continue;
            }

            HashSet<int> component = new HashSet<int> { start };
            pending.Enqueue(start);
            while (pending.Count > 0)
            {
                neighbors.Clear();
                GetNeighbors(pending.Dequeue(), neighbors);
                foreach (int neighbor in neighbors)
                {
                    if (visited.Add(neighbor))
                    {
                        component.Add(neighbor);
                        pending.Enqueue(neighbor);
                    }
                }
            }

            components.Add(component);
        }

        return components;
    }

    private void UnlinkEnd(DominoEndRef end, List<DominoEndRef> freedEnds)
    {
        if (links.TryGetValue(end, out DominoEndRef other))
        {
            links.Remove(end);
            links.Remove(other);
            freedEnds?.Add(other);
        }
    }
}
