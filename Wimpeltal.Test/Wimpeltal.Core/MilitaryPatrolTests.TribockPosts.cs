using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    // Follows every guard picture by picture, as RenderSerf does.
    sealed class EscortCamera(Game game, uint origin, int ticksPerPicture)
    {
        readonly SiegeEscorts escorts = new();
        readonly Dictionary<Serf, (Vector2 Feet, int Step)> last = new();
        readonly StreamWriter log = Environment.GetEnvironmentVariable("WIMPELTAL_ESCORT_TRACE") is { Length: > 0 } folder
            ? new(Path.Combine(folder, $"trace-{ticksPerPicture}.csv")) : null;
        internal float Fastest, Glide;
        internal int Pictures;
        internal string Worst = "";

        // His place on the road or in a duel, without the sidestep on a bend.
        Vector2 OnMap(Serf knight)
        {
            if (knight.SerfState is Serf.State.KnightAttackingFree or Serf.State.KnightDefendingFree)
                return new((knight.SerfState == Serf.State.KnightAttackingFree) == knight.DuelAttackerRight ? 7 : -7, 0);
            if (DuelPose.Transition(game, knight) is { } stance) return new(stance.X, 0);
            if (knight.Animation is < 0 or >= 81 || knight.Counter < 0) return default;
            var back = ((Direction)(knight.Animation / 9 % 6)).Reverse();
            float left = Math.Clamp((knight.Counter + 1f) / Serf.WalkingDuration(knight.Animation % 9 - 4), 0, 1);
            return left * CivilianFlight.Delta(game.Map, knight.Position, game.Map.Move(knight.Position, back));
        }

        internal void Shoot()
        {
            for (int i = 0; i < ticksPerPicture; ++i) game.Update();
            Pictures++;
            foreach (var knight in game.Serfs.Where(s => s.IsKnight).ToArray())
            {
                var raw = OnMap(knight);
                var stand = escorts.Follow(game, knight, raw, default, default);
                if (stand == null)
                {
                    if (last.Remove(knight, out var end)) Check(knight, end, World(knight, raw), 0, "leaves");
                    continue;
                }
                var feet = World(knight, stand.Value.Feet);
                if (last.TryGetValue(knight, out var before)) Check(knight, before, feet, stand.Value.Step, "walks");
                else if (knight.SiegeTask?.Aboard != true) Check(knight, (World(knight, raw), 0), feet, 0, "enters");
                last[knight] = (feet, stand.Value.Step);
                log?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{game.SimulationTicks},{knight.Index},{feet.X:F2},{feet.Y:F2},{stand.Value.Step},{MathF.Atan2(stand.Value.Heading.Y, stand.Value.Heading.X):F2},{knight.SerfState},{stand.Value.AtWinch},{World(knight, raw).X:F2},{World(knight, raw).Y:F2}"));
            }
            if (log == null) return;
            foreach (var wagon in game.Tribocks)
            {
                var (offset, bearing, _, _) = wagon.DrivePose();
                var at = CivilianFlight.Delta(game.Map, origin, wagon.Position) + offset;
                log.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{game.SimulationTicks},-1,{at.X:F2},{at.Y:F2},0,{bearing:F2},{wagon.Phase},{wagon.PhaseProgress:F3},0,0"));
            }
        }

        Vector2 World(Serf knight, Vector2 feet) => CivilianFlight.Delta(game.Map, origin, knight.Position) + feet;

        void Check(Serf knight, (Vector2 Feet, int Step) before, Vector2 feet, int step, string what)
        {
            var way = feet - before.Feet;
            float distance = new Vector2(way.X, way.Y * 1.6f).Length(), speed = distance / ticksPerPicture;
            // Less than a pixel of the map when he is an ordinary walker again.
            if (what != "walks")
            {
                Assert.IsTrue(speed < .56f || distance < .8f, $"{what} {knight.Index} {knight.SerfState}: {distance} px");
                return;
            }
            if (step < 0 && before.Step < 0) Glide = Math.Max(Glide, speed);
            if (speed <= Fastest) return;
            Fastest = speed;
            Worst = $"{what} {knight.Index} {knight.SerfState} at {game.SimulationTicks}: {speed:F2} px per tick";
        }

        internal void Until(int seconds, Func<bool> done)
        {
            for (int i = seconds * 50 / ticksPerPicture; i > 0 && !done(); --i) Shoot();
            Assert.IsTrue(done(), string.Join(", ", game.Tribocks.Select(t => $"{t.Phase} {t.PhaseProgress} {t.Guards}").Concat(
                game.Serfs.Where(k => k.SiegeTask != null).Select(k => $"{k.Index} {k.SerfState} {k.Counter}"))));
        }

        internal bool AtPost(Tribock wagon) => wagon.Party.Where(o => o.Guard && o.Aboard)
            .All(o => last.TryGetValue(o.Knight, out var at) && at.Step < 0);
        internal void Close() => log?.Dispose();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(12)]
    public void TribockEscortsWalkEveryStepToAndFromTheirPosts(int ticksPerPicture)
    {
        var s = new Scenario();
        EscortCamera view = null;
        try
        {
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 6);
            var wagon = EngineInField(s, 0, 31, 6);
            wagon.Stones = 6;
            int rank = 0;
            foreach (var knight in s.Game.Serfs.Where(k => k.IsKnight && k.SerfState == Serf.State.IdleInStock).ToArray())
                knight.SerfType = (Serf.Type)((int)Serf.Type.Knight0 + rank++ % 5);
            s.Game.SetSpeed(1);
            // For Web/siege_posts.py: the same scene at the start of each part.
            void Keep(string name)
            {
                if (ticksPerPicture != 1 || Environment.GetEnvironmentVariable("WIMPELTAL_ESCORT_SAVES") is not { Length: > 0 } folder) return;
                using var file = File.Create(Path.Combine(folder, name + ".save"));
                GameSave.Write(file, s.Game);
            }
            view = new(s.Game, wagon.Position, ticksPerPicture);
            void Smooth(string part)
            {
                Console.WriteLine($"{part}: {view.Fastest:F3} px per tick, {view.Glide:F3} without a step, {view.Pictures} pictures. {view.Worst}");
                // The run to a duel is the fastest walk. A tile centre is 23 px away.
                Assert.IsTrue(view.Fastest <= .56f, $"{part}: {view.Worst}");
                Assert.IsTrue(view.Glide <= .05f, $"{part}: gliding at {view.Glide:F3} px per tick");
                view.Fastest = view.Glide = 0;
            }

            view.Until(240, () => wagon.Guards == 1);
            Keep("Join");
            view.Until(240, () => wagon.Guards == 6);
            view.Until(20, () => view.AtPost(wagon));
            Smooth("join");
            Assert.IsTrue(wagon.StartRoute(s.Map.Position(34, 28)));
            view.Until(10, () => wagon.Phase == SiegePhase.Moving);
            Keep("Drive");
            view.Until(400, () => wagon.Phase == SiegePhase.Idle);
            view.Until(20, () => view.AtPost(wagon));
            Smooth("drive");
            var target = s.AddTower(39, 27, 1, owner: s.Invader);
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 2, wagon.Index, 0));
            Keep("Raise");
            view.Until(90, () => wagon.Phase == SiegePhase.Ready);
            Assert.IsTrue(wagon.Aim(target.Position));
            view.Until(40, () => wagon.Phase == SiegePhase.Winding && wagon.PhaseProgress > .5f);
            Smooth("raise and wind");
            s.AddAttacker(s.Castle, s.Map.Position(37, 28), wait: true);
            Keep("Sortie");
            view.Until(20, () => s.Game.Serfs.Any(k => k.SiegeTask?.Duelling == true));
            view.Until(150, () => !s.Game.Serfs.Any(k => k.SiegeTask is { Guard: true, Aboard: false }));
            view.Until(20, () => view.AtPost(wagon));
            Smooth("sortie and return");
            // Called away from the handles, and back to the castle.
            if (wagon.CanStop) Assert.IsTrue(wagon.Stop());
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 5, wagon.Index, 0));
            Keep("Leave");
            view.Until(120, () => !s.Game.Serfs.Any(k => k.SerfState == Serf.State.TribockGuard));
            for (int i = 0; i < 600 / ticksPerPicture; ++i) view.Shoot();
            Smooth("leave");
        }
        finally
        {
            view?.Close();
            s.Game.Close();
        }
    }
}
