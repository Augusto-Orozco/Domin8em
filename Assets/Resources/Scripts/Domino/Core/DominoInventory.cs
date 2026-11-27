using System;
using System.Collections.Generic;

public sealed class DominoInventory
{
    private readonly List<DominoData> tiles = new List<DominoData>();

    public int PlayerIndex { get; }
    public IReadOnlyList<DominoData> Tiles => tiles;
    public int Count => tiles.Count;

    public event Action<DominoInventory> Changed;

    public DominoInventory(int playerIndex)
    {
        PlayerIndex = playerIndex;
    }

    public int IndexOf(int tileId)
    {
        for (int i = 0; i < tiles.Count; i++)
        {
            if (tiles[i].Id == tileId)
            {
                return i;
            }
        }

        return -1;
    }

    public bool Contains(int tileId)
    {
        return IndexOf(tileId) >= 0;
    }

    public bool TryGet(int tileId, out DominoData tile)
    {
        int index = IndexOf(tileId);
        tile = index >= 0 ? tiles[index] : null;
        return tile != null;
    }

    internal bool Add(DominoData tile)
    {
        if (tile == null || Contains(tile.Id))
        {
            return false;
        }

        tiles.Add(tile);
        Changed?.Invoke(this);
        return true;
    }

    internal bool Remove(int tileId)
    {
        int index = IndexOf(tileId);
        if (index < 0)
        {
            return false;
        }

        tiles.RemoveAt(index);
        Changed?.Invoke(this);
        return true;
    }
}
