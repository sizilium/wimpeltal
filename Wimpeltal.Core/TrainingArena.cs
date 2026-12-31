using System;
using System.Collections.Generic;

namespace Wimpeltal;

internal enum ArenaStage : byte
{
    None,
    Outbound,
    EnteringArena,
    WaitingForDuel,
    LeavingArena,
    Returning,
    ReturningOnFoot,
    EnteringHome
}

internal partial class Building
{
    internal uint ArenaDuelSeconds(Serf.Type first, Serf.Type second)
    {
        // Only the start of a duel sets its deadline. Loaded rounds keep theirs.
        if (!Game.BalanceRulesV6) return 11;
        return Math.Max(first - Serf.Type.Knight0, second - Serf.Type.Knight0) switch
        {
            0 => 11,
            1 => 14,
            2 => 18,
            _ => 23
        };
    }

    internal uint LastArenaDeparture => state.LastArenaDeparture;
    internal uint ArenaReservedKnights => state.ArenaReserved;
    internal bool ArenaDuelActive => BuildingType == Type.TrainingArena && IsDone && !IsBurning &&
        state.ArenaRoundEnds != 0;
    internal int ArenaParticipantCount => (state.ArenaFirst == 0 ? 0 : 1) + (state.ArenaSecond == 0 ? 0 : 1);

    internal (Serf First, Serf Second) ArenaOccupants()
    {
        Serf Present(uint id) => id != 0 && Game.GetSerf(id) is { IsInsideTrainingArena: true } knight &&
            knight.Player == Player && knight.IsBookedForArena(Index) ? knight : null;
        return (Present(state.ArenaFirst), Present(state.ArenaSecond));
    }

    const int AllTrainingRanks = 15;
    internal int ArenaRanks => AllTrainingRanks & ~state.ExcludedArenaRanks;

    internal bool SetArenaRanks(int ranks)
    {
        if (BuildingType != Type.TrainingArena || !IsDone || IsBurning || ranks is < 0 or > AllTrainingRanks)
            return false;
        state.ExcludedArenaRanks = (byte)(AllTrainingRanks ^ ranks);
        if (Game.RulesV33 && ranks == 0 && state.ArenaFirst != 0 && !ArenaDuelActive)
        {
            Game.GetSerf(state.ArenaFirst)?.RecallArenaKnight(Index);
            Game.GetSerf(state.ArenaSecond)?.RecallArenaKnight(Index);
            state.ArenaFirst = state.ArenaSecond = 0;
        }
        return true;
    }

    // Count actual defenders, never replacements or trainees still on the road.
    internal bool HasTrainingReserve => IsMilitary() && IsDone && !IsBurning &&
        ArenaReservedKnights == 0 && AvailablePatrolKnights > TrainingReserve;

    internal bool CanSupplyTraining()
    {
        if (!HasTrainingReserve || Game.GetPlayer(Player).FightingAtGate(Position)) return false;
        for (uint id = FirstKnight; id != 0 && Game.GetSerf(id) is { } knight; id = knight.NextKnight)
            if (knight.Player == Player && knight.CanTrainInArena) return true;
        return false;
    }

    int TrainingReserve => BuildingType == Type.Castle || ThreatLevel == Front ? 2 : 1;

    List<Serf> ArenaCandidates(int ranks)
    {
        var map = Game.Map;
        if (!IsMilitary() || !IsDone || IsBurning || !HasKnight() ||
            map.HasSerf(Position) || map.HasSerf(map.MoveDownRight(Position)))
            return null;

        // The reservation covers both journeys as well as the duel. All
        // arenas share it, even when the post gets a reinforcement meanwhile.
        if (Game.RulesV33 && (!HasTrainingReserve || Game.GetPlayer(Player).FightingAtGate(Position)))
            return null;

        List<Serf> candidates = null;
        int present = 0;
        for (uint index = FirstKnight; index != 0;)
        {
            var knight = Game.GetSerf(index);
            if (knight == null)
                break;

            ++present;
            if (knight.Player == Player && knight.CanTrainInArena &&
                (ranks & (1 << (knight.SerfType - Serf.Type.Knight0))) != 0)
                (candidates ??= new List<Serf>()).Add(knight);

            index = knight.NextKnight;
        }
        // One knight always stays, as for a patrol: an empty post falls without a fight (E5).
        if ((Game.RulesV33 || Game.GetPlayer(Player).UsesArenaStrategy) &&
            (present <= TrainingReserve || ArenaReservedKnights != 0)) return null;
        return present > 1 ? candidates : null;
    }

