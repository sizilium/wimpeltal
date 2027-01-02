using System.Runtime.InteropServices.JavaScript;
using Microsoft.JSInterop;
using Wimpeltal.UI;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("openSiegeLetter",Module)]
    internal static partial void OpenSiegeLetter(string info);

    [JSImport("siegePins",Module)]
    internal static partial void SiegePins(string markers, bool reset);
}

public static partial class BrowserGame
{
    [JSInvokable] public static void SelectSiege(uint id) => view?.SelectSiege(id);
    [JSInvokable] public static string SiegeTap(int x,int y,int mode,uint id) => view?.SiegeTap(x,y,mode,id) ?? "";
    [JSInvokable] public static bool SiegeAction(uint action,uint id,uint value) => view?.SiegeAction(action,id,value)==true;
    [JSInvokable] public static string SiegeInfo(string kind,uint id) => view?.SiegeInfo(kind,id) ?? "";
}

internal sealed partial class BrowserView
{
    Interface SiegeUI => gui.ActiveViewer.MainInterface is { Ingame:true, Player: not null, AccessRights:Viewer.Access.Player } ui &&
        ui.Game?.Map?.RenderMap != null && ui.Game.RulesV58 && (ui.Game.TrebuchetUnlocked || ui.Game.SeafaringUnlocked) &&
        ui.Game.TakesOrders(ui.Player) && ui.GameInitBox?.Displayed!=true ? ui : null;

    static bool CanShoot(Tribock t) => t.Phase==SiegePhase.Ready && !t.WaitingToFire &&
        t.Stones>0 && t.HasOperators && t.CanStand(t.Position);

    static bool CanJoin(Game game,Tribock t,uint tile) =>
        game.Tribocks.Exists(other=>other!=t && other.Owner==t.Owner && CanShoot(other) && other.CanFireAt(tile));

    internal bool SiegeAction(uint action,uint id,uint value)
    {
        var ui=SiegeUI;
        if(ui==null || ui.IsBuildingRoad && (action!=11 || ui.GetBuildingRoad().Length!=0 || ui.MapCursorPosition!=id) ||
            action==11 && (value!=0 || !ui.IsBuildingRoad || !CanOfferDepot(ui)) || action==0 && (id!=ui.MapCursorPosition || !ui.Game.CanBuildTribock(ui.Player,id)))return false;
        // A volley uses ordinary validated shots, one per participating crew.
        if(action==16)
        {
            var battery=ui.Game.Tribocks.Where(w=>w.Owner==ui.Player.Index && CanShoot(w) && w.CanFireAt(value)).ToArray();
            if(battery.Length<2 || !battery.Any(w=>w.Index==id) ||
                ui.Game.Online?.HasRoomFor(battery.Length)==false)return false;
            bool accepted=true;
            foreach(var w in battery)accepted &= SiegeAction(3,w.Index,value);
            return accepted;
        }
        if(action==3 && !ui.Game.Tribocks.Exists(w=>w.Index==id && w.Owner==ui.Player.Index && CanShoot(w) && w.CanFireAt(value)))return false;
        bool ok=ui.Game.Online is {} online
            ? online.Queue(39,action,id,value)
            : ui.Game.SiegeOrder(ui.Player,action,id,value);
        if(ok && action==0) ui.ClosePopup();
        if(ok && action==11) ui.BuildRoadEnd();
        return ok;
    }

    static bool CanOfferDepot(Interface ui) =>
        ui.Game.CanConvertSupplyFlag(ui.Player,ui.MapCursorPosition);

