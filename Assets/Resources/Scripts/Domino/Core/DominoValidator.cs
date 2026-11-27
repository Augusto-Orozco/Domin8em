public static class DominoValidator
{
    public static bool IsValidPip(int value)
    {
        return value >= 0 && value <= DominoData.MaxPip;
    }

    public static bool ValuesMatch(int existingValue, int incomingValue)
    {
        return IsValidPip(existingValue) && IsValidPip(incomingValue) && existingValue == incomingValue;
    }

    public static bool CanConnect(DominoData tile, int targetValue)
    {
        return tile != null &&
               (ValuesMatch(targetValue, tile.LeftValue) || ValuesMatch(targetValue, tile.RightValue));
    }

    public static bool TryGetMatchingEnd(DominoData tile, int targetValue, DominoEnd preferredEnd, out DominoEnd matchingEnd)
    {
        matchingEnd = preferredEnd;
        if (tile == null)
        {
            return false;
        }

        if (ValuesMatch(targetValue, tile.GetValue(preferredEnd)))
        {
            return true;
        }

        DominoEnd other = preferredEnd.Opposite();
        if (ValuesMatch(targetValue, tile.GetValue(other)))
        {
            matchingEnd = other;
            return true;
        }

        return false;
    }

    public static DominoError ValidateEnds(DominoData newTile, DominoEnd newEnd, int targetValue, bool targetIsFree)
    {
        if (newTile == null)
        {
            return DominoError.UnknownTile;
        }

        if (!targetIsFree)
        {
            return DominoError.TargetEndOccupied;
        }

        return ValuesMatch(targetValue, newTile.GetValue(newEnd))
            ? DominoError.None
            : DominoError.ValuesDoNotMatch;
    }
}