    Serf SendArenaKnight(Serf selected, Building arena)
    {
        uint first = FirstKnight;
        var knight = Game.GetSerf(first).ExtractKnightFromList(selected.Index, ref first);
        state.FirstKnight = (ushort)first;
        ++state.ArenaReserved;
        if (Game.RulesV33) state.LastArenaDeparture = Game.SimulationTicks;

        if (BuildingType == Type.Castle)
            Game.GetPlayer(Player).DecreaseCastleKnights();
        else
        {
            --state.Stock[0].Available;
            ++state.Stock[0].Requested;
        }

        knight.StartArenaVisit(this, arena);
        return knight;
    }

    internal void FinishArenaReservation(Serf knight)
    {
        if (state.ArenaReserved == 0)
            return;

        --state.ArenaReserved;
        if (knight == null)
        {
            if (BuildingType != Type.Castle)
                DecreaseRequested(0);
            return;
        }

        if (BuildingType == Type.Castle)
            Game.GetPlayer(Player).IncreaseCastleKnights(fulfillRequest: false);

        knight.ReturnToArenaGarrison(this, FirstKnight);
        if (BuildingType == Type.Castle) FirstKnight = knight.Index;
        else RequestedKnightArrived(knight.Index);
    }

    internal void ClearArenaReservations()
    {
        while (state.ArenaReserved != 0)
            FinishArenaReservation(null);
    }

    void UpdateTrainingArena()
    {
        if (state.ArenaFirst != 0)
        {
            var first = Game.GetSerf(state.ArenaFirst);
            var second = Game.GetSerf(state.ArenaSecond);
            if (first?.IsBookedForArena(Index) != true || second?.IsBookedForArena(Index) != true)
            {
                first?.RecallArenaKnight(Index);
                second?.RecallArenaKnight(Index);
            }
            else
            {
                if (!first.IsInsideTrainingArena || !second.IsInsideTrainingArena)
                    return;

                if (state.ArenaRoundEnds == 0)
                    state.ArenaRoundEnds = Game.GameTime + ArenaDuelSeconds(first.SerfType, second.SerfType);

                if (Game.GameTime < state.ArenaRoundEnds)
                    return;

                int firstStrength = 1 << (first.SerfType - Serf.Type.Knight0);
                int secondStrength = 1 << (second.SerfType - Serf.Type.Knight0);
                var winner = Game.RandomInt() % (firstStrength + secondStrength) < firstStrength ? first : second;
                winner.PromoteAfterArenaDuel();
                if (AIStates.AIMatchStats.Of(Game) is { } stats) stats.For(Player).ArenaPromotions++;
                // The loser learns too: from rule 56 on every second one also rises.
                if (Game.RulesV56 && Game.RandomInt() % 2 == 0)
                {
                    (winner == first ? second : first).PromoteAfterArenaDuel();
                    if (AIStates.AIMatchStats.Of(Game) is { } both) both.For(Player).ArenaPromotions++;
                }
                first.RecallArenaKnight(Index);
                second.RecallArenaKnight(Index);
            }

            state.ArenaFirst = state.ArenaSecond = state.ArenaRoundEnds = 0;
        }
        else if (Game.ConstTick % 32 != Index % 32)
            return;

        if (ArenaRanks == 0 || Game.GetFlag(FlagIndex) is not { LandPaths: > 0 } entrance)
            return;

        var owner = Game.GetPlayer(Player);
        if (owner.UsesArenaStrategy && (owner.EmergencyProgramActive || !owner.HasCastle ||
            owner.FightingAtGate(owner.CastlePosition) ||
            (owner.UsesCastleStrategy && Game.StandingCastle(owner)?.DefensivePatrolActive != false))) return;

        var candidates = new List<(Building Building, List<Serf> Knights)>();
        List<Flag> alternatives = null;
        FlagSearch.Single(entrance, (flag, _) =>
        {
            if (flag.Building is not { } building || building.Player != Player) return false;
            if (building != this && building is { BuildingType: Type.TrainingArena, IsDone: true,
                IsBurning: false, ArenaParticipantCount: 0 } && building.ArenaRanks == ArenaRanks)
                (alternatives ??= new()).Add(flag);
            else if (building.ArenaCandidates(ArenaRanks) is { } knights)
                candidates.Add((building, knights));
            return false;
        }, land: true, transporter: false, null);

        if (candidates.Count < 2)
            return;

        // Earlier AI games only considered the four nearest eligible posts.
        if (!Game.RulesV33 && owner.UsesArenaStrategy && candidates.Count > 4)
            candidates.RemoveRange(4, candidates.Count - 4);
        // Start at a random eligible post to break ties. Give each post a
        // turn before repeating one, across all arenas on this road network.
        int PickPost(int skip = -1)
        {
            int pick = Game.RandomInt() % (candidates.Count - (skip < 0 ? 0 : 1));
            if (skip >= 0 && pick >= skip) ++pick;
            if (!Game.RulesV33) return pick;
            int start = pick;
            for (int i = 1; i < candidates.Count; ++i)
            {
                int next = (start + i) % candidates.Count;
                if (next != skip && candidates[next].Building.LastArenaDeparture < candidates[pick].Building.LastArenaDeparture)
                    pick = next;
            }
            return pick;
        }
        int firstIndex = PickPost();
        int secondIndex = PickPost(firstIndex);

        var firstGroup = candidates[firstIndex];
        var secondGroup = candidates[secondIndex];
        // Draw the two posts as before. Choose a shared destination before
        // either knight leaves, so no other arena can book half of this pair.
        var arena = alternatives == null ? this :
            ChooseArena(entrance, alternatives, firstGroup.Building, secondGroup.Building);
        arena.state.ArenaFirst = firstGroup.Building.SendArenaKnight(firstGroup.Knights[Game.RandomInt() % firstGroup.Knights.Count], arena).Index;
        arena.state.ArenaSecond = secondGroup.Building.SendArenaKnight(secondGroup.Knights[Game.RandomInt() % secondGroup.Knights.Count], arena).Index;
    }