    internal string SiegeInfo(string kind,uint id)
    {
        var ui=SiegeUI;
        if(ui==null || ui.IsBuildingRoad || ui.PopupBox?.Displayed==true)return "";
        var p=ui.Player;
        var game=ui.Game;
        if(kind=="depot")
        {
            var d=game.Depots.Find(d=>d.Owner==p.Index && d.Position==id && d.Enabled);
            return d!=null ? $"depot,{id},{d.Stones}" : "";
        }
        if(kind=="repair")
        {
            var b=game.GetBuildingAtPosition(id);
            return b is { IsBurning:false, SiegeDamage:>0 } && b.Player==p.Index ?
                $"repair,{id},{b.Index},{b.RepairBoards},{b.RepairStones},{b.RepairProgress}" : "";
        }
        if(game.Tribocks.Find(t=>t.Index==id && !t.Burning) is not {} t)return "";
        if(t.Owner!=p.Index || !t.Built)return "";
        bool parked=t.Phase is SiegePhase.Idle or SiegePhase.Ready;
        int load=t.LoadFlag<game.Map.TileCount ? 2 :
            // Only matches under earlier rules still need the button.
            !game.RulesV61 && parked && t.Stones<Tribock.Capacity && game.FindLoadingFlag(t)!=null ? 1 : 0;
        bool fighting=t.Fighting;
        bool cutting=t.CuttingTrees;
        bool trees=t.ShowTreeOrders && (cutting || t.TreesInReach().Any(tile=>!t.ReservedTree(tile)));
        bool deploy=t.Phase==SiegePhase.Idle && !cutting && !fighting && t.HasOperators && t.CanStand(t.Position);
        bool fire=false, volley=false;
        bool canShoot=CanShoot(t);
        // Retain a disabled volley when a defender leaves the winch to fight.
        bool showSalvo=fighting && t.Phase==SiegePhase.Ready && !t.WaitingToFire &&
            game.Tribocks.Exists(other=>other!=t && other.Owner==t.Owner && CanShoot(other));
        if(canShoot || showSalvo)
            foreach(var target in t.TargetsInRange())
            {
                fire=canShoot;
                if(CanJoin(game,t,target)){volley=true;break;}
            }
        // Ships are hunted further out than the stones fly. The crew waits for them with the trigger in hand.
        if(canShoot && game.Ships.Exists(t.InSight))fire=true;
        bool lurks=t.Prey!=0 && t.Phase==SiegePhase.Winding && !t.InReach(t.PreyShip);
        var alert=fighting ? Localization.Strings.Notification_TribockUnderAttack : "";
        return $"own,{id},{(int)t.Phase},{t.Stones},{t.Guards},{t.GuardTarget},{(volley&&!canShoot?1:0)},{(fighting?1:0)},{load},{(deploy?1:0)},{(fire?1:0)},{(t.CanStop?1:0)},{(volley&&canShoot?1:0)},{(trees?1:0)},{(t.CanStopCutting ? 1 : cutting ? 2 : 0)},{(lurks?1:0)},{(!game.RulesV73?2:t.AutoWatch?1:0)},{alert}";
    }

    // Project with the same scroll rounding and world repeats as the machine artwork.
    (int x,int y) SiegePoint(uint pos, Tribock t=null, System.Numerics.Vector2 offset=default)
    {
        var map=RoadGame.Map;
        var render=map.RenderMap;
        var (x,y)=render.CoordinateSpace.ViewCoordinates(pos);
        float dx=offset.X,dy=offset.Y,zoom=1+Zoom*.5f;
        if(t!=null && t.To<map.TileCount)
        {
            var driven=t.DrivePose().Offset;
            dx=driven.X;
            dy=driven.Y;
        }
        for(int i=-1;i<render.RepeatOffsets.Count;i++)
        {
            float sx=(x+dx+(i<0?0:render.RepeatOffsets[i].X))*zoom+MapScreenX;
            float sy=(y+dy+(i<0?0:render.RepeatOffsets[i].Y))*zoom+MapScreenY;
            if(sx>=-64 && sx<=1024 && sy>=-64 && sy<=704)return ((int)sx,(int)sy);
        }
        return (-10000,-10000);
    }

    uint selectedSiege;
    readonly List<(uint Tile, Tribock.BarrierKind Kind)> siegeBarriers = [];
    readonly List<uint> siegeDirect = [];
    uint siegeStart;
    void ForgetBarriers() { siegeBarriers.Clear(); siegeDirect.Clear(); }
    long barrierUntil;
    uint hoveredSiegeTile=Global.INVALID_MAPPOS;

