using System;
using System.Collections.Generic;

namespace Wimpeltal.UI;

internal partial class PopupBox
{
    internal static void AppendTrainees(Building home, List<int> roster)
    {
        if (home.ArenaReservedKnights == 0) return;
        int start = roster.Count;
        foreach (var knight in home.Game.GetPlayerSerfs(home.Game.GetPlayer(home.Player)))
        {
            if (!knight.TrainingAwayFrom(home)) continue;
            roster.Add(KnightPortrait(knight));
            if (roster.Count - start == home.ArenaReservedKnights) break;
        }
        roster[2] = roster.Count - start;
    }

    static int SurveyLevel(uint estimate) => estimate switch
    {
        0 => 0, < 100 => 1, < 180 => 2, < 240 => 3, < 300 => 4,
        < 400 => 5, < 500 => 6, < 600 => 7, < 800 => 8, _ => 9
    };

    internal static int[] SurveyLevels(Game game, uint position)
    {
        uint[] estimates = new uint[5];
        game.PrepareGroundAnalysis(position, estimates);
        return [SurveyLevel(2 * estimates[(int)Map.Minerals.Gold]),
            SurveyLevel(estimates[(int)Map.Minerals.Iron]), SurveyLevel(estimates[(int)Map.Minerals.Coal]),
            SurveyLevel(2 * estimates[(int)Map.Minerals.Stone])];
    }

    Flag SelectedSiteFlag()
    {
        var player = interf.Player;
        var flag = player.SelectedObjectIndex == 0 ? null : interf.Game.GetFlag(player.SelectedObjectIndex);
        if (flag != null && flag.Player == player.Index &&
            interf.Game.GetFlagAtPosition(interf.MapCursorPosition) == flag)
            return flag;
        interf.ClosePopup();
        return null;
    }

    Building AttackTarget()
    {
        var player = interf.Player;
        var target = player.BuildingToAttack <= 0 ? null : interf.Game.GetBuilding((uint)player.BuildingToAttack);
        if (target != null && !interf.Game.AreAllies(target.Player, player.Index) && !target.IsBurning &&
            (target.IsColonySite || target.IsOpenHarbour || target.IsDone && target.IsActive && target.IsMilitary() && target.ThreatLevel == Building.Front))
            return target;
        interf.ClosePopup();
        return null;
    }

    Building ArcherPost()
    {
        if (!Enabled || !interf.Game.BowRules || ExternalMenu is not ("local-stocks" or "defenders"))
            return null;
        var player = interf.Player;
        var post = interf.Game.GetBuilding(player.SelectedObjectIndex);
        if (post == null || post.IsBurning || !post.IsDone || post.Player != player.Index)
            return null;
        return Box switch
        {
            Type.CastleResources when post.BuildingType == Building.Type.Castle && SelectedInventory() != null => post,
            Type.Defenders when post.BuildingType is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress => post,
            _ => null
        };
    }

    // Permissions and per-good masks. Each store controls its own requests to share.
    int[] StoreData()
    {
        if (SelectedInventory() is not { } store) return [];
        bool share = CanManageStore(store) && interf.Game.CanShareGoods(store);
        return [CanBlockGoods(store) ? 1 : 0, (int)store.Blocked, share ? 1 : 0, share ? (int)store.Shared : 0];
    }