    Building ChooseArena(Flag entrance, List<Flag> alternatives, Building first, Building second)
    {
        // Roads have symmetric costs, including grades. Reuse one search per
        // home for this draw only. The next pair may face a different network.
        var a = new Pathfinder.RoadSearch(Game.Map, Game.GetFlag(first.FlagIndex), landOnly: true, fixedBudget: true);
        var b = new Pathfinder.RoadSearch(Game.Map, Game.GetFlag(second.FlagIndex), landOnly: true, fixedBudget: true);
        alternatives.Add(entrance);
        var choices = new List<(Building Arena, long Cost)>(alternatives.Count);
        long best = long.MaxValue;
        foreach (var flag in alternatives)
        {
            uint left = a.Cost(flag), right = b.Cost(flag);
            // All candidates passed the land connectivity check. If the
            // fixed search budget runs out, give every arena equal odds.
            if (left == uint.MaxValue || right == uint.MaxValue)
                return alternatives[Game.RandomInt() % alternatives.Count].Building;
            long cost = Math.Max(1, (long)left + right);
            best = Math.Min(best, cost);
            choices.Add((flag.Building, cost));
        }
        // Equal trips get equal odds. Even a very long trip retains a quarter
        // of the shortest trip's weight, so distant arenas still see use.
        long Weight(long cost) => 256 + 768 * best / cost;
        long total = 0;
        foreach (var choice in choices) total += Weight(choice.Cost);
        long draw = Game.RandomInt() * total / 65536;
        foreach (var choice in choices)
        {
            draw -= Weight(choice.Cost);
            if (draw < 0) return choice.Arena;
        }
        return this;
    }

    internal bool TryGetSparringSide(uint knight, out bool first)
    {
        first = knight == state.ArenaFirst;
        return ArenaDuelActive && (first || knight == state.ArenaSecond);
    }

    void ReadArenaState(SaveReaderText reader)
    {
        if (reader.HasValue("arena.ranks"))
            state.ExcludedArenaRanks = (byte)(AllTrainingRanks & ~reader.Value("arena.ranks").ReadUInt());
        if (reader.HasValue("arena.departure"))
            state.LastArenaDeparture = reader.Value("arena.departure").ReadUInt();
        if (reader.HasValue("arena.reserved"))
            state.ArenaReserved = reader.Value("arena.reserved").ReadUInt();
        if (reader.HasValue("arena.first"))
        {
            state.ArenaFirst = reader.Value("arena.first").ReadUInt();
            state.ArenaSecond = reader.Value("arena.second").ReadUInt();
            state.ArenaRoundEnds = reader.Value("arena.ends").ReadUInt();
        }
    }