    internal void SelectSiege(uint id)
    {
        siegeTrail.Clear();
        siegeAim=0;
        selectedSiege=id;
        ForgetBarriers();
        selectingTrees=false;
        lastTargetCheck=0;
        hoveredSiegeTile=Global.INVALID_MAPPOS;
        if(gui.ActiveViewer.MainInterface?.Viewport is {} viewport) viewport.SiegeSelected=id!=0 || selectedShip!=0;
    }

    void SelectAttackedTribock(Interface ui, Notification letter)
    {
        if (letter.NotificationType != Notification.Type.TribockUnderAttack || ui.IsBuildingRoad) return;
        var wagon = letter.AttackedTribock(ui.Game, ui.Player.Index);
        var info = wagon == null ? "" : SiegeInfo("own", wagon.Index);
        SelectSiege(info.Length == 0 ? 0 : wagon.Index);
        BrowserInterop.OpenSiegeLetter(info);
    }

    bool selectingTrees;
    readonly List<uint> siegeTrail=[];
    readonly List<uint> siegeTargets=[];
    uint siegeAim, lastTargetCheck, targetsFrom=Global.INVALID_MAPPOS, plannedDepot=Global.INVALID_MAPPOS;
    bool volleyAim;
    readonly System.Text.StringBuilder siegePins=new();
    string lastPins="";
    uint depotStart=Global.INVALID_MAPPOS, depotChecked;
    bool depotAvailable;
    int TargetRise(uint tile) => RoadGame.GetBuildingAtPosition(tile) is { IsDone:false } site
        ? site.FrameFinished ? 13 : 6 : 18;

