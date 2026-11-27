using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Domin8em.Domino.Tests")]

public enum DominoEnd
{
    Left = 0,
    Right = 1
}

public enum DominoPlacementMode
{
    Connect = 0,
    NewStructure = 1
}

public enum DominoStartOrientation
{
    Vertical = 0,
    Horizontal = 1
}

public enum DominoDrawRule
{
    OnlyWhenNoValidMove = 0,
    Anytime = 1,
    Disabled = 2
}

public enum DominoError
{
    None = 0,
    MatchNotReady,
    InvalidPlayer,
    UnknownTile,
    TileNotInInventory,
    TileAlreadyPlaced,
    SameTile,
    TargetNotFound,
    TargetEndOccupied,
    ValuesDoNotMatch,
    NewStructuresDisabled,
    OutOfRange,
    Blocked,
    InvalidSurface,
    PrefabInvalid,
    ReserveEmpty,
    DrawNotAllowed,
    MatchOver
}

public enum DominoGameEndReason
{
    ScoreLimit = 0,
    TimeUp = 1,
    LastStanding = 2
}

public static class DominoErrorMessages
{
    public static string ToMessage(this DominoError error)
    {
        switch (error)
        {
            case DominoError.None: return "Correcto.";
            case DominoError.MatchNotReady: return "La partida de dominó no está inicializada.";
            case DominoError.InvalidPlayer: return "El índice de jugador no es válido para esta partida.";
            case DominoError.UnknownTile: return "La ficha no existe en el set de esta partida.";
            case DominoError.TileNotInInventory: return "La ficha no está en el inventario de ese jugador.";
            case DominoError.TileAlreadyPlaced: return "La ficha ya fue colocada.";
            case DominoError.SameTile: return "Una ficha no puede conectarse consigo misma.";
            case DominoError.TargetNotFound: return "El extremo objetivo no pertenece a ninguna estructura.";
            case DominoError.TargetEndOccupied: return "Ese extremo ya está ocupado por otra ficha.";
            case DominoError.ValuesDoNotMatch: return "Los valores no coinciden: la conexión no es válida.";
            case DominoError.NewStructuresDisabled: return "No se permite iniciar estructuras nuevas.";
            case DominoError.OutOfRange: return "Fuera de la distancia máxima de construcción.";
            case DominoError.Blocked: return "El espacio está ocupado por otro objeto.";
            case DominoError.InvalidSurface: return "La superficie no es apta para apoyar una ficha.";
            case DominoError.PrefabInvalid: return "El prefab de la ficha no está configurado correctamente.";
            case DominoError.ReserveEmpty: return "La reserva está vacía.";
            case DominoError.DrawNotAllowed: return "Solo puedes robar cuando ninguna de tus fichas encaja.";
            case DominoError.MatchOver: return "La partida terminó.";
            default: return error.ToString();
        }
    }
}

public static class DominoEndExtensions
{
    public static DominoEnd Opposite(this DominoEnd end)
    {
        return end == DominoEnd.Left ? DominoEnd.Right : DominoEnd.Left;
    }
}

[Serializable]
public struct DominoEndRef : IEquatable<DominoEndRef>
{
    public int TileId;
    public DominoEnd End;

    public DominoEndRef(int tileId, DominoEnd end)
    {
        TileId = tileId;
        End = end;
    }

    public bool Equals(DominoEndRef other)
    {
        return TileId == other.TileId && End == other.End;
    }

    public override bool Equals(object obj)
    {
        return obj is DominoEndRef other && Equals(other);
    }

    public override int GetHashCode()
    {
        return TileId * 2 + (int)End;
    }

    public override string ToString()
    {
        return TileId + ":" + End;
    }
}