    void WriteArenaState(SaveWriterText writer)
    {
        if (ArenaRanks != AllTrainingRanks)
            writer.Value("arena.ranks").Write((uint)ArenaRanks);
        if (state.LastArenaDeparture != 0)
            writer.Value("arena.departure").Write(state.LastArenaDeparture);
        if (state.ArenaReserved != 0)
            writer.Value("arena.reserved").Write(state.ArenaReserved);
        if (state.ArenaFirst != 0)
        {
            writer.Value("arena.first").Write(state.ArenaFirst);
            writer.Value("arena.second").Write(state.ArenaSecond);
            writer.Value("arena.ends").Write(state.ArenaRoundEnds);
        }
    }
}

internal partial class Serf
{
    internal const int ArenaSparringMoveTicks = 52;
    internal const int ArenaPromotionTicks = 2 * Global.TICKS_PER_SEC;
    static readonly byte[] ArenaSparringMoves = [26, 49, 93, 41, 59, 102];

    internal bool TryGetArenaSparringPose(out int animation, out int moveTick, out int offsetX)
    {
        animation = moveTick = offsetX = 0;
        if (state.ArenaStage != ArenaStage.WaitingForDuel ||
            ArenaTarget == null || !ArenaTarget.TryGetSparringSide(Index, out bool first))
            return false;

        int phase = (int)(Game.SimulationTicks % (uint)(ArenaSparringMoves.Length * ArenaSparringMoveTicks));
        int move = ArenaSparringMoves[phase / ArenaSparringMoveTicks];
        animation = first ? 146 + (move >> 4) : 156 + (move & 15);
        moveTick = phase % ArenaSparringMoveTicks;
        // The original fight frames already place the two fighters on opposite sides.
        offsetX = first ? -1 : 1;
        return true;
    }

    internal int ArenaPromotionAge =>
        state.ArenaPromotionUntil > Game.SimulationTicks
            ? ArenaPromotionTicks - (int)(state.ArenaPromotionUntil - Game.SimulationTicks)
            : -1;

    internal void PromoteAfterArenaDuel()
    {
        SerfType++;
        state.ArenaPromotionUntil = Game.SimulationTicks + ArenaPromotionTicks;
    }

    internal bool CanTrainInArena => SerfType is >= Type.Knight0 and < Type.Knight4 && state.ArenaStage == ArenaStage.None &&
        SerfState is State.DefendingHut or State.DefendingTower or State.DefendingFortress or State.DefendingCastle;
    internal bool IsInsideTrainingArena => state.ArenaStage is ArenaStage.WaitingForDuel or ArenaStage.LeavingArena;
    internal bool IsBookedForArena(uint arena) => state.ArenaTarget == arena && IsKnight &&
        state.ArenaStage is ArenaStage.Outbound or ArenaStage.EnteringArena or ArenaStage.WaitingForDuel;

    // A promoted veteran can be elite on the way home. Keep the reservation,
    // but the arena badge belongs only to a knight still assigned to train.
    internal bool TrainingAwayFrom(Building home) => IsBookedForArena(state.ArenaTarget) &&
        state.ArenaHome == home.Index && Player == home.Player && IsKnight;

    Building ArenaHome => Game.GetBuilding(state.ArenaHome) is { IsDone: true, IsBurning: false } home &&
        home.Player == Player && home.IsMilitary() ? home : null;
    Building ArenaTarget => Game.GetBuilding(state.ArenaTarget) is
        { BuildingType: Building.Type.TrainingArena, IsDone: true, IsBurning: false } arena &&
        arena.Player == Player ? arena : null;

    internal void StartArenaVisit(Building home, Building arena)
    {
        state.ArenaHome = home.Index;
        state.ArenaTarget = arena.Index;
        state.ArenaStage = ArenaStage.Outbound;
        LeaveForVisit(arena.FlagIndex);
    }

    void LeaveForVisit(uint flagIndex)
    {
        state.Tick = Game.Tick;
        Counter = 0;
        LeaveBuilding(false);
        stateData.LeavingBuilding.FieldB = -2;
        stateData.LeavingBuilding.Destination = flagIndex;
        stateData.LeavingBuilding.Direction = (int)Direction.UpLeft;
        stateData.LeavingBuilding.NextState = State.Walking;
    }