    internal void UpdateSiegePins(Interface ui,bool reset)
    {
        if(reset || ui==null || ui.IsBuildingRoad || ui.PopupBox?.Displayed==true)
        {
            siegeTrail.Clear();
            siegeAim=0;
            if (selectedSiege!=0 || reset) SelectSiege(0);
        }
        string pins="";
        if(ui?.Player!=null && ui.Game?.Map?.RenderMap!=null && ui.Game==RoadGame &&
            selectedSiege!=0)
        {
            var list=siegePins.Clear();
            void Pin(string c,uint pos,int offset)
            {
                var (x,y)=SiegePoint(pos);
                if(x!=-10000)list.Append($"{c},{pos},{x},{y-(int)(offset*(1+Zoom*.5f))};");
            }
            if(RoadGame.Tribocks.Find(t=>t.Index==selectedSiege && t.Owner==ui.Player.Index &&
                t.Built && !t.Burning) is {} wagon)
            {
                // While a route is being planned, mark what could be hit from its end.
                bool plan=siegeTrail.Count!=0;
                if (!plan && Environment.TickCount64 < barrierUntil)
                {
                    // Yellow as far as the wagon gets, red from the first obstacle on.
                    siegeBarriers.Clear();
                    int free=wagon.Obstacles(siegeStart,siegeDirect,siegeBarriers);
                    for (int i=0;i<siegeDirect.Count;i++)
                    {
                        uint at=siegeDirect[i];
                        if (i==siegeDirect.Count-1) Pin(i<free ? "t" : "e",at,0);
                        else if (!siegeBarriers.Exists(b=>b.Tile==at)) Pin(i<free ? "p" : "w",at,0);
                    }
                    (uint Tile, Tribock.BarrierKind Kind) shown=(Global.INVALID_MAPPOS,default);
                    foreach (var block in siegeBarriers)
                    {
                        var (at,kind)=block;
                        Pin("b",at,0);
                        // One sign is enough for a whole mountain side or river.
                        bool wide=kind is Tribock.BarrierKind.Mountain or Tribock.BarrierKind.Water;
                        if (!wide || shown.Kind!=kind || shown.Tile==Global.INVALID_MAPPOS || RoadGame.Map.Distance(shown.Tile,at)>1)
                            Pin("o"+(int)kind,at,21);
                        shown=block;
                    }
                }
                uint from=plan ? siegeTrail[^1] : wagon.Position;
                // Keep the radius independent of the map's short build-site spiral.
                if(lastTargetCheck==0 || from!=targetsFrom || unchecked(RoadGame.ConstTick-lastTargetCheck)>=25)
                {
                    lastTargetCheck=Math.Max(1u,RoadGame.ConstTick);
                    targetsFrom=from;
                    siegeTargets.Clear();
                    plannedDepot=plan ? RoadGame.SupplyDepotAt(wagon,from)?.Position ?? Global.INVALID_MAPPOS : Global.INVALID_MAPPOS;
                    if(selectingTrees)
                    {
                        foreach(var tree in wagon.TreesInReach())
                            if(!wagon.ReservedTree(tree))siegeTargets.Add(tree);
                    }
                    else if(!plan || wagon.CanStand(from))foreach(var tile in wagon.TargetsInRange(from))
                        if(siegeAim==0 || !volleyAim || CanJoin(RoadGame,wagon,tile))siegeTargets.Add(tile);
                }
                if(plan && plannedDepot!=Global.INVALID_MAPPOS)
                {
                    Pin("l",from,0);
                    Pin("s",plannedDepot,3);
                }
                if(selectingTrees)
                {
                    foreach(var tree in siegeTargets)
                        if(!wagon.ReservedTree(tree))Pin("f",tree,9);
                }
                else if(!plan && !(volleyAim && siegeAim!=0))foreach(var ship in RoadGame.Ships)
                {
                    bool prey=ship.Index==wagon.Prey;
                    if(!prey && (!CanShoot(wagon) || !wagon.InSight(ship)))continue;
                    var (sx,sy)=ShipPoint(ship);
                    if(sx!=-10000)list.Append($"{(prey || siegeAim==selectedSiege ? "z" : "y")},{ship.Index},{sx},{sy-(int)(16*(1+Zoom*.5f))};");
                }
                if(!selectingTrees)foreach(var at in siegeTargets)Pin(plan?"d":siegeAim==selectedSiege?"a":"v",at,TargetRise(at));
                if(wagon.CuttingTrees)
                {
                    foreach(var tree in wagon.TreeQueue)Pin("q",tree,9);
                    foreach(var tree in wagon.ActiveTrees)
                        if(RoadGame.Map.GetObject(tree) is >=Map.Object.Tree0 and <=Map.Object.Pine7)Pin("k",tree,9);
                }
                // Stop showing the destination once the last leg begins.
                if(!plan && wagon.Phase==SiegePhase.Moving && !wagon.StopRequested &&
                    wagon.Destination<RoadGame.Map.TileCount && wagon.To!=wagon.Destination)
                    Pin("t",wagon.Destination,0);
                foreach(var at in siegeTrail)Pin(at==siegeTrail[^1]?"t":"p",at,0);
            }
            pins=list.ToString();
        }
        if(!reset && ui?.IsBuildingRoad==true && ui.GetBuildingRoad().Length==0 && ui.PopupBox?.Displayed!=true && SiegeUI==ui)
        {
            // LandSupply can trace the road network. Revalidate on click, not at display refresh rate.
            if(depotStart!=ui.MapCursorPosition || unchecked(ui.Game.ConstTick-depotChecked)>=25)
            {
                depotStart=ui.MapCursorPosition;
                depotChecked=ui.Game.ConstTick;
                depotAvailable=CanOfferDepot(ui);
            }
            if(depotAvailable)pins+=$"r,{depotStart},0,0;";
        }
        else depotStart=Global.INVALID_MAPPOS;
        if(reset || pins!=lastPins)BrowserInterop.SiegePins(lastPins=pins,reset);
    }

