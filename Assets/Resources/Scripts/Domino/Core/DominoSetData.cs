using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct DominoSetEntry
{
    [Range(0, DominoData.MaxPip)] public int leftValue;
    [Range(0, DominoData.MaxPip)] public int rightValue;
    public GameObject prefab;

    public DominoSetEntry(int leftValue, int rightValue, GameObject prefab)
    {
        this.leftValue = leftValue;
        this.rightValue = rightValue;
        this.prefab = prefab;
    }
}

[CreateAssetMenu(fileName = "DominoSetDoubleSix", menuName = "Domin8em/Domino Set (doble seis)")]
public class DominoSetData : ScriptableObject
{
    [SerializeField] private List<DominoSetEntry> tiles = new List<DominoSetEntry>();

    public IReadOnlyList<DominoSetEntry> Tiles => tiles;

    public void SetTiles(IEnumerable<DominoSetEntry> entries)
    {
        tiles = new List<DominoSetEntry>(entries);
    }

    private void OnValidate()
    {
        if (tiles.Count != DominoSetGenerator.DoubleSixTileCount)
        {
            Debug.LogWarning(string.Format("{0}: el set doble-seis necesita {1} fichas y tiene {2}.",
                name, DominoSetGenerator.DoubleSixTileCount, tiles.Count), this);
        }
    }
}
