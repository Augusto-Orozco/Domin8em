using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class DominoSystemTests
{
    private static int Id(int a, int b) => DominoSetGenerator.GetCanonicalId(a, b);

    private static DominoMatch CreateMatch(int players, int hand, int seed = 42, DominoDrawRule rule = DominoDrawRule.OnlyWhenNoValidMove)
    {
        DominoMatchSettings settings = new DominoMatchSettings(players, hand, seed, rule, true);
        Assert.IsTrue(DominoMatch.TryCreate(DominoSetGenerator.CreateWithoutPrefabs(), settings, out DominoMatch match, out string error), error);
        return match;
    }

    private static DominoMatch CreateSandbox() => CreateMatch(1, 28, 1, DominoDrawRule.Disabled);

    [Test]
    public void Set_Has28UniqueTiles()
    {
        List<DominoData> set = DominoSetGenerator.CreateWithoutPrefabs();
        Assert.AreEqual(28, set.Count);

        HashSet<int> ids = new HashSet<int>();
        HashSet<string> pairs = new HashSet<string>();
        foreach (DominoData tile in set)
        {
            Assert.IsTrue(ids.Add(tile.Id), "Id duplicado " + tile.Id);
            Assert.IsTrue(pairs.Add(Mathf.Min(tile.LeftValue, tile.RightValue) + "_" + Mathf.Max(tile.LeftValue, tile.RightValue)));
            Assert.AreEqual(tile.Id, Id(tile.LeftValue, tile.RightValue));
        }
    }

    [Test]
    public void CanonicalId_IsOrderIndependentAndCoversRange()
    {
        Assert.AreEqual(0, Id(0, 0));
        Assert.AreEqual(6, Id(0, 6));
        Assert.AreEqual(7, Id(1, 1));
        Assert.AreEqual(27, Id(6, 6));
        Assert.AreEqual(Id(2, 5), Id(5, 2));
    }

    [Test]
    public void Generator_RejectsDuplicatesAndMissing()
    {
        List<DominoSetEntry> entries = new List<DominoSetEntry>();
        foreach (Vector2Int pair in DominoSetGenerator.GetCanonicalPairs())
        {
            entries.Add(new DominoSetEntry(pair.x, pair.y, null));
        }

        entries[27] = new DominoSetEntry(0, 1, null);
        Assert.IsFalse(DominoSetGenerator.TryCreate(entries, false, out _, out string error));
        StringAssert.Contains("duplicada", error);
        StringAssert.Contains("6|6", error);
    }

    [Test]
    public void PrefabNames_AreParsed_IncludingEmptyAsDoubleZero()
    {
        Assert.IsTrue(DominoSetGenerator.TryParsePrefabName("2_5", out int l, out int r));
        Assert.AreEqual((2, 5), (l, r));
        Assert.IsTrue(DominoSetGenerator.TryParsePrefabName("Empty", out l, out r));
        Assert.AreEqual((0, 0), (l, r));
        Assert.IsFalse(DominoSetGenerator.TryParsePrefabName("M4", out _, out _));
        Assert.IsFalse(DominoSetGenerator.TryParsePrefabName("7_1", out _, out _));
    }

    [Test]
    public void Deal_FourPlayers_SevenEach_EmptyReserve()
    {
        DominoMatch match = CreateMatch(4, 7);
        for (int p = 0; p < 4; p++)
        {
            Assert.AreEqual(7, match.GetInventory(p).Count, "Jugador " + p);
        }

        Assert.AreEqual(0, match.ReserveCount);
        Assert.IsTrue(match.ValidateIntegrity(out string error), error);
    }

    [Test]
    public void Deal_TwoPlayers_SevenEach_FourteenInReserve()
    {
        DominoMatch match = CreateMatch(2, 7);
        Assert.AreEqual(7, match.GetInventory(0).Count);
        Assert.AreEqual(7, match.GetInventory(1).Count);
        Assert.AreEqual(14, match.ReserveCount);
        Assert.IsTrue(match.ValidateIntegrity(out string error), error);
    }

    [Test]
    public void Deal_NoTileIsSharedBetweenPlayers()
    {
        DominoMatch match = CreateMatch(4, 7, 777);
        HashSet<int> seen = new HashSet<int>();
        for (int p = 0; p < 4; p++)
        {
            foreach (DominoData tile in match.GetInventory(p).Tiles)
            {
                Assert.IsTrue(seen.Add(tile.Id), "Ficha repetida " + tile);
            }
        }

        Assert.AreEqual(28, seen.Count);
    }

    [Test]
    public void Deal_IsDeterministicForSameSeed()
    {
        DominoMatch a = CreateMatch(4, 7, 99);
        DominoMatch b = CreateMatch(4, 7, 99);
        for (int p = 0; p < 4; p++)
        {
            for (int i = 0; i < 7; i++)
            {
                Assert.AreEqual(a.GetInventory(p).Tiles[i].Id, b.GetInventory(p).Tiles[i].Id);
            }
        }
    }

    [Test]
    public void Deal_RejectsTooManyTiles()
    {
        DominoMatchSettings settings = new DominoMatchSettings(4, 8, 1, DominoDrawRule.Disabled, true);
        Assert.IsFalse(DominoMatch.TryCreate(DominoSetGenerator.CreateWithoutPrefabs(), settings, out _, out _));
    }

    [Test]
    public void Validator_EqualValuesAreValid_DifferentAreRejected()
    {
        for (int v = 0; v <= 6; v++)
        {
            Assert.IsTrue(DominoValidator.ValuesMatch(v, v));
        }

        Assert.IsFalse(DominoValidator.ValuesMatch(2, 5));
        Assert.IsFalse(DominoValidator.ValuesMatch(7, 7));
        Assert.IsFalse(DominoValidator.ValuesMatch(-1, -1));
    }

    [Test]
    public void Validator_PicksOppositeEndWhenNeeded()
    {
        DominoData tile = new DominoData(Id(3, 5), 3, 5, null);
        Assert.IsTrue(DominoValidator.TryGetMatchingEnd(tile, 5, DominoEnd.Left, out DominoEnd end));
        Assert.AreEqual(DominoEnd.Right, end, "Debe girar 180° para usar el extremo 5");
        Assert.IsFalse(DominoValidator.TryGetMatchingEnd(tile, 4, DominoEnd.Left, out _));
    }

    [Test]
    public void Match_EqualConnectionIsValid()
    {
        DominoMatch match = CreateSandbox();
        Assert.AreEqual(DominoError.None, match.CommitNewStructure(0, Id(2, 5), out _));
        Assert.AreEqual(DominoError.None, match.CommitConnection(0, Id(5, 6), DominoEnd.Left, new DominoEndRef(Id(2, 5), DominoEnd.Right)));
        match.TryGetStructureOf(Id(2, 5), out DominoStructure structure);
        Assert.IsTrue(structure.AreConnected(Id(2, 5), Id(5, 6)));
        Assert.AreEqual(1, structure.ConnectionCount);
        Assert.AreEqual(2, structure.CountAvailableEnds());
    }

    [Test]
    public void Match_DifferentConnectionIsRejected()
    {
        DominoMatch match = CreateSandbox();
        match.CommitNewStructure(0, Id(2, 5), out _);
        DominoError error = match.CommitConnection(0, Id(1, 3), DominoEnd.Left, new DominoEndRef(Id(2, 5), DominoEnd.Left));
        Assert.AreEqual(DominoError.ValuesDoNotMatch, error);
        Assert.IsFalse(match.IsPlaced(Id(1, 3)));
    }

    [Test]
    public void Match_OccupiedEndCannotBeReused()
    {
        DominoMatch match = CreateSandbox();
        DominoEndRef right = new DominoEndRef(Id(2, 5), DominoEnd.Right);
        match.CommitNewStructure(0, Id(2, 5), out _);
        Assert.AreEqual(DominoError.None, match.CommitConnection(0, Id(5, 6), DominoEnd.Left, right));
        Assert.AreEqual(DominoError.TargetEndOccupied, match.CommitConnection(0, Id(5, 5), DominoEnd.Left, right));
        Assert.IsFalse(match.IsEndFree(right));
    }

    [Test]
    public void Match_TileCannotBePlacedTwice()
    {
        DominoMatch match = CreateSandbox();
        match.CommitNewStructure(0, Id(2, 5), out _);
        Assert.AreEqual(DominoError.TileAlreadyPlaced, match.CommitNewStructure(0, Id(2, 5), out _));
    }

    [Test]
    public void Match_TileLeavesInventoryOnlyAfterValidPlacement()
    {
        DominoMatch match = CreateSandbox();
        DominoInventory hand = match.GetInventory(0);
        match.CommitNewStructure(0, Id(2, 5), out _);
        int count = hand.Count;

        match.CommitConnection(0, Id(1, 3), DominoEnd.Left, new DominoEndRef(Id(2, 5), DominoEnd.Left));
        Assert.AreEqual(count, hand.Count, "Una conexión inválida no debe retirar la ficha");
        Assert.IsTrue(hand.Contains(Id(1, 3)));

        match.CommitConnection(0, Id(2, 3), DominoEnd.Left, new DominoEndRef(Id(2, 5), DominoEnd.Left));
        Assert.AreEqual(count - 1, hand.Count);
        Assert.IsFalse(hand.Contains(Id(2, 3)));
        Assert.IsTrue(match.ValidateIntegrity(out string error), error);
    }

    [Test]
    public void Match_PlayerCannotUseAnotherPlayersTile()
    {
        DominoMatch match = CreateMatch(2, 7);
        int foreignTile = match.GetInventory(1).Tiles[0].Id;
        Assert.AreEqual(DominoError.TileNotInInventory, match.CommitNewStructure(0, foreignTile, out _));
    }

    [Test]
    public void Draw_RespectsRuleAndReserve()
    {
        DominoMatch anytime = CreateMatch(2, 7, 5, DominoDrawRule.Anytime);
        Assert.AreEqual(DominoError.None, anytime.TryDraw(0, out DominoData drawn));
        Assert.IsTrue(anytime.GetInventory(0).Contains(drawn.Id));
        Assert.AreEqual(13, anytime.ReserveCount);

        DominoMatch full = CreateMatch(4, 7, 5, DominoDrawRule.Anytime);
        Assert.AreEqual(DominoError.ReserveEmpty, full.TryDraw(0, out _));
    }

    [Test]
    public void RemovingMiddleTile_SplitsStructureAndFreesEnds()
    {
        DominoMatch match = CreateSandbox();
        match.CommitNewStructure(0, Id(2, 5), out _);
        match.CommitConnection(0, Id(5, 6), DominoEnd.Left, new DominoEndRef(Id(2, 5), DominoEnd.Right));
        match.CommitConnection(0, Id(6, 6), DominoEnd.Left, new DominoEndRef(Id(5, 6), DominoEnd.Right));

        List<DominoEndRef> freed = new List<DominoEndRef>();
        Assert.IsTrue(match.RemovePlacedTile(Id(5, 6), false, freed));
        Assert.AreEqual(2, freed.Count);
        Assert.AreEqual(2, match.Structures.Count);
        Assert.IsTrue(match.IsEndFree(new DominoEndRef(Id(2, 5), DominoEnd.Right)));
        Assert.IsTrue(match.ValidateIntegrity(out string error), error);
    }

    private static DominoGeometry TestGeometry() =>
        DominoGeometry.Create(new Vector3(0f, -2.8f, 0f), new Vector3(0f, 2.8f, 0f), Vector3.zero, new Vector3(2.9f, 5.6f, 0.4f));

    [Test]
    public void Geometry_DetectsFaceNormalAsThinnestAxis()
    {
        DominoGeometry geometry = TestGeometry();
        Assert.That(Vector3.Dot(geometry.LocalFaceNormal, Vector3.forward), Is.EqualTo(1f).Within(1e-4f));
        Assert.IsTrue(string.IsNullOrEmpty(geometry.Warning));
    }

    [Test]
    public void Geometry_WarnsWhenPointsAreOnShortAxis()
    {
        DominoGeometry geometry = DominoGeometry.Create(new Vector3(-1.45f, 0f, 0f), new Vector3(1.45f, 0f, 0f), Vector3.zero, new Vector3(2.9f, 5.6f, 0.4f));
        Assert.IsFalse(string.IsNullOrEmpty(geometry.Warning));
    }

    [Test]
    public void Solver_AttachEndTouchesTargetPoint()
    {
        DominoGeometry geometry = TestGeometry();
        Vector3 target = new Vector3(1f, 2.8f, 3f);
        foreach (DominoEnd end in new[] { DominoEnd.Left, DominoEnd.Right })
        {
            Pose pose = DominoPlacementSolver.SolveConnected(target, Vector3.up, Vector3.forward, geometry, end, Vector3.one, 0f, 0f, 0f);
            Vector3 attached = DominoPlacementSolver.TransformPoint(pose, Vector3.one, geometry.GetLocalPoint(end));
            Assert.That(Vector3.Distance(attached, target), Is.LessThan(1e-4f));

            Vector3 center = DominoPlacementSolver.TransformPoint(pose, Vector3.one, geometry.LocalCenter);
            Assert.That(Vector3.Dot(center - target, Vector3.up), Is.EqualTo(2.8f).Within(1e-3f));
        }
    }

    [Test]
    public void Solver_RightEndAttachmentIsRotated180Degrees()
    {
        DominoGeometry geometry = TestGeometry();
        Pose byLeft = DominoPlacementSolver.SolveConnected(Vector3.zero, Vector3.up, Vector3.forward, geometry, DominoEnd.Left, Vector3.one, 0f, 0f, 0f);
        Pose byRight = DominoPlacementSolver.SolveConnected(Vector3.zero, Vector3.up, Vector3.forward, geometry, DominoEnd.Right, Vector3.one, 0f, 0f, 0f);
        Assert.That(Quaternion.Angle(byLeft.rotation, byRight.rotation), Is.EqualTo(180f).Within(0.1f));
        Assert.That(Vector3.Dot(byRight.rotation * geometry.LocalFaceNormal, Vector3.forward), Is.EqualTo(1f).Within(1e-4f));
    }

    [Test]
    public void Solver_BendPlacesTilePerpendicularWithoutOverlap()
    {
        DominoGeometry geometry = TestGeometry();
        Vector3 target = new Vector3(0f, 2.8f, 0f);
        Pose pose = DominoPlacementSolver.SolveConnected(target, Vector3.up, Vector3.forward, geometry, DominoEnd.Left, Vector3.one, 90f, 0f, 0f);
        Vector3 longAxis = pose.rotation * geometry.LocalLongAxis;
        Assert.That(Mathf.Abs(Vector3.Dot(longAxis, Vector3.up)), Is.LessThan(1e-4f), "Debe quedar perpendicular");

        Vector3 center = DominoPlacementSolver.TransformPoint(pose, Vector3.one, geometry.BoundsCenter);
        Assert.That(center.y - 1.45f, Is.GreaterThanOrEqualTo(target.y - 1e-3f));
    }

    [Test]
    public void Solver_StartPoseRestsOnGround()
    {
        DominoGeometry geometry = DominoGeometry.Create(new Vector3(0f, -2.09f, -0.33f), new Vector3(0f, 3.51f, -0.33f), new Vector3(0f, 0.71f, -0.33f), new Vector3(2.9f, 5.6f, 0.4f));
        Vector3 ground = new Vector3(5f, 1f, -2f);
        foreach (DominoStartOrientation orientation in new[] { DominoStartOrientation.Vertical, DominoStartOrientation.Horizontal })
        {
            Pose pose = DominoPlacementSolver.SolveStart(ground, Vector3.back, geometry, Vector3.one, orientation, 30f);
            DominoPlacementSolver.GetWorldBox(pose, geometry, Vector3.one, out Vector3 center, out _);
            float halfHeight = geometry.GetHalfExtent(Quaternion.Inverse(pose.rotation) * Vector3.up, Vector3.one);
            Assert.That(center.y - halfHeight, Is.EqualTo(ground.y + DominoPlacementSolver.GroundClearance).Within(1e-3f), orientation.ToString());
            Assert.That(new Vector2(center.x - ground.x, center.z - ground.z).magnitude, Is.LessThan(1e-3f));
        }
    }

    private static DominoMatch CreateCenterMatch(int seed = 7)
    {
        DominoMatchSettings settings = new DominoMatchSettings(4, 6, seed, DominoDrawRule.Disabled, false, true);
        Assert.IsTrue(DominoMatch.TryCreate(DominoSetGenerator.CreateWithoutPrefabs(), settings, out DominoMatch match, out string error), error);
        return match;
    }

    [Test]
    public void CenterDouble_IsRandomDoublePlacedAndRestGoesToBag()
    {
        HashSet<int> centers = new HashSet<int>();
        for (int seed = 0; seed < 40; seed++)
        {
            DominoMatch match = CreateCenterMatch(seed);
            DominoData center = match.AllTiles[match.CenterTileId];
            Assert.IsTrue(center.IsDouble);
            Assert.IsTrue(match.IsPlaced(center.Id));
            Assert.IsFalse(match.TryGetOwner(center.Id, out int owner) && owner >= 0);
            Assert.AreEqual(3, match.ReserveCount);
            Assert.IsTrue(match.ValidateIntegrity(out string error), error);
            centers.Add(center.Id);
        }

        Assert.Greater(centers.Count, 1, "La mula central debe variar entre partidas");
    }

    [Test]
    public void CenterDouble_RejectsFullSevenTileDeal()
    {
        DominoMatchSettings settings = new DominoMatchSettings(4, 7, 1, DominoDrawRule.Disabled, false, true);
        Assert.IsFalse(DominoMatch.TryCreate(DominoSetGenerator.CreateWithoutPrefabs(), settings, out _, out _));
    }

    [Test]
    public void DestroyedTilesGoToBag_AndRefillTopsUpToSeven()
    {
        DominoMatch match = CreateCenterMatch();
        DominoInventory hand = match.GetInventory(0);
        int centerValue = match.AllTiles[match.CenterTileId].LeftValue;

        DominoData playable = null;
        foreach (DominoData tile in hand.Tiles)
        {
            if (tile.HasValue(centerValue))
            {
                playable = tile;
                break;
            }
        }

        if (playable != null)
        {
            DominoValidator.TryGetMatchingEnd(playable, centerValue, DominoEnd.Left, out DominoEnd end);
            Assert.AreEqual(DominoError.None, match.CommitConnection(0, playable.Id, end, new DominoEndRef(match.CenterTileId, DominoEnd.Left)));
            Assert.IsTrue(match.RemovePlacedTile(playable.Id, true, null));
            Assert.AreEqual(4, match.ReserveCount, "La ficha destruida vuelve a la bolsa");
        }

        int bagBefore = match.ReserveCount;
        int received = match.RefillFromBag(0, 7);
        Assert.AreEqual(Mathf.Min(7 - (6 - (playable != null ? 1 : 0)), bagBefore), received);
        Assert.LessOrEqual(hand.Count, 7);
        Assert.AreEqual(bagBefore - received, match.ReserveCount);
        Assert.IsTrue(match.ValidateIntegrity(out string error), error);
    }

    [Test]
    public void Refill_GivesWhatIsLeftWhenBagIsShort()
    {
        DominoMatch match = CreateCenterMatch();
        Assert.AreEqual(1, match.RefillFromBag(0, 7));
        Assert.AreEqual(1, match.RefillFromBag(1, 7));
        Assert.AreEqual(1, match.RefillFromBag(2, 7));
        Assert.AreEqual(0, match.RefillFromBag(3, 7), "Bolsa vacía: no recibe nada");
        Assert.AreEqual(6, match.GetInventory(3).Count);
    }

    [Test]
    public void Scoreboard_ThreeKillsReachNinetyAndWin()
    {
        DominoScoreboard board = new DominoScoreboard(4, 90, 30);
        Assert.IsFalse(board.RegisterKill(0, 0), "Suicidio no cuenta");
        board.RegisterKill(0, 1);
        board.RegisterKill(0, 2);
        Assert.IsFalse(board.IsOver);
        board.RegisterKill(0, 3);
        Assert.IsTrue(board.IsOver);
        Assert.AreEqual(DominoGameEndReason.ScoreLimit, board.EndReason);
        CollectionAssert.AreEqual(new[] { 0 }, board.Winners);
        Assert.IsFalse(board.RegisterKill(1, 0), "No hay kills después del final");
    }

    [Test]
    public void Scoreboard_TimeUp_FewestTilesThenLowestPipsWins()
    {
        DominoMatch match = CreateCenterMatch(3);
        match.RefillFromBag(1, 7);
        List<int> winners = DominoScoreboard.RankByHands(match);
        Assert.IsFalse(winners.Contains(1));

        int bestPips = int.MaxValue;
        foreach (int p in new[] { 0, 2, 3 })
        {
            bestPips = Mathf.Min(bestPips, match.GetHandPipTotal(p));
        }

        foreach (int winner in winners)
        {
            Assert.AreEqual(6, match.GetInventory(winner).Count);
            Assert.AreEqual(bestPips, match.GetHandPipTotal(winner));
        }
    }

    [Test]
    public void Solver_TiltLiftsTileOutOfPlaneWithoutOverlap()
    {
        DominoGeometry geometry = TestGeometry();
        Vector3 target = new Vector3(0f, 2.8f, 0f);
        Pose pose = DominoPlacementSolver.SolveConnected(target, Vector3.up, Vector3.forward, geometry, DominoEnd.Left, Vector3.one, 0f, 45f, 0f);
        Vector3 longAxis = pose.rotation * geometry.LocalLongAxis;
        Assert.That(Mathf.Abs(Vector3.Dot(longAxis, Vector3.forward)), Is.EqualTo(Mathf.Sin(45f * Mathf.Deg2Rad)).Within(1e-3f));

        DominoPlacementSolver.GetWorldBox(pose, geometry, Vector3.one, out Vector3 center, out _);
        Assert.Greater(center.y, target.y, "La ficha inclinada sigue creciendo hacia afuera");
    }

    [Test]
    public void Scoreboard_EliminationLeavesLastStandingAsWinner()
    {
        DominoScoreboard board = new DominoScoreboard(4, 90, 30);
        board.SetParticipants(3);
        Assert.IsTrue(board.RegisterKill(0, 1));
        Assert.IsTrue(board.IsEliminated(1));
        Assert.IsFalse(board.RegisterKill(2, 1), "Un eliminado no puede morir otra vez");
        Assert.IsFalse(board.IsOver);
        Assert.IsTrue(board.RegisterKill(2, 0));
        Assert.IsTrue(board.IsOver);
        Assert.AreEqual(DominoGameEndReason.LastStanding, board.EndReason);
        CollectionAssert.AreEqual(new[] { 2 }, board.Winners);
    }
}