    // Keep the crew in the picture too if both fit.
    void ShowTarget(Interface ui, Tribock t)
    {
        var game=ui.Game;
        var map=game.Map;
        float zoom=1+Zoom*.5f, wide=VirtualScreen.Size.Width-2*CropX-30, tall=VirtualScreen.Size.Height-2*CropY;
        // The orders cover the middle of the lower edge, two rows on a narrow phone.
        float under=wide<500 ? 250 : 130;
        bool Seen(uint tile)
        {
            var (x,y)=SiegePoint(tile);
            return Math.Abs(x-480)<=wide/2 && y>=350-tall/2 && y<=320+tall/2-(wide<500 || Math.Abs(x-480)<230 ? under : 60);
        }
        var targets=t.TargetsInRange().Where(at=>!volleyAim || CanJoin(game,t,at)).ToList();
        if(targets.Count==0)
        {
            if(!volleyAim && game.Ships.Where(t.InSight).MinBy(s=>map.Distance(s.Position,t.Position)) is {} far && !Seen(far.Position))
                ui.Viewport.MoveToMapPosition(far.Position,true);
            return;
        }
        if(targets.Exists(Seen))return;
        uint next=targets.OrderBy(at=>map.Distance(t.Position,at)).ThenBy(at=>at).First();
        int dx=map.DistanceX(t.Position,next),dy=map.DistanceY(t.Position,next);
        bool both=Math.Abs(32*dx-16*dy)*zoom<wide && Math.Abs(20*dy)*zoom<tall-2*under;
        ui.Viewport.MoveToMapPosition(both ? map.PositionAdd(t.Position,dx/2,dy/2) : next,true);
    }

    // The goods have been carried off or the tree is down: the place tapped before can be reached now.
    string RetryRoute(uint id)
    {
        if(SiegeUI is not {} ui || ui.Game!=RoadGame || selectedSiege!=id || siegeDirect.Count==0 || siegeTrail.Count!=0 ||
            siegeBarriers.Count!=0 || Environment.TickCount64>=barrierUntil)return "";
        uint end=siegeDirect[^1];
        if(ui.Game.Tribocks.Find(w=>w.Index==id && w.Owner==ui.Player.Index) is not
            {Phase:SiegePhase.Idle or SiegePhase.Moving,Fighting:false} cart || cart.SensibleRoute(end) is not {} path)return "";
        ForgetBarriers();
        siegeTrail.AddRange(path);
        return end.ToString();
    }