    bool CanManageStore(Inventory store) => store.Player == interf.Player.Index && interf.Game.StoreRules &&
        interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player);

    bool CanBlockGoods(Inventory store) => CanManageStore(store) &&
        (store.Blocked != 0 || interf.Game.Unlocked(Game.Lessons.BlockGoods));

    bool BlockGood(int good, int mode) => SelectedInventory() is { } store && CanManageStore(store) &&
        good is >= 0 and < 32 && Inventory.CanBlock((Resource.Type)good) && mode is >= 0 and <= 2 &&
        (mode == 2 ? interf.Game.CanShareGoods(store) : mode == 0 || CanBlockGoods(store)) &&
        (interf.Game.Online?.Queue(34, store.Index, (uint)good, (uint)mode) ??
         interf.Game.SetGoodMode(store, (Resource.Type)good, mode));

    int[] ArcherData()
    {
        var post = ArcherPost();
        if (post == null) return [];
        var color = interf.Player.Color;
        bool editable = interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player);
        var result = new List<int> { (int)post.Index, !editable ? 0 : post.CanCancelBowTower ? 2 : 1, post.BowProgress, post.BowCapacity,
            post.BowGuardEnabled ? post.BowTrainingSeconds : 0, color.Red, color.Green, color.Blue, post.ArrowBundles, post.BowBurnSeconds,
            post.BowStock, post.BowDeliveries, post.ArrowDeliveries, post.BowPlanks, post.BowStones };
        if (post.BowProgress is >= 0 and < 100)
            result.AddRange([post.MissingBowPlanks, post.MissingBowStones,
                (int)post.GetRequested(Resource.Type.Plank), (int)post.GetRequested(Resource.Type.Stone), post.BowBuilderStatus,
                editable && MayPrioritize(post) ? (post.ConstructionPriority ? 1 : 0) : -1]);
        foreach (var unit in post.Archers)
            result.AddRange([unit.Rank, unit.Ammo, unit.ReloadSeconds, unit.Aboard ? 1 : unit.Returning ? 2 : !unit.Away ? 0 : unit.Position == post.Position ? 3 : 1, unit.SupportPercent]);
        return result.ToArray();
    }

    bool ArcherOrder(int index, int order)
    {
        var post = ArcherPost();
        if (post == null || post.Index != index || interf.AccessRights != Viewer.Access.Player ||
            !interf.Game.TakesOrders(interf.Player)) return false;
        if (interf.Game.Online is { } online)
        {
            // Older rooms require a complete kit before queuing the order.
            bool valid = order switch
            {
                0 => post.CanBuildBowTower,
                1 => post.CanTrainBow,
                2 => true,
                3 => post.CanCancelBowTower,
                _ => false
            };
            return valid && online.Queue(29, post.Index, post.Position, (uint)order);
        }
        return order switch
        {
            0 => post.TryBuildBowTower(),
            1 => post.TryTrainBow(),
            2 => post.TryRecallArchers(),
            3 => post.CancelBowTower(),
            _ => false
        };
    }

    readonly Dictionary<Bowman, bool> escortChoices = new();

    int[] SiteData()
    {
        var player = interf.Player;
        bool editable = interf.AccessRights == Viewer.Access.Player;
        switch (Box)
        {
            case Type.StartAttack:
                if (sortieTarget != null) return SortiePlan();
                var target = AttackTarget();
                if (target == null) return [];
                int kind = target.BuildingType switch
                {
                    Building.Type.Hut => 0, Building.Type.Tower => 1, Building.Type.Fortress => 2, Building.Type.Harbour => 5, _ => 3
                };
                var plan = new List<int> { kind, player.TotalKnightsAttacking, Math.Min(player.MaxAttackingKnights, 100),
                    editable ? 1 : 0, player.Color.Red, player.Color.Green, player.Color.Blue };
                if (interf.Game.RulesV56)
                {
                    plan.Add(-1);
                    foreach (var slot in player.EscortPlan(escortChoices))
                    {
                        plan.Add(slot.Archer.Rank);
                        plan.Add(slot.Archer.Ammo);
                        plan.Add((int)slot.Id);
                        plan.Add(slot.Selected ? 1 : 0);
                    }
                }
                else foreach (var bow in player.AttackSupport())
                {
                    plan.Add(bow.Rank);
                    plan.Add(bow.Ammo);
                }
                return plan.ToArray();
            case Type.TransportInfo:
                var flag = SelectedSiteFlag();
                if (flag == null) return [];
                // Road orders also end with the own castle (Game.TakesOrders).
                bool roadOrders = editable && interf.Game.TakesOrders(player);
                var roads = new List<int> { roadOrders ? 1 : 0, roadOrders && flag.CanMergeNearbyPaths() ? 1 : 0,
                    roadOrders && interf.Game.CanDepot(player, flag.Position) ? 1 : 0 };
                for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++)
                {
                    var resource = flag.GetResourceAtSlot(i);
                    if (Resource.Goods.IsRoadGood(resource)) roads.Add((int)resource);
                }
                return roads.ToArray();
            case Type.ResourceDirections:
                var inventory = SelectedInventory();
                if (inventory == null) return [];
                return [(int)inventory.ResourceMode, (int)inventory.SerfMode, editable ? 1 : 0];
            case Type.CastleResources:
                if (SelectedInventory() == null ||
                    interf.Game.GetBuilding(player.SelectedObjectIndex) is not { BuildingType: Building.Type.Castle } building)
                    return [];
                int[] guard = [(int)player.CastleKnightsWanted, editable ? 1 : 0,
                    (int)building.ArenaReservedKnights, Player.CastleGuardCapacity, 0, 0, 0, 0, 0];
                uint next = building.FirstKnight;
                for (int n = 0; next != 0 && n < 100; n++)
                {
                    var knight = interf.Game.GetSerf(next);
                    if (knight == null || knight.SerfType is < Serf.Type.Knight0 or > Serf.Type.Knight4) break;
                    guard[4 + (int)knight.SerfType - (int)Serf.Type.Knight0]++;
                    next = knight.NextKnight;
                }
                if (building.ArenaReservedKnights == 0) return guard;
                var roster = new List<int>(guard);
                AppendTrainees(building, roster);
                return roster.ToArray();
            default: return [];
        }
    }

    bool SetSiteValue(int index, int value)
    {
        if (!Enabled || Box != Type.StartAttack || interf.AccessRights != Viewer.Access.Player)
            return false;
        if (sortieTarget != null) return SetSortieValue(index, value);
        if (AttackTarget() == null) return false;
        if (index != 0)
        {
            if (!interf.Game.RulesV56 || value is not (0 or 1)) return false;
            var player = interf.Player;
            var candidates = player.EscortCandidates(out _);
            var chosen = candidates.Find(c => c.Id == index);
            if (chosen.Archer == null) return false;
            if (escortChoices.Count == 0)
                foreach (var slot in player.EscortPlan()) escortChoices[slot.Archer] = slot.Selected;
            // A lone knight can take one of the two archers in a fortress.
            if (chosen.GroupSize == 1 && value == 1)
                foreach (var slot in candidates)
                    if (slot.Archer.Home == chosen.Archer.Home) escortChoices[slot.Archer] = false;
            escortChoices[chosen.Archer] = value == 1;
            return true;
        }
        if (value <= 0 || value > Math.Min(100, interf.Player.MaxAttackingKnights)) return false;
        interf.Player.TotalKnightsAttacking = value;
        return true;
    }

    bool SiteAction(Action action)
    {
        if (!Enabled) return false;
        bool editable = interf.AccessRights == Viewer.Access.Player;
        if (Box == Type.StartAttack && sortieTarget != null && action == Action.StartAttack)
            return OrderSortie();
        bool allowed = action == Action.CloseBox || Box switch
        {
            Type.TransportInfo => editable && action == Action.MergePaths
                && SelectedSiteFlag()?.CanMergeNearbyPaths() == true,
            Type.ResourceDirections => (action == Action.ShowCastleResources ||
                editable && action is (Action.ResourceModeIn or Action.ResourceModeStop or Action.ResourceModeOut
                    or Action.SerfModeIn or Action.SerfModeStop or Action.SerfModeOut)) && SelectedInventory() != null,
            Type.StartAttack => editable && action == Action.StartAttack && AttackTarget() is { } target &&
                interf.Player.TotalKnightsAttacking is > 0 and <= 100 &&
                interf.Player.PrepareAttack(target.Position, interf.Player.TotalKnightsAttacking) &&
                interf.Player.TotalKnightsAttacking > 0,
            _ => false
        };
        if (allowed) HandleAction(action, 0, 0);
        return allowed;
    }
}
