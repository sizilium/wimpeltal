using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;
using Site = Wimpeltal.Building.Type;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    const uint WorkshopStart = 52000;
    const int WorkshopVariants = 3;
    static int PourVariant(Serf worker) =>
        ((int)(worker.Index % WorkshopVariants) + (Math.Max(0, worker.Counter) >> 7)) % WorkshopVariants;
    readonly record struct Detail(uint Frame, int X, int Y, int Width, int Height);
    readonly Dictionary<Site, Detail[]> workshops = new();
    readonly Dictionary<int, Detail> terraces = new();

    (uint Frame, int X, int Y, int Width, int Height) arenaGate;
    (uint Frame, int X, int Y, int Width, int Height) IBuildingMotion.ArenaGate => arenaGate;

    async Task AddWorkshops(TextureAtlasManager atlas, Func<Task> pause)
    {
        uint index = WorkshopStart;
        Detail Pack(byte[] data)
        {
            int x = data[0], y = data[1], w = data[2], h = data[3];
            if (w == 0 || h == 0) return default;
            var art = new Art(w, h);
            art.ApplyPainting(0, 0, 4 * w, 4 * h, data[4..], null, false, false, 4);
            if (compactAtlas) art.CompactFrame(doubleSlot: false);
            atlas.AddSprite(Layer.Objects, index, art);
            return new Detail(index++, x, y, w, h);
        }

        for (int side = 0; side < 2; side++)
        foreach (var gesture in Enum.GetValues<TavernScene.Action>())
        for (int i = 0; i < TavernScene.Steps; i++)
            gestures[side, (int)gesture, i] = Pack(BrowserInterop.WorkshopPixels("Guest", 20, 20, i,
                TavernScene.Steps, 2 * (int)gesture + side));

        foreach (var type in Enum.GetValues<Site>())
        {
            if (!Building.IsAvailable(type)) continue;
            await pause();
            int steps = type == Site.Sawmill ? 74 : 24;
            uint sprite = RenderBuilding.MapBuildingSprite[(int)type];
            var building = BuildingArt((int)sprite);
            if (type == Site.Tavern)
            {
                workshops[type] = [Pack(BrowserInterop.WorkshopPixels("Tavern", (int)building.Width, (int)building.Height, 0, 1, 0))];
                // The landmark inns have their doors elsewhere. Paint the same
                // two tables for them, spaced to stand on either side.
                for (int cell = 0; cell < CampaignProject.Count; cell++)
                {
                    if (GameInfo.Project(cell + 4)?.Monuments().FirstOrDefault(m => m.Cell == cell)?.Type != Site.Tavern) continue;
                    var facade = MonumentFacade.For(cell);
                    int shift = facade.TerraceLeft - 11;
                    var set = Pack(BrowserInterop.WorkshopPixels("Tavern", facade.Width - shift, facade.Height, 0, 1, 0));
                    terraces[cell] = set with { X = set.X + shift };
                }
                continue;
            }
            if (type == Site.TrainingArena)
            {
                var gate = Pack(BrowserInterop.WorkshopPixels("ArenaGate", (int)building.Width, (int)building.Height, 0, 1, 0));
                arenaGate = (gate.Frame, gate.X, gate.Y, gate.Width, gate.Height);
            }
            var frames = new Detail[steps * WorkshopVariants];
            for (int i = 0; i < frames.Length; i++)
            {
                // Only store the changed rectangle. Never duplicate a full
                // facade or issue Canvas calls during a game frame.
                byte[] data = BrowserInterop.WorkshopPixels(type.ToString(), (int)building.Width,
                    (int)building.Height, i % steps, steps, i / steps);
                if (data.Length == 0) break;
                frames[i] = Pack(data);
            }
            if (frames.Any(f => f.Frame != 0)) workshops[type] = frames;
        }
    }

    (uint Frame, int X, int Y, int Width, int Height) IBuildingMotion.Workshop(Building site)
    {
        if (!workshops.TryGetValue(site.BuildingType, out var sequence)) return default;
        if (site.BuildingType == Site.Tavern)
        {
            var table = site.Monument is { } project ? terraces[project.Cell] : sequence[0];
            return (table.Frame, table.X, table.Y + 3, table.Width, table.Height);
        }
        var worker = site.AssignedWorker ?? site.Game.GetSerfAtPosition(site.Position);
        var state = worker?.SerfState;
        bool active = site.BuildingType switch
        {
            Site.Sawmill => state == Serf.State.Sawing && worker.Animation == 124 &&
                site.Game.Map.GetSerfIndex(site.Position) == worker.Index,
            Site.PigFarm => site.GetResourceCountInStock(1) > 0,
            Site.Mill or Site.Brewery => site.IsActive,
            Site.Baker => site.IsActive || state == Serf.State.Baking && worker.Animation == 138 && worker.Counter > 0,
            Site.WeaponSmith or Site.GoldSmelter or Site.SteelSmelter => site.IsActive,
            Site.StoneMine or Site.CoalMine or Site.IronMine or Site.GoldMine =>
                RenderBuilding.MineRunning(site, worker),
            Site.Butcher => state == Serf.State.Butchering && worker.Animation == 140 && worker.Counter >= 0 &&
                site.Game.Map.GetSerfIndex(site.Position) == worker.Index,
            Site.Hut or Site.Tower or Site.Fortress => site.HasKnight(),
            Site.TrainingArena => site.ArenaDuelActive,
            Site.Castle or Site.Stock => site.HasInventory(),
            Site.Residence => site.AssignedRoadCarrier != null,
            _ => site.HasSerf
        };
        if (!active) return default;
        int count = sequence.Length / WorkshopVariants;
        uint ticks = site.Game.SimulationTicks;
        uint step = ticks / 10 + site.Position;
        int phase = (int)(step % count);
        int variation = (int)(step / count % WorkshopVariants);
        if (site.BuildingType == Site.Sawmill)
        {
            int elapsed = Math.Clamp(worker.AnimationDuration - 1 - worker.Counter, 0, worker.AnimationDuration - 1);
            phase = elapsed * count / worker.AnimationDuration;
            variation = (int)(site.Index % WorkshopVariants);
        }
        if (state == Serf.State.Smelting && worker.Animation is 129 or 130)
        {
            // One complete pour per eight hand poses, including at higher speeds.
            phase = (127 - (worker.Counter & 127)) * count / 128;
            variation = PourVariant(worker);
        }
        var f = sequence[variation * count + phase];
        return (f.Frame, f.X, f.Y, f.Width, f.Height);
    }
}

internal static partial class BrowserInterop
{
    [JSImport("workshopPixels", Module)]
    internal static partial byte[] WorkshopPixels(string name, int width, int height, int step, int steps, int variant);
}