    internal string SiegeTap(int x,int y,int mode,uint id)
    {
        if(mode==18)return RetryRoute(id);
        bool hover=mode==15;
        if(!hover) {
            // Still useful for felling exactly these trees.
            if(mode>=0 && mode!=17)ForgetBarriers();
            hoveredSiegeTile=Global.INVALID_MAPPOS;
            siegeTrail.Clear();
            if(siegeAim!=0 || selectingTrees)lastTargetCheck=0;
            selectingTrees=mode==17;
            siegeAim=0;
        }
        var ui=SiegeUI;
        if(mode<0 || ui==null || ui.IsBuildingRoad || ui.PopupBox?.Displayed==true || ui.Game!=RoadGame)return "";
        var game=ui.Game;
        float scale=1+Zoom*.5f;
        int px=(int)((x-480)/scale+480),py=(int)((y-320)/scale+320);
        var tile=ui.Viewport.PickTile(px,py);
        if(hover || mode==1)
        {
            if(hover && (selectedSiege!=id || hoveredSiegeTile==tile))return "";
            if(hover)hoveredSiegeTile=tile;
            siegeTrail.Clear();
            var cart=game.Tribocks.Find(w=>w.Index==id && w.Owner==ui.Player.Index);
            if(cart is not {Phase:SiegePhase.Idle or SiegePhase.Moving,Fighting:false})return "";
            // Pointing at a place shows a usable route only. The tap also shows the direct way and what blocks it.
            if(cart.SensibleRoute(tile,hover ? null : siegeBarriers,hover ? null : siegeDirect) is not {} path)
            {
                if(hover || siegeDirect.Count==0)return "";
                siegeStart=cart.RouteStart;
                barrierUntil=Environment.TickCount64+45000;
                return "!"+string.Join(',',siegeBarriers.Select(b=>(int)b.Kind).Distinct());
            }
            siegeTrail.AddRange(path);
            return tile.ToString();
        }
        var hit=ui.Viewport.PickObject(px,py);
        Tribock picked=null;
        if(mode!=1)foreach(var wagon in game.Tribocks)
        {
            var (a,b)=SiegePoint(wagon.Position,wagon);
            if(!wagon.Burning && Math.Abs(x-a)<22*scale && y>b-44*scale && y<b+7*scale)
            {picked=wagon;break;}
        }
        if(mode==0)
        {
            if (picked != null)
            {
                if (picked.Owner == ui.Player.Index && !picked.Built)
                {
                    PopupBox.OpenWagonSite(ui, picked);
                    return "site";
                }
                if (picked.Owner == ui.Player.Index) return SiegeInfo("own", picked.Index);
                if (!picked.CanPlanSortie(ui.Player.Index)) return "";
                ui.OpenPopup(PopupBox.Type.StartAttack);
                ui.PopupBox.PlanSortie(picked);
                return "attack";
            }
            foreach(var depot in game.Depots)
            {
                if(!depot.Enabled || depot.Owner!=ui.Player.Index)continue;
                var (fx,fy)=SiegePoint(depot.Position);
                var anchor=RoadCurve.Anchor(game,depot.Position);
                if(Math.Abs(x-fx-anchor.X*scale)<=17*scale &&
                    Math.Abs(y-fy-(anchor.Y-9)*scale)<=14*scale)
                {
                    ui.UpdateMapCursorPosition(depot.Position);
                    return SiegeInfo("depot",depot.Position);
                }
            }
            if(game.Map.HasFlag(hit))return SiegeInfo("depot",hit);
            if(game.Map.HasFlag(tile))return SiegeInfo("depot",tile);
            return game.Map.HasBuilding(hit)?SiegeInfo("repair",hit):"";
        }
        var t=game.Tribocks.Find(t=>t.Index==id && t.Owner==ui.Player.Index);
        if(t==null)return "";
        if(mode==17)
        {
            lastTargetCheck=0;
            if(x<0 || !t.CanOrderTrees)return "";
            // A marker at the trunk wins over a neighbouring tree's crown.
            uint tree=Global.INVALID_MAPPOS;
            float best=15*15;
            foreach(var candidate in siegeTargets.Concat(t.TreeQueue))
            {
                var (tx,ty)=SiegePoint(candidate);
                float dx=x-tx,dy=y-ty+(int)(9*scale);
                if(dx*dx+dy*dy>best)continue;
                best=dx*dx+dy*dy;
                tree=candidate;
            }
            bool Selectable(uint at)=>t.TreeQueue.Contains(at) || t.CanCutTree(at) && !t.ReservedTree(at);
            if(tree==Global.INVALID_MAPPOS)tree=Selectable(hit)?hit:tile;
            return Selectable(tree)?tree.ToString():"";
        }
        if(mode is 3 or 16)
        {
            volleyAim=mode==16;
            if(t.Phase!=SiegePhase.Ready)return "";
            siegeAim=id;
            lastTargetCheck=0;
            if(x<0)
            {
                ShowTarget(ui,t);
                return "";
            }
            if(!volleyAim && picked==null && ShipAt(ui,x,y,t.InSight) is {} prey)
            {
                siegeAim=0;
                return "s"+prey.Index;
            }
            uint at=picked?.Position ?? (game.Map.HasBuilding(hit)?hit:game.PickBuilding(tile,px,py));
            // A marked roof can overlap another building. Honour the closest ring first.
            float closest=12*12;
            foreach(var target in siegeTargets)
            {
                var (tx,ty)=SiegePoint(target);
                float dx=x-tx, dy=y-ty+(int)(TargetRise(target)*scale);
                float distance=dx*dx+dy*dy;
                if(distance>closest)continue;
                closest=distance;
                at=target;
            }
            if(!t.CanFireAt(at) || volleyAim && !CanJoin(game,t,at))return "";
            siegeAim=0;
            return at.ToString();
        }
        return "";
    }
}
