using System;
using System.Collections.Generic;
using UnityEngine;

public static class DominoSetGenerator
{
    public const int DoubleSixTileCount = (DominoData.MaxPip + 1) * (DominoData.MaxPip + 2) / 2;

    public const string DoubleZeroPrefabName = "Empty";

    public static int GetCanonicalId(int a, int b)
    {
        if (!DominoValidator.IsValidPip(a) || !DominoValidator.IsValidPip(b))
        {
            throw new ArgumentOutOfRangeException(nameof(a), "Los valores deben estar entre 0 y 6.");
        }

        int low = Math.Min(a, b);
        int high = Math.Max(a, b);
        int id = 0;
        for (int i = 0; i < low; i++)
        {
            id += DominoData.MaxPip + 1 - i;
        }

        return id + (high - low);
    }

    public static List<Vector2Int> GetCanonicalPairs()
    {
        List<Vector2Int> pairs = new List<Vector2Int>(DoubleSixTileCount);
        for (int left = 0; left <= DominoData.MaxPip; left++)
        {
            for (int right = left; right <= DominoData.MaxPip; right++)
            {
                pairs.Add(new Vector2Int(left, right));
            }
        }

        return pairs;
    }

    public static List<DominoData> CreateWithoutPrefabs()
    {
        List<DominoData> set = new List<DominoData>(DoubleSixTileCount);
        foreach (Vector2Int pair in GetCanonicalPairs())
        {
            set.Add(new DominoData(GetCanonicalId(pair.x, pair.y), pair.x, pair.y, null));
        }

        return set;
    }

    public static bool TryCreate(
        IEnumerable<DominoSetEntry> entries,
        bool requirePrefabs,
        out List<DominoData> set,
        out string error)
    {
        set = new List<DominoData>(DoubleSixTileCount);
        if (entries == null)
        {
            error = "No se proporcionaron entradas para el set de dominó.";
            return false;
        }

        DominoData[] byId = new DominoData[DoubleSixTileCount];
        bool[] reported = new bool[DoubleSixTileCount];
        List<string> problems = new List<string>();
        int index = 0;

        foreach (DominoSetEntry entry in entries)
        {
            if (!DominoValidator.IsValidPip(entry.leftValue) || !DominoValidator.IsValidPip(entry.rightValue))
            {
                problems.Add(string.Format("Entrada {0}: valores fuera de rango ({1}|{2}).", index, entry.leftValue, entry.rightValue));
            }
            else
            {
                int id = GetCanonicalId(entry.leftValue, entry.rightValue);
                if (byId[id] != null)
                {
                    problems.Add(string.Format("Ficha duplicada {0}|{1} (entrada {2}).", entry.leftValue, entry.rightValue, index));
                }
                else if (requirePrefabs && entry.prefab == null)
                {
                    reported[id] = true;
                    problems.Add(string.Format("La ficha {0}|{1} no tiene prefab asignado.", entry.leftValue, entry.rightValue));
                }
                else
                {
                    byId[id] = new DominoData(id, entry.leftValue, entry.rightValue, entry.prefab);
                }
            }

            index++;
        }

        List<Vector2Int> pairs = GetCanonicalPairs();
        for (int id = 0; id < byId.Length; id++)
        {
            if (byId[id] == null && !reported[id])
            {
                problems.Add(string.Format("Falta la ficha {0}|{1}.", pairs[id].x, pairs[id].y));
            }
        }

        if (problems.Count > 0)
        {
            error = "Set de dominó inválido:\n- " + string.Join("\n- ", problems);
            set.Clear();
            return false;
        }

        set.AddRange(byId);
        error = null;
        return true;
    }

    public static bool TryCreateFromResources(string resourcesPath, out List<DominoData> set, out string error)
    {
        GameObject[] prefabs = Resources.LoadAll<GameObject>(resourcesPath);
        if (prefabs == null || prefabs.Length == 0)
        {
            set = new List<DominoData>();
            error = "No se encontraron prefabs en Resources/" + resourcesPath + ".";
            return false;
        }

        List<DominoSetEntry> entries = new List<DominoSetEntry>(prefabs.Length);
        foreach (GameObject prefab in prefabs)
        {
            if (TryParsePrefabName(prefab.name, out int left, out int right))
            {
                entries.Add(new DominoSetEntry(left, right, prefab));
            }
        }

        return TryCreate(entries, true, out set, out error);
    }

    public static bool TryParsePrefabName(string prefabName, out int leftValue, out int rightValue)
    {
        leftValue = -1;
        rightValue = -1;
        if (string.IsNullOrEmpty(prefabName))
        {
            return false;
        }

        if (prefabName == DoubleZeroPrefabName)
        {
            leftValue = 0;
            rightValue = 0;
            return true;
        }

        string[] parts = prefabName.Split('_');
        return parts.Length == 2 &&
               int.TryParse(parts[0], out leftValue) &&
               int.TryParse(parts[1], out rightValue) &&
               DominoValidator.IsValidPip(leftValue) &&
               DominoValidator.IsValidPip(rightValue);
    }

    public static void Shuffle<T>(IList<T> list, System.Random random)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int swapIndex = random.Next(i + 1);
            T temporary = list[i];
            list[i] = list[swapIndex];
            list[swapIndex] = temporary;
        }
    }
}