    internal void RecallArenaKnight(uint arena)
    {
        if (!IsBookedForArena(arena))
            return;

        if (IsInsideTrainingArena || SerfState == State.EnteringBuilding)
        {
            state.ArenaStage = ArenaStage.LeavingArena;
            return;
        }

        BeginArenaReturn();
    }

    void BeginArenaReturn()
    {
        if (ArenaHome is not { } home)
        {
            ReleaseArenaGarrison();
            if (SerfState == State.LeavingBuilding)
                stateData.LeavingBuilding.Destination = 0;
            else
                FindInventory();
            return;
        }

        state.ArenaStage = ArenaStage.Returning;
        if (SerfState == State.LeavingBuilding)
            stateData.LeavingBuilding.Destination = home.FlagIndex;
        else if (SerfState == State.Walking)
        {
            stateData.Walking.Destination = home.FlagIndex;
            stateData.Walking.Direction1 = -2;
        }
        else
            StartArenaReturnOnFoot();
    }

    void StartArenaReturnOnFoot()
    {
        SetState(State.Walking);
        state.ArenaStage = ArenaStage.ReturningOnFoot;
        stateData.Walking.Direction = 0;
        stateData.Walking.Direction1 = -2;
        state.Tick = Game.Tick;
        Counter = 0;
    }

    void AdvanceVisitReturnOnFoot(Building home, bool arena)
    {
        AdvanceCarrierWalkingTime();
        if (Counter >= 0)
            return;

        var entrance = Game.GetFlag(home.FlagIndex);
        if (entrance == null)
        {
            Counter = 64;
            return;
        }

        var reachable = new HashSet<uint>();
        FlagSearch.Single(entrance, (flag, _) => { reachable.Add(flag.Position); return false; },
            land: true, transporter: false, null);
        if (reachable.Contains(Position))
        {
            if (arena) state.ArenaStage = ArenaStage.Returning;
            else state.TavernStage = TavernStage.Returning;
            stateData.Walking.Destination = entrance.Index;
            stateData.Walking.Direction = 0;
            return;
        }

        // A removed road can leave the entire home network far across the map.
        // Use a shortest walk to any reachable flag, including after a save/reload.
        if (TryFindLandStep(reachable.Contains, int.MaxValue, out var first))
        {
            Counter = 0;
            StartWalking(first, 32, true);
            return;
        }
        Counter = 4 * Global.TICKS_PER_SEC;
    }

    bool UpdateArenaDuty()
    {
        var stage = state.ArenaStage;
        if (stage == ArenaStage.None)
            return false;
        // Aboard a boat first land, then react to a lost post (as for the tavern).
        if (Game.TransportRulesV9 && OffRoadPassenger)
            return false;

        // A real interception takes priority over training. Cancel the pairing
        // but hold the home slot until the knight returns or dies. In particular
        // never replace a live duel's state data with a walking destination.
        if (SerfState is State.KnightEngageAttackingFree or State.KnightEngageAttackingFreeJoin
            or State.KnightPrepareAttackingFree or State.KnightAttackingFree
            or State.KnightAttackingVictoryFree or State.KnightAttackingFreeWait)
        {
            state.ArenaStage = ArenaStage.Returning;
            return false;
        }

        if (stage == ArenaStage.Outbound && (ArenaTarget == null || ArenaHome == null ||
            SerfState is not (State.Walking or State.LeavingBuilding)))
            BeginArenaReturn();
        else if (stage == ArenaStage.EnteringArena && SerfState != State.EnteringBuilding)
        {
            if (Game.Map.HasBuilding(Position))
                state.ArenaStage = ArenaStage.LeavingArena;
            else
                BeginArenaReturn();
        }
        else if (stage == ArenaStage.WaitingForDuel)
        {
            if (ArenaTarget == null || ArenaHome == null)
                state.ArenaStage = ArenaStage.LeavingArena;
            else
                return true;
        }
        else if (stage == ArenaStage.EnteringHome && SerfState != State.EnteringBuilding)
            BeginArenaReturn();
        else if (stage is ArenaStage.Returning or ArenaStage.ReturningOnFoot && ArenaHome == null)
            BeginArenaReturn();

        switch (state.ArenaStage)
        {
            case ArenaStage.LeavingArena:
                if (SerfState == State.EnteringBuilding)
                {
                    AdvanceCarrierWalkingTime();
                    if (Counter >= 0)
                        return true;

                    SetState(State.Walking);
                }

                var map = Game.Map;
                if (map.GetSerfIndex(Position) == Index)
                    map.SetSerfIndex(Position, 0);
                if (map.HasSerf(Position) || map.HasSerf(map.MoveDownRight(Position)))
                    return true;

                uint target = ArenaHome?.FlagIndex ?? 0;
                if (target == 0)
                    ReleaseArenaGarrison();
                else
                    state.ArenaStage = ArenaStage.Returning;
                LeaveForVisit(target);
                return true;
            case ArenaStage.Returning:
                if (SerfState != State.Walking && SerfState != State.LeavingBuilding)
                    StartArenaReturnOnFoot();
                break;
            case ArenaStage.ReturningOnFoot:
                AdvanceVisitReturnOnFoot(ArenaHome, arena: true);
                return true;
        }

        return false;
    }

