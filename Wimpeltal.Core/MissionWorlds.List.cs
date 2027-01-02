using static Wimpeltal.Map;

namespace Wimpeltal;

internal sealed partial record MissionWorld
{
    // In the order of the missions. Neighbours in the list never look alike.
    static readonly MissionWorld[] worlds =
    [
        // 1 Start: a small green island with room for two neighbours.
        new("6851231761241723", 3, true)
        {
            Base = 86, Relief = .57, Starts = [(36, 36), (64, 66)],
            Features =
            [
                Mountain(66, 34, 11, 9), Mountain(34, 68, 11, 9), Lake(50, 50, 6, 5), Bay(8, (98, 56), (80, 50)),
                Forest(24, 50, 9, 14, .5, .1), Forest(77, 50, 9, 14, .5, .1)
            ]
        },
        // 2 Station: one large lake between two villages, a second behind the hills.
        new("3571145853242552", 3, false)
        {
            Hilly = .8, Base = 90, Relief = .65, Starts = [(20, 32), (80, 68)],
            Features =
            [
                Lake(50, 50, 20, 19), Lake(2, 92, 11, 8), Mountain(18, 9, 13, 9), Mountain(82, 90, 12, 8),
                Forest(20, 62, 13, 12), Forest(80, 34, 13, 12)
            ]
        },
        // 3 Unity: open corn country, bare and almost level, with two quarry hills.
        new("5255183871528368", 3, false)
        {
            Hilly = 1, Base = 80, Relief = .31, Trees = .45, Starts = [(25, 36), (75, 62)],
            Features =
            [
                Mountain(52, 14, 14, 9), Mountain(48, 84, 14, 9), Lake(50, 49, 6, 5), Lake(24, 54, 7, 6), Lake(76, 43, 7, 6),
                Bare(50, 50, 40, 30), Forest(20, 12, 10, 8, .5, 0), Forest(80, 88, 10, 8, .5, 0)
            ]
        },
        // 4 Wave: forest from edge to edge and one clearing in the middle.
        new("2148837876542462", 3, false)
        {
            Hilly = .8, Base = 90, Relief = .65, Starts = [(24, 28), (76, 72)],
            Features =
            [
                Mountain(76, 24, 12, 10), Mountain(24, 78, 12, 10), Mountain(84, 92, 10, 8), Lake(4, 52, 7, 7), Meadow(50, 50, 16, 14, 70),
                Forest(50, 0, 60, 26, .75), Forest(50, 50, 60, 30, .75), Forest(50, 82, 60, 24, .75), Bare(50, 50, 15, 13, 1)
            ]
        },
        // 5 Export: a mine range between two farm valleys, crossed by one pass.
        new("7481174511656141", 4, false)
        {
            Hilly = 1, Base = 88, Relief = .52, Starts = [(25, 42), (77, 58)],
            Features =
            [
                Ridge(11, 178, (50, -6), (46, 20), (55, 42), (47, 74), (51, 106)), Meadow(51, 52, 9, 6, 88),
                Hills(0, 20, 9, 16), Hills(2, 78, 9, 14), Lake(14, 57, 9, 6), Lake(88, 42, 9, 6),
                Ore(44, 30, Minerals.Coal), Ore(56, 70, Minerals.Coal), Forest(12, 20, 12, 12, .5, .8), Forest(88, 84, 12, 12, .5, .8)
            ]
        },
        // 6 Option: a windswept island of bare hills, highest in the middle.
        new("8333852542567876", 3, true)
        {
            Base = 108, Relief = .78, Trees = .35, Starts = [(34, 64), (67, 36)],
            Features =
            [
                Bay(9, (52, 104), (47, 84)), Bay(8, (-2, 30), (16, 38)), Mountain(50, 50, 9, 8), Mountain(36, 32, 9, 7), Mountain(66, 65, 9, 7),
                Forest(66, 82, 12, 7, .5, .6), Forest(50, 18, 14, 7, .5, .6)
            ]
        },
        // 7 Record: the river winds through the whole world, the fiddler waits beyond it.
        new("8741522265745558", 4, false)
        {
            Hilly = 1.1, Base = 88, Relief = .62, Starts = [(25, 48), (77, 54)],
            Features =
            [
                River(RiverEnd.LoopDown, (50, 0), (41, 18), (57, 38), (45, 58), (59, 78)),
                Mountain(9, 36, 10, 7), Mountain(92, 67, 10, 7), Mountain(22, 82, 9, 7), Mountain(80, 20, 9, 7),
                Lake(50, 48, 7, 5), Lake(22, 62, 8, 6), Forest(8, 50, 9, 14), Forest(94, 50, 9, 14)
            ]
        },
        // 8 Scale: a rock wall from side to side. The only way north is the gate.
        new("3466712254821231", 4, false)
        {
            Hilly = 1, Base = 90, Relief = .57, Starts = [(44, 64), (56, 37)],
            Features =
            [
                Ridge(7, 196, (-4, 47), (20, 52), (40, 48), (62, 52), (82, 47), (104, 50)),
                Ridge(7, 190, (-4, 0), (30, 3), (60, -3), (104, 1)),
                Meadow(50, 50, 5, 9, 78), Meadow(8, 0, 6, 9, 78),
                Lake(60, 79, 9, 6), Lake(40, 21, 9, 6), Forest(20, 78, 14, 11, .6, .7), Forest(82, 24, 14, 11, .6, .7)
            ]
        },
        // 9 Sign: a high, rocky coast with deep bays. Beacons on the headlands.
        new("2325651488512437", 4, true)
        {
            Base = 112, Relief = .88, Trees = .8, Starts = [(40, 56), (61, 44)],
            Features =
            [
                Bay(7, (2, 38), (22, 44), (34, 40)), Bay(7, (98, 58), (78, 56), (64, 60)), Bay(5, (46, 2), (48, 18), (44, 27)),
                Mountain(28, 30, 13, 11, 180), Mountain(72, 70, 13, 11, 180), Mountain(50, 12, 10, 7, 165), Mountain(50, 88, 10, 7, 165),
                Meadow(38, 57, 14, 13, 74), Meadow(63, 42, 14, 13, 74),
                Rocks(14, 50, 5, 12), Rocks(86, 50, 5, 12), Forest(20, 72, 10, 10, .5, .9), Forest(80, 28, 10, 10, .5, .9)
            ]
        },
        // 10 Acorn: reed lakes everywhere. The shore path squeezes past them under the hills.
        new("2186713225885213", 4, false)
        {
            Base = 78, Relief = .78, Starts = [(24, 46), (62, 62)],
            Features =
            [
                Lake(46, 42, 11, 14), Lake(50, 82, 13, 9), Lake(22, 72, 9, 8), Lake(78, 28, 10, 8), Lake(52, 12, 8, 7),
                Mountain(0, 52, 9, 17), Mountain(34, 20, 9, 7), Mountain(66, 79, 7, 8), Mountain(81, 48, 7, 8),
                Meadow(48, 66, 10, 4, 64), Forest(10, 12, 14, 12, .6, .2), Forest(88, 86, 14, 12, .6, .2)
            ]
        },
        // 11 Chopper: highlands torn in two by a gorge.
        new("8115255747432164", 4, false)
        {
            Base = 134, Relief = .95, Valley = 5, Trees = .75, Starts = [(45, 34), (30, 66), (76, 72)],
            Features =
            [
                Ridge(13, 168, (-4, 50), (22, 46), (42, 53), (64, 46), (104, 50)),
                Meadow(47, 31, 19, 14, 84), Meadow(28, 69, 17, 14, 84), Meadow(77, 74, 17, 14, 84),
                River(RiverEnd.LoopRight, (0, 50), (20, 46), (41, 53), (62, 46), (82, 52)),
                Lake(68, 30, 8, 6), Lake(11, 84, 8, 6), Lake(89, 87, 8, 6), Forest(78, 24, 14, 12, .6, 1), Forest(50, 70, 8, 8, .6, 1)
            ]
        },
        // 12 Gate: three valleys side by side. Frollin sits in the one with both passes.
        new("4682144832344481", 4, false)
        {
            Hilly = .5, Base = 88, Relief = .52, Starts = [(16, 38), (84, 72), (50, 54)],
            Features =
            [
                Ridge(6.5, 182, (33, -6), (31, 22), (35, 50), (31, 78), (34, 106)),
                Ridge(6.5, 182, (67, -6), (69, 26), (65, 54), (69, 80), (67, 106)),
                Ridge(6.5, 176, (0, -6), (2, 30), (-2, 60), (1, 106)),
                Meadow(33, 44, 7, 6, 84), Meadow(67, 62, 7, 6, 84), Meadow(0, 10, 7, 5, 84),
                Lake(16, 53, 8, 6), Lake(50, 38, 8, 6), Lake(84, 56, 8, 6), Forest(16, 92, 10, 9, .5, .7), Forest(50, 84, 9, 9, .5, .7)
            ]
        },
        // 13 Island: a fertile pilgrims' island, parted by the brook from the abbey hill.
        new("2568846271343774", 4, true)
        {
            Base = 82, Relief = .52, Trees = .8, Starts = [(36, 62), (64, 64), (50, 33)],
            Features =
            [
                Bay(6, (104, 88), (88, 84), (78, 88)), Bay(7, (2, 18), (18, 24)), Bay(5, (97, 42), (82, 46)), Mountain(50, 50, 10, 8), Mountain(18, 67, 6, 5), Mountain(83, 67, 6, 5), Mountain(37, 23, 6, 5),
                River(RiverEnd.Spring, (48, 102), (53, 84), (47, 70), (51, 61)), Bare(50, 66, 34, 16, .8),
                Lake(63, 25, 6, 5), Lake(38, 74, 5, 4), Lake(63, 76, 5, 4), Forest(24, 36, 9, 9, .55, .1), Forest(16, 54, 7, 12, .55, .1), Forest(85, 56, 7, 12, .55, .1)
            ]
        },
        // 14 Legion: a round plain like an arena. Wooded hills are the stands.
        new("7516388234147731", 4, false)
        {
            Hilly = .8, Base = 92, Relief = .62, Starts = [(50, 67), (31, 40), (69, 40)],
            Features =
            [
                Ring(50, 50, 42, 40, 8, 172), Forest(50, 50, 52, 50, .5, .3), Meadow(50, 50, 30, 28, 58), Bare(50, 50, 31, 29, 1),
                Meadow(50, 90, 7, 7, 80), Meadow(18, 24, 7, 7, 80), Meadow(82, 24, 7, 7, 80),
                Lake(44, 47, 10, 7), Lake(53, 51, 11, 7), Lake(59, 46, 7, 5), Lake(2, 2, 9, 8)
            ]
        },
        // 15 Piece: a broad border river. The hill both sides claim stands on its bank.
        new("8888577587531661", 5, false)
        {
            Hilly = .7, Base = 88, Relief = .62, Valley = 8, Starts = [(38, 51), (60, 42), (64, 66)],
            Features =
            [
                River(RiverEnd.LoopDown, (50, 0), (55, 14), (45, 30), (51, 46), (47, 62), (54, 82)),
                Lake(50, 30, 5, 4), Lake(50, 73, 6, 4), Lake(53, 2, 6, 4),
                Mountain(59, 53, 6, 5, 178), Mountain(20, 57, 8, 5), Mountain(28, 28, 9, 6), Mountain(84, 28, 9, 6), Mountain(84, 78, 9, 6), Lake(79, 45, 5, 4), Lake(79, 71, 5, 4),
                Forest(12, 50, 12, 16), Forest(90, 52, 9, 12), Forest(30, 92, 14, 8)
            ]
        },
        // 16 Rival: fishermen and sawyers around one great forest lake.
        new("3333383472374563", 4, false)
        {
            Base = 92, Relief = .68, Starts = [(20, 60), (50, 17), (80, 62)],
            Features =
            [
                Lake(50, 50, 21, 19), Ridge(7, 176, (0, 30), (2, 50), (-1, 80)), Meadow(0, 61, 8, 7, 84), Mountain(28, 24, 8, 7), Mountain(74, 26, 8, 7), Mountain(50, 86, 11, 7),
                Forest(24, 84, 20, 12, .7), Forest(78, 86, 20, 12, .7), Forest(10, 8, 20, 12, .7), Forest(90, 8, 20, 12, .7), Forest(34, 34, 9, 8, .6)
            ]
        },
        // 17 Savage: desert, and one river with green banks.
        new("1626428424375742", 5, false)
        {
            Hilly = 1.1, Base = 88, Relief = .42, Trees = .7, Starts = [(20, 60), (51, 39), (85, 60)],
            Features =
            [
                River(RiverEnd.LoopRight, (0, 51), (18, 48), (36, 53), (52, 49), (68, 53), (85, 48)),
                Mountain(20, 76, 9, 6), Mountain(51, 23, 9, 6), Mountain(83, 74, 10, 7), Mountain(4, 30, 7, 5),
                Desert(22, 28, 24, 13), Desert(78, 26, 24, 14), Desert(51, 76, 21, 15), Desert(50, 98, 40, 11), Desert(4, 88, 16, 12), Desert(50, 8, 34, 8),
                Lake(35, 62, 4, 3), Lake(67, 42, 4, 3), Rocks(35, 30, 4, 10), Rocks(68, 68, 4, 10)
            ]
        },
        // 18 Xaver: a flat tidal island, hardly higher than the flood.
        new("2554648721588814", 4, true)
        {
            Hilly = .7, Base = 60, Relief = .44, Trees = .7, Starts = [(34, 39), (64, 42), (48, 69)],
            Features =
            [
                Bay(4, (-2, 62), (14, 60), (24, 64)), Bay(4, (102, 30), (86, 34)), Bay(5, (70, 104), (74, 88)), Bay(5, (36, -2), (33, 14)), Lake(50, 52, 8, 6), Lake(36, 62, 6, 5), Lake(71, 55, 6, 5), Lake(50, 20, 6, 4), Desert(22, 72, 11, 11), Desert(82, 72, 11, 12), Desert(78, 22, 11, 8), Desert(40, 84, 12, 6),
                Mountain(20, 47, 6, 5), Mountain(51, 36, 6, 5), Mountain(62, 76, 6, 5),
                Forest(24, 24, 9, 7, .5, 0), Forest(64, 26, 8, 7, .5, 0), Forest(34, 76, 7, 5, .5, 0)
            ]
        },
        // 19 Blade: snow highlands around the mountain with the singing ore.
        new("4611377881351255", 4, false)
        {
            Hilly = 1.2, Base = 154, Relief = .94, Trees = .9, Starts = [(23, 62), (50, 20), (78, 62)],
            Features =
            [
                Mountain(50, 50, 20, 17, 190), Mountain(50, 50, 11, 9, 234), Ore(44, 46, Minerals.Iron), Ore(57, 52, Minerals.Iron), Ore(50, 60, Minerals.Iron),
                Meadow(23, 62, 17, 14, 88), Meadow(50, 20, 19, 12, 88), Meadow(78, 62, 17, 14, 88), Meadow(0, 90, 14, 9, 84), Meadow(50, 82, 16, 8, 90),
                Lake(21, 74, 8, 6), Lake(65, 17, 8, 6), Lake(81, 74, 8, 6), Forest(50, 82, 16, 10, .6, 1), Forest(8, 46, 9, 9, .6, 1), Forest(92, 46, 9, 9, .6, 1)
            ]
        },
        // 20 Beacon: pine forest on a fjord coast and one lonely peak for the watch.
        new("1563575811511138", 5, true)
        {
            Base = 96, Relief = .78, Starts = [(39, 62), (62, 62), (50, 33)],
            Features =
            [
                Mountain(50, 50, 9, 8, 226), Mountain(22, 52, 7, 7), Mountain(78, 52, 7, 7), Mountain(34, 26, 7, 6), Mountain(66, 26, 7, 6), Mountain(50, 78, 7, 6),
                Bay(3.2, (20, 102), (29, 86), (37, 75)), Bay(3.2, (102, 30), (86, 36), (76, 33)), Bay(3.2, (-2, 36), (14, 41), (26, 38)), Bay(3, (78, 102), (72, 84), (62, 76)), Lake(60, 27, 4, 3),
                Forest(50, 50, 50, 50, .6, .95), Bare(39, 62, 9, 9, .8), Bare(62, 62, 9, 9, .8), Bare(50, 33, 9, 9, .8)
            ]
        },
        // 21 Pasture: a high, open alp between two snow ranges, with a brook.
        new("8264176523346364", 5, false)
        {
            Hilly = 1, Base = 120, Relief = .52, Trees = .55, Starts = [(34, 52), (60, 41), (65, 66)],
            Features =
            [
                Ridge(8, 210, (-4, 16), (20, 20), (48, 15), (76, 20), (104, 16)), Ridge(8, 210, (-4, 88), (26, 84), (52, 89), (78, 85), (104, 88)),
                Meadow(36, 17, 5, 8, 100), Meadow(88, 87, 5, 8, 100), Mountain(54, 51, 6, 4), Mountain(16, 42, 7, 5), Mountain(81, 62, 6, 5),
                River(RiverEnd.Pools, (44, 74), (40, 62), (46, 44), (42, 30)), Lake(18, 61, 6, 4), Lake(74, 31, 6, 4), Lake(60, 76, 6, 4),
                Bare(50, 52, 50, 24, .6), Forest(20, 32, 14, 6, .5, 1), Forest(60, 78, 16, 5, .5, 1)
            ]
        },
        // 22 Omnus: four walled basins, like a map cut into quarters.
        new("5824768177786551", 4, false)
        {
            Hilly = 1.2, Base = 86, Relief = .57, Starts = [(25, 31), (75, 33), (29, 69), (79, 69)],
            Features =
            [
                Ridge(6, 180, (-4, 50), (25, 48), (50, 51), (75, 49), (104, 51)), Ridge(6, 180, (50, -4), (52, 25), (50, 50), (54, 75), (52, 104)),
                Ridge(6, 176, (-4, 1), (40, -2), (104, 1)), Ridge(6, 176, (0, -4), (1, 30), (4, 70), (3, 104)),
                Meadow(25, 49, 6, 6, 80), Meadow(77, 50, 6, 6, 80), Meadow(51, 31, 6, 6, 80), Meadow(53, 70, 6, 6, 80), Meadow(1, 32, 6, 6, 80), Meadow(60, 0, 6, 6, 80),
                Lake(36, 20, 7, 5), Lake(64, 20, 7, 5), Lake(17, 81, 7, 5), Lake(90, 82, 7, 5),
                Forest(14, 16, 8, 7), Forest(88, 16, 8, 7), Forest(38, 86, 8, 7), Forest(66, 86, 8, 7)
            ]
        },
        // 23 Tribute: four rivers cut the island into quarters. Nobody gets far without a ferry.
        new("8145165511542741", 5, true)
        {
            Base = 90, Relief = .62, Starts = [(38, 63), (62, 63), (36, 38), (64, 38)],
            Features =
            [
                Bay(4, (46, 104), (48, 90)), Bay(4, (54, -4), (51, 12)), Bay(4, (-4, 54), (10, 50)), Bay(4, (104, 48), (90, 53)), Mountain(50, 51, 9, 8), Ore(50, 47, Minerals.Gold), Ore(50, 55, Minerals.Gold), Ore(45, 51, Minerals.Gold), Ore(55, 51, Minerals.Gold),
                River(RiverEnd.Spring, (47, 102), (52, 86), (47, 74), (51, 64)), River(RiverEnd.Spring, (53, -2), (48, 14), (53, 26), (50, 37)),
                River(RiverEnd.Spring, (-2, 53), (12, 48), (24, 53), (36, 51)), River(RiverEnd.Spring, (102, 49), (88, 54), (76, 48), (64, 51)),
                Mountain(20, 76, 8, 7), Mountain(80, 76, 8, 7), Mountain(20, 27, 8, 7), Mountain(80, 27, 8, 7),
                Lake(36, 75, 5, 4), Lake(64, 27, 5, 4), Lake(38, 26, 5, 4), Lake(63, 76, 5, 4), Forest(28, 88, 12, 7), Forest(74, 88, 12, 7), Forest(30, 13, 12, 7), Forest(72, 13, 12, 7)
            ]
        },
        // 24 Fountain: the spring in the north feeds a chain of lakes.
        new("7246255846154152", 5, false)
        {
            Hilly = 1.4, Base = 90, Relief = .62, Starts = [(31, 60), (69, 62), (71, 34), (29, 40)],
            Features =
            [
                Mountain(50, 12, 13, 8, 214), Lake(50, 32, 7, 4), Lake(47, 52, 8, 6), Lake(53, 76, 10, 7),
                River(RiverEnd.Spring, (53, 74), (50, 62), (47, 50), (52, 40), (50, 30), (47, 24), (50, 20)),
                Mountain(15, 61, 6, 5), Mountain(15, 33, 6, 5), Mountain(88, 48, 7, 7), Lake(37, 24, 5, 4), Lake(39, 37, 4, 3), Lake(81, 73, 5, 4), Lake(22, 74, 5, 4), Mountain(28, 82, 9, 6), Mountain(76, 84, 9, 6),
                Forest(20, 14, 16, 8), Forest(82, 14, 16, 8), Forest(50, 94, 20, 6)
            ]
        },
        // 25 Chude: our castle holds a corridor between two ranges, open to the west and the east.
        new("8848182118675726", 5, false)
        {
            Hilly = 1.5, Base = 90, Relief = .57, Starts = [(49, 50), (20, 45), (83, 40), (80, 70)],
            Features =
            [
                Ridge(6, 190, (24, 32), (40, 35), (58, 33), (72, 24)), Ridge(6, 190, (28, 70), (42, 66), (58, 68), (66, 80)),
                Mountain(6, 62, 8, 6), Mountain(95, 54, 7, 6), Mountain(92, 24, 7, 5), Lake(40, 56, 4, 3), Lake(60, 44, 4, 3), Lake(24, 54, 6, 4), Lake(70, 61, 5, 4),
                Lake(48, 92, 9, 6), Forest(48, 16, 18, 9), Forest(20, 86, 14, 8), Forest(8, 26, 10, 8), Forest(84, 88, 12, 7)
            ]
        },
        // 26 Trailer: caravan country. Sand between the oases, a gate of rock in the middle.
        new("6415765782868162", 5, false)
        {
            Hilly = 1.4, Base = 90, Relief = .36, Trees = .6, Starts = [(28, 60), (24, 40), (72, 32), (73, 66)],
            Features =
            [
                Ridge(4.5, 184, (50, 26), (49, 44)), Ridge(4.5, 184, (50, 56), (52, 74)),
                Mountain(12, 48, 7, 6), Mountain(90, 48, 7, 6), Mountain(28, 14, 8, 5), Mountain(76, 84, 8, 5),
                Lake(18, 70, 4, 3), Lake(19, 27, 4, 3), Lake(81, 26, 4, 3), Lake(82, 72, 4, 3), Lake(50, 50, 4, 3), Lake(50, 90, 5, 4),
                Desert(40, 48, 12, 22), Desert(62, 48, 12, 22), Desert(50, 12, 22, 11), Desert(30, 88, 22, 9), Desert(74, 98, 16, 9), Desert(0, 14, 14, 12), Desert(0, 82, 12, 14),
                Rocks(44, 50, 4, 12), Rocks(57, 50, 4, 12)
            ]
        },
        // 27 Canyon: a steep gorge through the whole world. Five realms look down into it.
        new("6778312251133471", 5, false)
        {
            Hilly = 1.4, Base = 98, Relief = .62, Valley = 5, Starts = [(42, 70), (20, 29), (52, 27), (84, 30), (77, 70)],
            Features =
            [
                Ridge(10, 204, (-4, 50), (20, 47), (40, 52), (62, 46), (82, 51), (104, 49)),
                Meadow(33, 50, 4, 9, 84), Meadow(72, 49, 4, 9, 84),
                River(RiverEnd.LoopRight, (0, 50), (20, 47), (40, 52), (62, 46), (82, 51)),
                Rocks(30, 62, 6, 26), Rocks(56, 60, 6, 26), Rocks(40, 38, 6, 20), Rocks(68, 38, 6, 20),
                Mountain(10, 84, 8, 6), Mountain(58, 88, 8, 6), Mountain(36, 12, 7, 5), Mountain(70, 12, 7, 5),
                Lake(30, 77, 5, 4), Lake(89, 77, 5, 4), Lake(10, 35, 5, 4), Lake(63, 20, 5, 4), Lake(95, 22, 5, 4), Forest(44, 92, 12, 7), Forest(86, 12, 10, 6), Forest(12, 64, 8, 7)
            ]
        },
        // 28 Repress: one black massif in the sea. The villages cling to its foot.
        new("6474687882256538", 5, true)
        {
            Hilly = 1, Base = 92, Relief = .57, Starts = [(50, 73), (31, 64), (37, 30), (63, 30), (70, 62)],
            Features =
            [
                Bay(3, (4, 14), (18, 24)), Bay(3, (96, 12), (84, 24)), Bay(3, (-2, 76), (14, 72)), Bay(3, (102, 78), (86, 74)), Bay(4, (36, 104), (40, 90)), Mountain(50, 50, 15, 14, 206), Mountain(50, 50, 7, 6, 250),
                Mountain(62, 81, 5, 4), Mountain(17, 50, 5, 5), Mountain(83, 50, 5, 5), Mountain(50, 18, 7, 5),
                Ore(40, 56, Minerals.Iron), Ore(60, 56, Minerals.Iron), Ore(50, 40, Minerals.Iron), Ore(38, 46, Minerals.Coal), Ore(62, 46, Minerals.Coal), Ore(50, 62, Minerals.Coal),
                Lake(40, 79, 4, 3), Lake(20, 65, 4, 3), Lake(80, 65, 4, 3), Lake(29, 22, 4, 3), Lake(71, 22, 4, 3),
                Forest(18, 26, 8, 8, .5, .8), Forest(82, 26, 8, 8, .5, .8), Forest(24, 82, 8, 6, .5, .8), Forest(78, 84, 8, 6, .5, .8)
            ]
        },
        // 29 Yoki: bright land between two rivers, with golden hills at both ends.
        new("7538524342484531", 5, false)
        {
            Hilly = 1.8, Base = 84, Relief = .47, Trees = .65, Starts = [(50, 52), (14, 36), (84, 31), (19, 70), (79, 62)],
            Features =
            [
                River(RiverEnd.Pools, (34, 14), (28, 26), (34, 38), (28, 52), (35, 68), (30, 84)),
                River(RiverEnd.Pools, (70, 88), (73, 72), (65, 56), (72, 38), (66, 24), (72, 12)),
                Mountain(52, 38, 7, 4), Mountain(48, 67, 7, 4), Ore(50, 37, Minerals.Gold), Ore(54, 39, Minerals.Gold), Ore(46, 68, Minerals.Gold), Ore(50, 67, Minerals.Gold),
                Mountain(3, 28, 7, 5), Mountain(96, 39, 6, 5), Mountain(97, 60, 6, 5), Mountain(6, 79, 7, 5), Lake(21, 27, 5, 4), Lake(60, 57, 4, 3), Lake(24, 79, 5, 4), Lake(85, 76, 5, 4), Lake(50, 92, 7, 5), Lake(50, 10, 6, 4),
                Bare(50, 52, 16, 14, .6), Forest(12, 54, 6, 5), Forest(88, 48, 6, 5), Forest(50, 84, 12, 4), Forest(50, 20, 12, 4)
            ]
        },
        // 30 Passive: more lakes than roads, and forest in between.
        new("7776454683513662", 5, false)
        {
            Hilly = .7, Base = 72, Relief = .95, Starts = [(50, 52), (20, 31), (79, 29), (22, 74), (72, 68)],
            Features =
            [
                Lake(36, 46, 7, 6), Lake(64, 54, 7, 6), Lake(50, 32, 8, 5), Lake(48, 74, 9, 6), Lake(6, 52, 7, 7), Lake(91, 38, 6, 5), Lake(50, 4, 8, 5),
                Mountain(35, 62, 6, 5), Mountain(65, 40, 6, 5), Mountain(24, 14, 7, 5), Mountain(82, 12, 7, 5), Mountain(20, 91, 7, 5), Mountain(80, 90, 7, 5),
                Forest(50, 50, 50, 50, .4, .3)
            ]
        },
        // 31 Pyrdacor: a round table. Five realms around the inland lake, snow ranges between them.
        new("5263784753748468", 5, true)
        {
            Hilly = 1, Base = 90, Relief = .57, Starts = [(50, 76), (27, 59), (35, 29), (65, 29), (73, 59)],
            Features =
            [
                Ridge(4.2, 212, (41, 66), (30, 86)), Ridge(4.2, 212, (59, 66), (70, 86)), Ridge(4.2, 212, (34, 46), (14, 41)), Ridge(4.2, 212, (66, 46), (86, 41)), Ridge(4.2, 212, (50, 33), (50, 11)),
                Bay(4, (102, 48), (88, 52)), Bay(4, (-2, 46), (12, 51)), Bay(4, (22, 2), (26, 13)), Lake(50, 50, 14, 13), River(RiverEnd.Spring, (38, 102), (44, 88), (38, 76)),
                Mountain(17, 64, 4, 4), Mountain(83, 64, 4, 4), Lake(26, 69, 5, 3.5), Lake(75, 69, 5, 3.5), Lake(27, 23, 5, 3.5), Lake(73, 23, 5, 3.5),
                Forest(14, 54, 6, 8), Forest(86, 54, 6, 8), Forest(24, 20, 8, 7), Forest(76, 20, 8, 7), Forest(60, 90, 8, 5)
            ]
        },
        // 32 Stone ring: Frollin's fortress behind a ring of rock on a dry heath.
        new("6482472353186732", 4, false)
        {
            Hilly = 1.2, Base = 90, Relief = .31, Trees = .5, Home = 7, Founded = true, Starts = [(35, 57), (61, 44)],
            Features =
            [
                Ring(62, 43, 17, 15, 4, 196), Meadow(47, 50, 5, 6, 74), Meadow(77, 36, 5, 6, 74),
                Mountain(18, 72, 9, 8), Mountain(16, 40, 8, 7), Desert(48, 78, 17, 10), Desert(88, 72, 15, 12), Desert(30, 14, 18, 10),
                Lake(30, 67, 7, 5), Lake(84, 42, 6, 5), Lake(86, 14, 6, 5), Rocks(40, 46, 4, 9), Rocks(50, 60, 4, 9), Forest(12, 56, 9, 8), Forest(62, 12, 12, 8)
            ]
        }
    ];
}
