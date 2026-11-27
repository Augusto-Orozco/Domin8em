using System;
using UnityEngine;

public sealed class DominoData
{
    public const int MaxPip = 6;

    public int Id { get; }
    public int LeftValue { get; }
    public int RightValue { get; }
    public GameObject Prefab { get; }

    public bool IsDouble => LeftValue == RightValue;

    public string Key => LeftValue + "_" + RightValue;

    public DominoData(int id, int leftValue, int rightValue, GameObject prefab)
    {
        if (!DominoValidator.IsValidPip(leftValue))
        {
            throw new ArgumentOutOfRangeException(nameof(leftValue), leftValue, "El valor debe estar entre 0 y 6.");
        }

        if (!DominoValidator.IsValidPip(rightValue))
        {
            throw new ArgumentOutOfRangeException(nameof(rightValue), rightValue, "El valor debe estar entre 0 y 6.");
        }

        Id = id;
        LeftValue = leftValue;
        RightValue = rightValue;
        Prefab = prefab;
    }

    public int GetValue(DominoEnd end)
    {
        return end == DominoEnd.Left ? LeftValue : RightValue;
    }

    public bool HasValue(int value)
    {
        return LeftValue == value || RightValue == value;
    }

    public override string ToString()
    {
        return LeftValue + "|" + RightValue;
    }
}