    bool HandleArenaDestination()
    {
        bool goingHome = state.ArenaStage == ArenaStage.Returning;
        if (!goingHome && state.ArenaStage != ArenaStage.Outbound)
            return false;

        var building = goingHome ? ArenaHome : ArenaTarget;
        if (building == null || Game.Map.MoveDownRight(building.Position) != Position)
            BeginArenaReturn();
        else if (Game.Map.HasSerf(building.Position))
        {
            Animation = 85;
            Counter = 16;
        }
        else
        {
            state.ArenaStage = goingHome ? ArenaStage.EnteringHome : ArenaStage.EnteringArena;
            EnterBuilding(-1, false);
        }
        return true;
    }

    bool HandleArenaRouteLost()
    {
        if (state.ArenaStage == ArenaStage.Outbound)
        {
            BeginArenaReturn();
            return true;
        }
        if (state.ArenaStage != ArenaStage.Returning)
            return false;

        StartArenaReturnOnFoot();
        return true;
    }

    bool FinishArenaEntry()
    {
        if (state.ArenaStage is not (ArenaStage.EnteringArena or ArenaStage.EnteringHome))
            return false;

        Game.Map.SetSerfIndex(Position, 0);
        if (state.ArenaStage == ArenaStage.EnteringArena && ArenaTarget?.Position == Position)
        {
            state.ArenaStage = ArenaStage.WaitingForDuel;
            SetState(State.Walking);
            return true;
        }

        if (state.ArenaStage == ArenaStage.EnteringHome && ArenaHome is { } home && home.Position == Position)
        {
            home.FinishArenaReservation(this);
            ClearArenaVisit();
            return true;
        }

        state.ArenaStage = ArenaStage.LeavingArena;
        SetState(State.Walking);
        return true;
    }

    internal void ReturnToArenaGarrison(Building home, uint firstKnight)
    {
        SetState(home.BuildingType switch
        {
            Building.Type.Hut => State.DefendingHut,
            Building.Type.Tower => State.DefendingTower,
            Building.Type.Fortress => State.DefendingFortress,
            _ => State.DefendingCastle
        });
        stateData.Defending.NextKnight = firstKnight;
        Counter = 6000;
    }

    internal void ReleaseArenaGarrison()
    {
        if (state.ArenaStage == ArenaStage.None)
            return;

        if (Game.GetBuilding(state.ArenaHome) is { } home && home.Player == Player)
            home.FinishArenaReservation(null);

        ClearArenaVisit();
    }

    void ClearArenaVisit()
    {
        state.ArenaStage = ArenaStage.None;
        state.ArenaHome = state.ArenaTarget = 0;
    }

    void ReadArenaVisit(SaveReaderText reader)
    {
        if (reader.HasValue("arena.promotion_until"))
            state.ArenaPromotionUntil = reader.Value("arena.promotion_until").ReadUInt();

        if (!reader.HasValue("arena.stage"))
            return;

        state.ArenaStage = (ArenaStage)reader.Value("arena.stage").ReadUInt();
        state.ArenaHome = reader.Value("arena.home").ReadUInt();
        state.ArenaTarget = reader.Value("arena.target").ReadUInt();
    }

    void WriteArenaVisit(SaveWriterText writer)
    {
        if (ArenaPromotionAge >= 0)
            writer.Value("arena.promotion_until").Write(state.ArenaPromotionUntil);

        if (state.ArenaStage == ArenaStage.None)
            return;

        writer.Value("arena.stage").Write((uint)state.ArenaStage);
        writer.Value("arena.home").Write(state.ArenaHome);
        writer.Value("arena.target").Write(state.ArenaTarget);
    }
}
