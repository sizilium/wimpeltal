/*
 * PopupBox.cs - Popup GUI component
 *
 * Copyright (C) 2013-2017  Jon Lund Steffensen
 * Copyright (C) 2018-2020  Robert Schneckenhaus
 *
 * This file is part of freeserf.net. freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see <http://www.gnu.org/licenses/>.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Wimpeltal.Localization;
using Wimpeltal.Network;

namespace Wimpeltal.UI
{
    using Wimpeltal.Data;
    using Wimpeltal.Serialize;
    using ResourceMap = Serialize.DirtyArrayWithEnumIndex<Resource.Type, uint>;

    // TODO: If stats should reflect the current state we have
    //       to redraw the stat popup from time to time.
    internal partial class PopupBox : Box
    {
        public enum Type
        {
            None = 0,
            Map,
            MapOverlay, // UNUSED 
            MineBuilding,
            BasicBld,
            BasicBldFlip,
            Adv1Bld,
            Adv2Bld,
            StatMenu,
            LegacyResourceStats,
            BuildingStats1,
            BuildingStats2,
            BuildingStats3,
            BuildingStats4,
            PlayerStatistics,
            ResourceStatistics,
            FoodProductionCycle,
            MaterialProductionCycle,
            SettlerStats,
            LegacyIdleStats,
            StartAttack,
            GroundAnalysis,
            LoadArchive,
            LoadSave,
            Type25,
            DiskMsg,
            SettlerMenu,
            FoodDistribution,
            PlanksAndSteelDistribution,
            CoalAndWheatDistribution,
            KnightLevel,
            TransportPriorities,
            QuitConfirm,
            NoSaveQuitConfirm,
            SettSelectFile, // UNUSED 
            Options,
            ExtendedOptions,
            ScrollOptions,
            GameInitOptions,
            ExtendedGameInitOptions,
            GameInitScrollOptions,
            CastleResources,
            MineOutput,
            OrderedBld,
            Defenders,
            TransportInfo,
            CastleSerfs,
            ResourceDirections,
            KnightSettings,
            InventoryPriorities,
            Bld1,
            Bld2,
            Bld3,
            Bld4,
            Message,
            BuildingStock,
            PlayerFaces,
            GameEnd,
            Demolish,
            JsCalib,
            JsCalibUpLeft,
            JsCalibDownRight,
            JsCalibCenter,
            CtrlsInfo,
            TutorialOrders,
            Carrier,
            Residence,
            BuildingStatsResidences,
            ArenaBuild,
            TrainingArena,
            GameMenu,
            BuildingStatsHospitality, MissionProgress
        }

        public enum BackgroundPattern
        {
            StripedGreen = 129,   // \\\.
            DiagonalGreen = 310,  // xxx
            CheckerdDiagonalBrown = 311,  // xxx
            PlaidAlongGreen = 312,  // ###
            StaresGreen = 313,       // * *
            SquaresGreen = 314,
            Construction = 131,  // many dots
            OverallComparison = 132,  // sword + building + land
            RuralProperties = 133,  // land
            Buildings = 134,  // buildings
            CombatPower = 135,  // sword
            Fish = 138,
            Pig = 139,
            Meat = 140,
            Eheat = 141,
            Flour = 142,
            Bread = 143,
            Lumber = 144,
            Plank = 145,
            Boat = 146,
            Stone = 147,
            Ironore = 148,
            Steel = 149,
            Coal = 150,
            Goldore = 151,
            Goldbar = 152,
            Sword = 162,
            Shield = 163
        }

        public enum Action
        {
            MinimapClick = 0,
            MinimapMode,
            MinimapRoads,
            MinimapBuildings,
            MinimapGrid,
            BuildFlag,
            BuildBuilding,
            BldFlipPage,
            ShowFoodProductionCycle,
            ShowMaterialProductionCycle,
            ShowPlayerStatistics,
            ShowBuildingStats,
            ShowSettlerStats,
            ShowResourceStatistics,
            LegacyShowResourceStats,
            LegacyShowIdleStats,
            ShowStatMenu,
            BuildingStatsFlip,
            CloseBox,
            PlayerStatisticsSetAspectAll,
            PlayerStatisticsSetAspectLand,
            PlayerStatisticsSetAspectBuildings,
            PlayerStatisticsSetAspectMilitary,
            PlayerStatisticsSetScale30Min,
            PlayerStatisticsSetScale120Min,
            PlayerStatisticsSetScale600Min,
            PlayerStatisticsSetScale3000Min,
            AttackingKnightsDec,
            AttackingKnightsInc,
            StartAttack,
            ShowFoodDistribution,
            ShowPlanksAndSteelDistribution,
            ShowCoalAndWheatDistribution,
            ShowKnightLevel,
            ShowTransportPriorities,
            ShowSettlerMenu,
            // Four adjacent actions per garrison row, ordered from front to interior.
            KnightLevelClosestMinDec,
            KnightLevelClosestMinInc,
            KnightLevelClosestMaxDec,
            KnightLevelClosestMaxInc,
            KnightLevelCloseMinDec,
            KnightLevelCloseMinInc,
            KnightLevelCloseMaxDec,
            KnightLevelCloseMaxInc,
            KnightLevelFarthestMinDec,
            KnightLevelFarthestMinInc,
            KnightLevelFarthestMaxDec,
            KnightLevelFarthestMaxInc,
            TransportPriorityToTop,
            TransportPriorityUp,
            TransportPriorityDown,
            TransportPriorityToBottom,
            QuitConfirm,
            QuitCancel,
            NoSaveQuitConfirm,
            SaveAndQuit,
            ShowQuit,
            ShowOptions,
            ShowExtendedOptions,
            ShowScrollOptions,
            ShowSave,
            CycleKnights,
            OptionsMessageCount,
            ShowSettSelectFile, // Unused 
            ShowStatSelectFile, // Unused 
            DefaultFoodDistribution,
            DefaultPlanksAndSteelDistribution,
            DefaultTransportPriorities,
            BuildStock,
            ShowCastleSerfs,
            ShowResourceDirections,
            SendPatrol,
            ShowCastleResources,
            SendGeologist,
            ResourceModeIn,
            ResourceModeStop,
            ResourceModeOut,
            SerfModeIn,
            SerfModeStop,
            SerfModeOut,
            ShowKnightSettings,
            ShowInventoryPriorities,
            PromoteCarrier,
            DefaultCoalAndWheatDistribution,
            SetCombatMode,
            SetCombatModeWeak,
            SetCombatModeStrong,
            AttackingSelectAll1,
            AttackingSelectAll2,
            AttackingSelectAll3,
            AttackingSelectAll4,
            MinimapBld1,
            MinimapBld2,
            MinimapBld3,
            MinimapBld4,
            MinimapBld5,
            MinimapBld6,
            MinimapBld7,
            MinimapBld8,
            MinimapBld9,
            MinimapBld10,
            MinimapBld11,
            MinimapBld12,
            MinimapBld13,
            MinimapBld14,
            MinimapBld15,
            MinimapBld16,
            MinimapBld17,
            MinimapBld18,
            MinimapBld19,
            MinimapBld20,
            MinimapBld21,
            MinimapBld22,
            MinimapBld23,
            MinimapBldFlag,
            MinimapBldNext,
            MinimapBldExit,
            CloseMessage,
            ShowPlayerFaces,
            MinimapScale,
            CloseGroundAnalysis,
            MergePaths,
            DecreaseCastleKnights,
            IncreaseCastleKnights,
            OptionsMusic,
            OptionsFullscreen,
            OptionsLanguagePrevious,
            OptionsLanguageNext,
            OptionsVolumeMinus,
            OptionsVolumePlus,
            OptionsPathwayScrolling,
            OptionsFastMapclick,
            OptionsFastBuilding,
            OptionsInvertScrolling,
            OptionsHideCursorWhileScrolling,
            OptionsResetCursorAfterScrolling,
            Demolish,
            OptionsSfx,
            Save,
            NewName,
            JumpToPlayer1,
            JumpToPlayer2,
            JumpToPlayer3,
            JumpToPlayer4,
            JumpToPlayer5,
            ReservedWorkerSearch, // Keep the following action numbers stable.
            ArenaRank1, ArenaRank2, ArenaRank3, ArenaRank4, ToggleConstructionPriority, ShowMissionProgress, SetCombatModeMiddle
        }

        Interface interf;
        ListSavedFiles fileList;
        TextInput fileField;

        public Type Box { get; private set; }
        Building demolitionTarget;
        FlagDemolition viaFlag;
        internal string FlagEffect => viaFlag?.Action.ToString() ?? "";

        internal int DemolitionType => Box == Type.TransportInfo
            ? (int)(interf.SelectedFlagBuilding?.BuildingType ?? 0)
            : wagonSite != null ? WagonSiteKind
            : demolitionTarget != null ? (int)demolitionTarget.BuildingType : 0;

        bool CanDemolishTarget() =>
            demolitionTarget != null && !demolitionTarget.IsBurning &&
            demolitionTarget.BuildingType != Building.Type.Castle &&
            interf.AccessRights == Viewer.Access.Player && demolitionTarget.Player == interf.Player.Index &&
            interf.Game.TakesOrders(interf.Player) &&
            ReferenceEquals(viaFlag != null && interf.MapCursorPosition == viaFlag.Flag.Position
                ? interf.SelectedFlagBuilding : interf.Game.GetBuildingAtPosition(interf.MapCursorPosition), demolitionTarget);
        public MinimapGame MiniMap { get; }

        readonly BuildingButton[] buildings = new BuildingButton[9];
        internal uint CarrierIndex { get; set; }
        readonly Button flipButton = null;
        readonly Dictionary<Icon, bool> icons = new Dictionary<Icon, bool>(); // value: in use
        readonly Dictionary<Button, bool> buttons = new Dictionary<Button, bool>(); // value: in use
        readonly Dictionary<TextField, bool> texts = new Dictionary<TextField, bool>(); // value: in use
        readonly SlideBar[] slideBars = new SlideBar[5];
        const int SlideBarFactor = 1310;
        TextField clickableTextField = null;
        readonly Render.IColoredRect[] playerFaceBackgrounds = new Render.IColoredRect[Game.MAX_PLAYER_COUNT];

        uint CurrentTransportPriorityItem = 0u;
        uint CurrentInventoryPriorityItem = 0u;
        int currentResourceForStatistics = 0;
        int currentPlayerStatisticsMode = 0;
        int iconLayer = 0;
        /* The current click is a special click (right button held). */
        bool specialClick = false;

        static readonly int[] Bld1ClickMap = new int[]
        {
            (int)Action.MinimapBld1, 0, 0, 64, 51,
            (int)Action.MinimapBld2, 64, 0, 48, 51,
            (int)Action.MinimapBld3, 16, 64, 32, 32,
            (int)Action.MinimapBld4, 48, 60, 64, 71,
            (int)Action.MinimapBldFlag, 25, 110, 16, 34,
            (int)Action.MinimapBldNext, 0, 128, 16, 16,
            (int)Action.MinimapBldExit, 112, 128, 16, 16
        };

        static readonly int[] Bld2ClickMap = new int[]
        {
            (int)Action.MinimapBld5, 0, 0, 64, 56,
            (int)Action.MinimapBld6, 64, 0, 32, 51,
            (int)Action.MinimapBld7, 0, 64, 64, 32,
            (int)Action.MinimapBld8, 64, 64, 32, 32,
            (int)Action.MinimapBld9, 96, 60, 32, 36,
            (int)Action.MinimapBld10, 32, 104, 32, 36,
            (int)Action.MinimapBld11, 64, 104, 32, 36,
            (int)Action.MinimapBldNext, 0, 128, 16, 16,
            (int)Action.MinimapBldExit, 112, 128, 16, 16
        };

        static readonly int[] Bld3ClickMap = new int[]
        {
            (int)Action.MinimapBld12, 0, 0, 64, 48,
            (int)Action.MinimapBld13, 64, 0, 64, 48,
            (int)Action.MinimapBld14, 0, 56, 32, 34,
            (int)Action.MinimapBld15, 32, 86, 32, 54,
            (int)Action.MinimapBld16, 64, 56, 64, 34,
            (int)Action.MinimapBld17, 64, 100, 48, 40,
            (int)Action.MinimapBldNext, 0, 128, 16, 16,
            (int)Action.MinimapBldExit, 112, 128, 16, 16
        };

        static readonly int[] Bld4ClickMap = new int[]
        {
            (int)Action.MinimapBld18, 0, 0, 32, 64,
            (int)Action.MinimapBld19, 32, 0, 32, 64,
            (int)Action.MinimapBld20, 61, 0, 35, 64,
            (int)Action.MinimapBld21, 96, 0, 32, 64,
            (int)Action.MinimapBld22, 16, 95, 48, 41,
            (int)Action.MinimapBld23, 64, 95, 48, 41,
            (int)Action.MinimapBldNext, 0, 128, 16, 16,
            (int)Action.MinimapBldExit, 112, 128, 16, 16
        };

        /* Game end: 0 result picture, 1 result text, 2 mission picture. */
        int gameEndStage = 0;

        static UI.BackgroundPattern[] backgrounds = null;

        internal static string GetSaveTarget(string folder, GameStore.SaveInfo selection, string input)
        {
            if (selection != null)
                return selection.Path;

            string name = Path.GetFileName(input.Trim());
            if (!name.EndsWith(".save", StringComparison.OrdinalIgnoreCase))
                name += ".save";
            return string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name)) ? null : Path.Combine(folder, name);
        }

        void SaveCurrentGame()
        {
            var target = GetSaveTarget(fileList.GetFolderPath(), fileList.GetSelected(), fileField.Text);
            if (target == null)
            {
                // A name is needed (otherwise the file would be named ".save").
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                fileField.SetFocused();
                return;
            }

            if (GameManager.Instance.SaveCurrentGame(target))
            {
                interf.ClosePopup();
            }

            // TODO: status messages, sounds?
        }

        static void InitBackgrounds(Render.ISpriteFactory spriteFactory)
        {
            if (backgrounds != null)
                return;

            var patterns = Enum.GetValues(typeof(BackgroundPattern));
            int index = 0;

            backgrounds = new UI.BackgroundPattern[patterns.Length];

            foreach (BackgroundPattern pattern in patterns)
            {
                if (pattern >= BackgroundPattern.OverallComparison && pattern <= BackgroundPattern.CombatPower)
                    backgrounds[index++] = UI.BackgroundPattern.CreatePlayerStatisticPopupBoxBackground(spriteFactory, (uint)pattern);
                else if (pattern >= BackgroundPattern.Fish && pattern <= BackgroundPattern.Shield)
                    backgrounds[index++] = UI.BackgroundPattern.CreateResourceStatisticPopupBoxBackground(spriteFactory, (uint)pattern);
                else
                    backgrounds[index++] = UI.BackgroundPattern.CreatePopupBoxBackground(spriteFactory, 320u + (uint)pattern);
            }
        }

        void InitPlayerFaceBackgrounds(Render.IColoredRectFactory coloredRectFactory)
        {
            for (int i = 0; i < Game.MAX_PLAYER_COUNT; ++i)
            {
                var playerColor = PlayerInfo.PlayerColors[i];
                var color = new Render.Color()
                {
                    R = playerColor.Red,
                    G = playerColor.Green,
                    B = playerColor.Blue,
                    A = 255
                };

                playerFaceBackgrounds[i] = coloredRectFactory.Create(64, 72, color, 1);
            }
        }

        protected internal override void UpdateParent()
        {
            base.UpdateParent();

            for (int i = 0; i < Game.MAX_PLAYER_COUNT; ++i)
            {
                playerFaceBackgrounds[i].DisplayLayer = (byte)(BaseDisplayLayer + 10);
            }
        }

        static bool FileInputFilter(char key, TextInput textInput)
        {
            if (
                (key >= '0' && key <= '9') ||
                (key >= 'a' && key <= 'z') ||
                (key >= 'A' && key <= 'Z') ||
                key == 'Ä' || key == 'Ö' || key == 'Ü' ||
                key == 'ä' || key == 'ö' || key == 'ü' ||
                key == ' ' || key == '-' || key == '@' || key == '.' ||
                key == '#' || key == '!' || key == '~' ||
                key == ',' || key == ';' || key == '+' ||
                key == '_' || key == '=' || key == '$'
            )
            {
                return true;
            }

            return false;
        }

        public PopupBox(Interface interf)
            : base
            (
                  interf,
                  UI.BackgroundPattern.CreatePopupBoxBackground(interf.RenderView.SpriteFactory, 320u + (uint)BackgroundPattern.StripedGreen),
                  Border.CreatePopupBoxBorder(interf.RenderView.SpriteFactory)
            )
        {
            InitBackgrounds(interf.RenderView.SpriteFactory);
            InitPlayerFaceBackgrounds(interf.RenderView.ColoredRectFactory);

            this.interf = interf;
            MiniMap = new MinimapGame(interf, interf.Game);
            fileList = new ListSavedFiles(interf);
            fileField = new TextInput(interf, 6, Render.TextRenderType.NewUI) { SingleLine = true, MaxLength = 128 };

            CurrentTransportPriorityItem = 8;
            CurrentInventoryPriorityItem = 15;
            currentResourceForStatistics = 7;
            currentPlayerStatisticsMode = 0;

            // Initialize minimap 
            MiniMap.SetSize(128, 128);
            AddChild(MiniMap, 8, 8, false);

            // Leave a gap above the file name input so both can be distinguished.
            fileList.SetSize(124, 97);
            fileList.SetSelectionHandler((GameStore.SaveInfo item) =>
            {
                fileField.Text = item.Name;
            });
            fileField.TextChanged += _ => fileList.ClearSelection();
            AddChild(fileList, 10, 22, false);

            fileField.Padding = new Position(3, 2);
            fileField.SetSize(124, 13);
            fileField.SetFilter(FileInputFilter);
            AddChild(fileField, 10, 123, false);

            flipButton = new Button(interf, 16, 16, Data.Resource.Icon, 61u, 1);
            flipButton.Clicked += FlipButton_Clicked;
            AddChild(flipButton, 0, 0, false);

            for (int i = 0; i < slideBars.Length; ++i)
            {
                slideBars[i] = new SlideBar(interf, 20); // should always be in front of other elements
                slideBars[i].FillChanged += PopupBox_SlideBarFillChanged;
                AddChild(slideBars[i], 0, 0, false);
            }

            InitBuildings();

            InitRenderComponents();
        }

        private void FlipButton_Clicked(object sender, Button.ClickEventArgs args)
        {
            // TODO

            switch (Box)
            {
                case Type.BasicBldFlip:
                    SetBox(Type.Adv1Bld);
                    break;
                case Type.Adv1Bld:
                    SetBox(Type.Adv2Bld);
                    break;
                case Type.Adv2Bld:
                    SetBox(Type.ArenaBuild);
                    break;
                case Type.ArenaBuild:
                    SetBox(Type.BasicBldFlip);
                    break;
                    // TODO ...
            }
        }

        void PopupBox_SlideBarFillChanged(object sender, System.EventArgs args)
        {
            int index = -1;

            for (int i = 0; i < slideBars.Length; ++i)
            {
                if (slideBars[i] == sender)
                {
                    index = i;
                    break;
                }
            }

            if (index == -1)
                return;

            HandleSlideBarClick(index);
        }

        void HandleSlideBarClick(int index) => ApplyPriority(index, (uint)slideBars[index].Fill * SlideBarFactor);

        void ApplyPriority(int index, uint realAmount)
        {
            if (interf.AccessRights != Viewer.Access.Player)
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                SetRedraw(); // redraw the slidebar
                return;
            }

            var player = interf.Player;

            switch (Box)
            {
                case Type.FoodDistribution:
                    if (index == 0) // stonemine food
                    {
                        player.FoodStonemine = realAmount;
                        SendClientSettingChange(UserActionGameSetting.FoodStonemine, (ushort)realAmount);
                    }
                    else if (index == 1) // coalmine food
                    {
                        player.FoodCoalmine = realAmount;
                        SendClientSettingChange(UserActionGameSetting.FoodCoalmine, (ushort)realAmount);
                    }
                    else if (index == 2) // ironmine food
                    {
                        player.FoodIronmine = realAmount;
                        SendClientSettingChange(UserActionGameSetting.FoodIronmine, (ushort)realAmount);
                    }
                    else if (index == 3) // goldmine food
                    {
                        player.FoodGoldmine = realAmount;
                        SendClientSettingChange(UserActionGameSetting.FoodGoldmine, (ushort)realAmount);
                    }
                    else if (index == 4) player.BeerTavern = realAmount;
                    else if (index == 5) player.BeerMilitary = realAmount;
                    break;
            }
        }

        void HandleButtonClick(object buttonTag, int x, int y)
        {
            if (buttonTag is Resource.Type resource)
            {
                if (Box == Type.ResourceStatistics)
                {
                    currentResourceForStatistics = (int)resource + 1;
                    SetBox(Type.ResourceStatistics);
                }
                else if (interf.AccessRights != Viewer.Access.Player)
                    PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                else
                {
                    SelectPriorityItem(resource);
                    SetRedraw();
                }
                return;
            }

            var action = (Action)buttonTag;

            if (action == Action.CycleKnights ||
                action == Action.ResourceModeIn ||
                action == Action.ResourceModeStop ||
                action == Action.ResourceModeOut ||
                action == Action.SerfModeIn ||
                action == Action.SerfModeStop ||
                action == Action.SerfModeOut ||
                action == Action.MergePaths)
                return; // needs double click

            HandleAction(action, x, y);
        }

        void HandleButtonDoubleClick(object buttonTag, int x, int y)
        {
            var action = (Action)buttonTag;

            if (action == Action.MinimapBuildings)
            {
                // A special click opens the building filter (as the original).
                SetBox(Type.Bld1);
                return;
            }

            if (action != Action.CycleKnights &&
                action != Action.ResourceModeIn &&
                action != Action.ResourceModeStop &&
                action != Action.ResourceModeOut &&
                action != Action.SerfModeIn &&
                action != Action.SerfModeStop &&
                action != Action.SerfModeOut &&
                action != Action.MergePaths)
                return; // needs single click

            HandleAction(action, x, y);
        }

        void InitRenderComponents()
        {
            // TODO
        }

        public void Show(Type box)
        {
            if (box == Type.GameEnd)
            {
                /* No result picture in a demo game. */
                gameEndStage = interf.Game.GameTypeValue == (int)Game.GameType.Demo ? 1 : 0;
            }

            SetBox(box);
            Displayed = true;
        }

        public void Hide()
        {
            SetBox(Type.None);
            Displayed = false;
        }

        void SetBox(Type box)
        {
            if (box != Type.StartAttack || Box != Type.StartAttack)
            {
                escortChoices.Clear();
                sortieTarget = null;
            }
            if (box != Type.Demolish) wagonSite = null;
            if (interf.AccessRights == Viewer.Access.RestrictedSpectator)
            {
                switch (box)
                {
                    case Type.CastleResources:
                    case Type.CastleSerfs:
                    case Type.Demolish:
                    case Type.Adv1Bld:
                    case Type.Adv2Bld:
                    case Type.ArenaBuild:
                    case Type.BasicBld:
                    case Type.BasicBldFlip:
                    case Type.MineBuilding:
                    case Type.GroundAnalysis:
                    case Type.ResourceDirections:
                    case Type.StartAttack:
                        interf.ClosePopup();
                        return;
                    case Type.FoodDistribution:
                    case Type.InventoryPriorities:
                    case Type.KnightLevel:
                    case Type.KnightSettings:
                    case Type.ResourceStatistics:
                    case Type.SettlerStats:
                    case Type.TransportPriorities:
                    case Type.BuildingStats1:
                    case Type.BuildingStats2:
                    case Type.BuildingStats3:
                    case Type.BuildingStats4:
                    case Type.BuildingStatsResidences:
                    case Type.BuildingStatsHospitality:
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                        return;
                    case Type.BuildingStock:
                    case Type.MineOutput:
                    case Type.Defenders:
                        // TODO: not sure about these
                        break;
                }
            }
            else if (interf.AccessRights == Viewer.Access.Spectator)
            {
                switch (box)
                {
                    case Type.Demolish:
                    case Type.Adv1Bld:
                    case Type.Adv2Bld:
                    case Type.ArenaBuild:
                    case Type.BasicBld:
                    case Type.BasicBldFlip:
                    case Type.MineBuilding:
                    case Type.GroundAnalysis:
                    case Type.StartAttack:
                        interf.ClosePopup();
                        return;
                }
            }

            Box = box;
            demolitionTarget = null;
            viaFlag = null;
            if (box is Type.Demolish or Type.CastleResources or Type.Defenders or Type.BuildingStock
                or Type.Residence or Type.TrainingArena or Type.MineOutput or Type.OrderedBld)
            {
                demolitionTarget = (box == Type.Demolish ? interf.SelectedFlagBuilding : null)
                    ?? interf.Game.GetBuildingAtPosition(interf.MapCursorPosition);
                if (box == Type.Demolish)
                    viaFlag = FlagDemolition.ForBuilding(demolitionTarget, interf.Player);
                if (!CanDemolishTarget() || (box != Type.Demolish && demolitionTarget.Index != interf.Player.SelectedObjectIndex))
                    demolitionTarget = null;
            }

            MiniMap.ShowsMap = box == Type.Map && !interf.RenderView.UseExternalPopupMenus;
            // The charts start one pixel lower than the map so that they end at the x axis (#152).
            MiniMap.MoveTo(8, box == Type.Map ? 8 : 9);
            MiniMap.Displayed = MiniMap.ShowsMap || box == Type.ResourceStatistics ||
                (box == Type.PlayerStatistics && !interf.RenderView.UseExternalPopupMenus);
            bool nativeSave = box == Type.LoadSave && !interf.RenderView.UseExternalPopupMenus;
            fileList.Displayed = nativeSave;
            fileField.Displayed = nativeSave;

            if (nativeSave)
            {
                fileList.ClearSelection();
                fileField.Text = string.Empty;
                fileList.Update();
                // The user can type the save game name directly.
                fileField.SetFocused();
            }
            else if (fileField.Focused)
            {
                LooseFocus();
            }

            SetBackground(BackgroundFromType());

            bool showPlayerFaceBackgrounds = box == Type.PlayerFaces;

            for (int i = 0; i < Game.MAX_PLAYER_COUNT; ++i)
            {
                playerFaceBackgrounds[i].Visible = showPlayerFaceBackgrounds;
            }

            SetRedraw();
        }

        UI.BackgroundPattern BackgroundFromType()
        {
            BackgroundPattern pattern = BackgroundPattern.StripedGreen;

            switch (Box)
            {
                case Type.None:
                    return null;
                default:
                case Type.Map:
                case Type.MapOverlay: // UNUSED 
                    break; // no background, but just use default from above
                case Type.MineBuilding:
                case Type.BasicBld:
                case Type.BasicBldFlip:
                case Type.Adv1Bld:
                case Type.Adv2Bld:
                case Type.ArenaBuild:
                case Type.StartAttack:
                    pattern = BackgroundPattern.Construction;
                    break;
                case Type.GroundAnalysis:
                case Type.StatMenu:
                case Type.MissionProgress:
                case Type.BuildingStats1:
                case Type.BuildingStats2:
                case Type.BuildingStats3:
                case Type.BuildingStats4:
                case Type.BuildingStatsResidences:
                case Type.BuildingStatsHospitality:
                case Type.FoodProductionCycle:
                case Type.MaterialProductionCycle:
                case Type.SettlerStats:
                case Type.PlayerFaces:
                case Type.GameEnd:
                    // TODO: maybe some of those have different background pattern
                    pattern = BackgroundPattern.StripedGreen;
                    break;
                case Type.SettlerMenu:
                case Type.GameMenu:
                case Type.FoodDistribution:
                case Type.KnightLevel:
                case Type.TransportPriorities:
                case Type.InventoryPriorities:
                case Type.KnightSettings:
                    pattern = BackgroundPattern.CheckerdDiagonalBrown;
                    break;
                case Type.QuitConfirm:
                case Type.NoSaveQuitConfirm:
                case Type.Options:
                case Type.ExtendedOptions:
                case Type.ScrollOptions:
                case Type.GameInitOptions:
                case Type.ExtendedGameInitOptions:
                case Type.GameInitScrollOptions:
                case Type.LoadSave:
                    pattern = BackgroundPattern.DiagonalGreen;
                    break;
                case Type.Message:
                case Type.SettSelectFile: // UNUSED 
                case Type.LoadArchive:
                case Type.Type25:
                case Type.JsCalib:
                case Type.JsCalibUpLeft:
                case Type.JsCalibDownRight:
                case Type.JsCalibCenter:
                case Type.CtrlsInfo:
                    // TODO: these are unknown? check later and add the right pattern!
                    break;
                case Type.Demolish:
                    pattern = BackgroundPattern.SquaresGreen;
                    break;
                case Type.Bld1:
                case Type.Bld2:
                case Type.Bld3:
                case Type.Bld4:
                    pattern = BackgroundPattern.StaresGreen;
                    break;
                case Type.CastleResources:
                case Type.MineOutput:
                case Type.OrderedBld:
                case Type.Defenders:
                case Type.TransportInfo:
                case Type.CastleSerfs:
                case Type.ResourceDirections:
                case Type.BuildingStock:
                    pattern = BackgroundPattern.PlaidAlongGreen;
                    break;
                case Type.ResourceStatistics:
                    // The original resource backgrounds end at Shield.
                    pattern = currentResourceForStatistics > (int)Resource.Type.Shield + 1
                        ? BackgroundPattern.StripedGreen : BackgroundPattern.Fish + currentResourceForStatistics - 1;
                    break;
                case Type.PlayerStatistics:
                    pattern = BackgroundPattern.OverallComparison + ((currentPlayerStatisticsMode >> 2) & 3);
                    break;
                case Type.DiskMsg: // save/load success or error
                    pattern = BackgroundPattern.StaresGreen;
                    break;
            }

            int index = Array.IndexOf(Enum.GetValues(typeof(BackgroundPattern)), pattern);

            return backgrounds[index];
        }


        #region Buildings

        void InitBuildings()
        {
            for (int i = 0; i < buildings.Length; ++i)
            {
                buildings[i] = new BuildingButton(interf, 0, 0, 128u, 1);
                buildings[i].Clicked += PopupBox_BuildingClicked;
                AddChild(buildings[i], 0, 0, false);
            }
        }

        private void PopupBox_BuildingClicked(object sender, Button.ClickEventArgs args)
        {
            HandleBuildingClick((sender as BuildingButton).Tag, args.X, args.Y);
        }

        void ShowBuildings(int num)
        {
            for (int i = 0; i < buildings.Length; ++i)
            {
                buildings[i].Displayed = i < num;
            }
        }

        void SetFlag(int index, int x, int y)
        {
            var data = interf.RenderView.DataSource;
            var playerIndex = interf.Player.Index;

            buildings[index].Tag = Map.Object.Flag;

            SetBuilding(index, x, y, 128 + playerIndex, data.GetSpriteInfo(Data.Resource.MapObject, 128u));
        }

        void SetBuilding(int index, int x, int y, Building.Type type)
        {
            uint spriteIndex = Render.RenderBuilding.MapBuildingSprite[(int)type];
            var data = interf.RenderView.DataSource;
            var spriteInfo = data.GetSpriteInfo(Data.Resource.MapObject, spriteIndex);

            buildings[index].Tag = type;

            SetBuilding(index, x, y, spriteIndex, spriteInfo);
        }

        void SetBuilding(int index, int x, int y, uint spriteIndex, SpriteInfo spriteInfo)
        {
            buildings[index].SetSpriteIndex(spriteIndex);
            buildings[index].MoveTo(x, y);
            buildings[index].Resize(spriteInfo.Width, spriteInfo.Height);
        }

        #endregion


        #region Slidebars

        void ClearSlideBars()
        {
            for (int i = 0; i < slideBars.Length; ++i)
                slideBars[i].Displayed = false;
        }

        #endregion


        #region Texts

        void SetNumberText(int x, int y, uint number)
        {
            if (number >= 1000)
            {
                SetIcon(x, y, 213u);
                SetIcon(x + 8, y, 214u);
                SetIcon(x + 16, y, 215u);
            }
            else
            {
                SetText(x, y, number.ToString(), Render.TextRenderType.LegacySpecialDigits);
            }
        }

        TextField SetText(int x, int y, string text, Render.TextRenderType renderType = Render.TextRenderType.Legacy)
        {
            // check if there is a free text
            foreach (var textField in texts.Keys.ToList())
            {
                if (texts[textField] == false)
                {
                    textField.Text = text;
                    textField.MoveTo(x, y);
                    textField.SetRenderType(renderType);
                    textField.Displayed = Displayed;
                    texts[textField] = true;
                    return textField;
                }
            }

            var newText = new TextField(interf, 1, 8, renderType);

            newText.Text = text;
            newText.Displayed = Displayed;
            AddChild(newText, x, y, true);

            texts.Add(newText, true);

            return newText;
        }

        internal static IEnumerable<(int X, int Y, string Text)> GetTextLayout(
            string text, params (int X, int Y)[] positions)
        {
            var lines = text.Split('\n');
            if (lines.Length != positions.Length)
                MessageText.ReportLayoutError("fixed popup text", $"has {lines.Length} lines for {positions.Length} fixed positions");

            for (int i = 0; i < positions.Length; ++i)
                yield return (positions[i].X, positions[i].Y, lines[i]);
        }

        internal static IEnumerable<(int X, int Y, string Text)> GetWrappedLabelLayout(
            string text, int x, int columns, params int[] rows)
        {
            var lines = MessageText.Wrap(text, columns, rows.Length, "compact popup label");
            for (int i = 0; i < lines.Length; ++i)
                yield return (x, rows[i], lines[i]);
        }

        void SetWrappedLabel(string text, int x, int columns, params int[] rows)
        {
            foreach (var line in GetWrappedLabelLayout(text, x, columns, rows))
                SetText(line.X, line.Y, line.Text);
        }

        internal static IEnumerable<(int X, int Y, string Text)> GetCenteredTextLayout(
            string text, params int[] rows)
        {
            foreach (var line in GetTextLayout(text, rows.Select(y => (8, y)).ToArray()))
            {
                int width = line.Text.Length * 8;
                if (width > 128)
                    MessageText.ReportLayoutError("centered popup text", $"needs {width} pixels but only 128 fit");
                yield return (8 + (128 - width) / 2, line.Y, line.Text);
            }
        }

        void SetCenteredText(string text, params int[] rows)
        {
            foreach (var line in GetCenteredTextLayout(text, rows))
                SetText(line.X, line.Y, line.Text);
        }

        internal static IEnumerable<(int X, int Y, string Text)> GetCenteredParagraphLayout(
            string text, params int[] rows)
        {
            var lines = MessageText.Wrap(text, MessageText.Columns, rows.Length, "centered popup paragraph");
            return GetCenteredTextLayout(string.Join("\n", lines), rows.Take(lines.Length).ToArray());
        }

        void SetCenteredParagraph(string text, params int[] rows)
        {
            foreach (var line in GetCenteredParagraphLayout(text, rows))
                SetText(line.X, line.Y, line.Text);
        }

        internal static IEnumerable<(int X, int Y, string Text)> GetParagraphLayout(
            string text, int x, int y, int maxLines, string context)
        {
            var lines = MessageText.Wrap(text, MessageText.Columns, maxLines, context);
            for (int i = 0; i < lines.Length; ++i)
                yield return (x, y + i * MessageText.LineHeight, lines[i]);
        }

        void SetParagraph(string text, int x, int y, int maxLines, string context)
        {
            foreach (var line in GetParagraphLayout(text, x, y, maxLines, context))
                SetText(line.X, line.Y, line.Text);
        }

        internal static string FormatPercentage(long value) =>
            string.Format(CultureInfo.CurrentCulture, Strings.Popup_Percentage, value);

        internal static string FormatTutorialTitle(int level) =>
            string.Format(CultureInfo.CurrentCulture, Strings.Popup_TutorialTitle, level);

        void ClearTexts()
        {
            foreach (var text in texts.Keys.ToList())
            {
                texts[text] = false;
                text.Displayed = false;
            }
        }

        #endregion


        #region Icons

        void SetBuildingIcon(int x, int y, Building.Type buildingType)
        {
            SetBuildingIcon(x, y, Render.RenderBuilding.MapBuildingSprite[(int)buildingType]);
        }

        void SetBuildingIcon(int x, int y, uint spriteIndex)
        {
            SetIcon(x, y, spriteIndex, Data.Resource.MapObject, true);
        }

        void SetFlagIcon(int x, int y)
        {
            var playerIndex = interf.Player.Index;

            SetBuildingIcon(x, y, 128u + playerIndex);
        }

        void SetIcon(int x, int y, uint spriteIndex, Data.Resource resourceType = Data.Resource.Icon, bool building = false,
            uint? atlasIndex = null)
        {
            var info = interf.RenderView.DataSource.GetSpriteInfo(resourceType, spriteIndex);
            spriteIndex = atlasIndex ?? spriteIndex;
            byte displayLayer = (byte)(Math.Min(255, iconLayer++));

            // check if there is a free icon
            foreach (var icon in icons.Keys.ToList())
            {
                if (icons[icon] == false)
                {
                    if (building == icon is BuildingIcon)
                    {
                        icon.SetSpriteIndex(resourceType, spriteIndex);
                        icon.Resize(info.Width, info.Height);
                        icon.MoveTo(x, y);
                        icon.Displayed = Displayed;
                        icon.SetDisplayLayerOffset(displayLayer);
                        icons[icon] = true;
                        return;
                    }
                }
            }

            var newIcon = (building) ? new BuildingIcon(interf, info.Width, info.Height, spriteIndex, displayLayer) :
                new Icon(interf, info.Width, info.Height, resourceType, spriteIndex, displayLayer);

            ++iconLayer;

            newIcon.Displayed = Displayed;
            AddChild(newIcon, x, y, true);

            icons.Add(newIcon, true);
        }

        void ClearIcons()
        {
            foreach (var icon in icons.Keys.ToList())
            {
                icons[icon] = false;
                icon.Displayed = false;
            }

            iconLayer = 0;
        }

        #endregion


        #region Buttons

        void UpdateButtonHandlers(Button button, bool doubleClick)
        {
            button.Clicked -= PopupBox_ButtonClicked;
            button.DoubleClicked -= PopupBox_ButtonDoubleClicked;

            if (doubleClick)
                button.DoubleClicked += PopupBox_ButtonDoubleClicked;
            else
                button.Clicked += PopupBox_ButtonClicked;
        }

        void SetButton(int x, int y, uint spriteIndex, object tag, bool doubleClick = false, Data.Resource resourceType = Data.Resource.Icon)
        {
            var info = interf.RenderView.DataSource.GetSpriteInfo(resourceType, spriteIndex);
            byte displayLayer = (byte)(Math.Min(255, iconLayer++));

            // check if there is a free button
            foreach (var button in buttons.Keys.ToList())
            {
                if (buttons[button] == false)
                {
                    button.Tag = tag;
                    button.SetSpriteIndex(resourceType, spriteIndex);
                    button.Resize(info.Width, info.Height);
                    button.MoveTo(x, y);
                    button.Displayed = Displayed;
                    button.SetDisplayLayerOffset(displayLayer);
                    UpdateButtonHandlers(button, doubleClick);
                    buttons[button] = true;
                    return;
                }
            }

            var newButton = new Button(interf, info.Width, info.Height, resourceType, spriteIndex, displayLayer);

            newButton.Tag = tag;
            newButton.Displayed = Displayed;
            UpdateButtonHandlers(newButton, doubleClick);         
            AddChild(newButton, x, y, true);

            buttons.Add(newButton, true);
        }

        // A button that reacts to a normal click and to a special click
        // (right button held) with different actions.
        void SetButtonWithSpecialClick(int x, int y, uint spriteIndex, object tag, Data.Resource resourceType = Data.Resource.Icon)
        {
            var info = interf.RenderView.DataSource.GetSpriteInfo(resourceType, spriteIndex);
            byte displayLayer = (byte)(Math.Min(255, iconLayer++));

            // check if there is a free button
            foreach (var button in buttons.Keys.ToList())
            {
                if (buttons[button] == false)
                {
                    button.Tag = tag;
                    button.SetSpriteIndex(resourceType, spriteIndex);
                    button.Resize(info.Width, info.Height);
                    button.MoveTo(x, y);
                    button.Displayed = Displayed;
                    button.SetDisplayLayerOffset(displayLayer);
                    button.Clicked -= PopupBox_ButtonClicked;
                    button.DoubleClicked -= PopupBox_ButtonDoubleClicked;
                    button.Clicked += PopupBox_ButtonClicked;
                    button.DoubleClicked += PopupBox_ButtonDoubleClicked;
                    buttons[button] = true;
                    return;
                }
            }

            var newButton = new Button(interf, info.Width, info.Height, resourceType, spriteIndex, displayLayer);

            newButton.Tag = tag;
            newButton.Displayed = Displayed;
            newButton.Clicked += PopupBox_ButtonClicked;
            newButton.DoubleClicked += PopupBox_ButtonDoubleClicked;
            AddChild(newButton, x, y, true);

            buttons.Add(newButton, true);
        }

        private void PopupBox_ButtonDoubleClicked(object sender, Button.ClickEventArgs args)
        {
            HandleButtonDoubleClick((sender as Button).Tag, args.X, args.Y);
        }

        private void PopupBox_ButtonClicked(object sender, Button.ClickEventArgs args)
        {
            HandleButtonClick((sender as Button).Tag, args.X, args.Y);
        }

        void ClearButtons()
        {
            foreach (var button in buttons.Keys.ToList())
            {
                buttons[button] = false;
                button.Displayed = false;
            }
        }

        #endregion


        // Get the sprite number for a face
        static uint GetPlayerFaceSprite(PlayerFace face)
        {
            // This also handles the additional multiplayer faces.
            return face.GetGraphicIndex();
        }

        void DrawMapBox()
        {
            MiniMap.SetSize(128, 128);

            SetButton(8, 137, (uint)MiniMap.GetOwnershipMode(), Action.MinimapMode);
            SetButton(40, 137, MiniMap.DrawRoads ? 3u : 4u, Action.MinimapRoads);
            if (MiniMap.GetAdvanced() >= 0)
                SetButtonWithSpecialClick(72, 137, MiniMap.GetAdvanced() == 0 ? 306u : 305u, Action.MinimapBuildings);
            else
                SetButtonWithSpecialClick(72, 137, MiniMap.DrawBuildings ? 5u : 6u, Action.MinimapBuildings);

            SetButton(120, 137, MiniMap.GetScale() == 1 ? 91u : 92u, Action.MinimapScale);

            MiniMap.UpdateMinimap(true);
        }

        void DrawCarrierBox()
        {
            var carrier = interf.Game.GetSerf(CarrierIndex);
            if (carrier?.Player != interf.Player?.Index || carrier?.SerfType != Serf.Type.Transporter)
            {
                interf.ClosePopup();
                return;
            }

            var status = CurrentCarrierStatus(carrier);
            bool helper = status is CarrierStatus.Helper or CarrierStatus.FastHelper;
            SetText(8, 15, helper ? Strings.Popup_CarrierHelper : Strings.Popup_CarrierTitle);
            if (helper)
                SetParagraph(Strings.Popup_CarrierHelperInfo, 8, 36, 5, "carrier helper");
            else
                SetParagraph(Strings.Popup_CarrierSpeed, 8, 36, 3, "carrier walking speed");

            if (status == CarrierStatus.Advanced)
                SetParagraph(Strings.Popup_CarrierAdvanced, 8, 76, 3, "advanced carrier");
            else if (status == CarrierStatus.Training)
                SetParagraph(Strings.Popup_CarrierTraining, 8, 76, 3, "carrier training");
            else if (status == CarrierStatus.Available)
            {
                SetText(33, 106, Strings.Popup_PromoteCarrier);
                SetButton(10, 103, 288u, Action.PromoteCarrier);
            }
            else if (status == CarrierStatus.NoHouse)
                SetParagraph(Strings.Popup_CarrierNoResidence, 8, 76, 6, "no free residence");

            SetButton(120, 137, 60u, Action.CloseBox);
        }

        void DrawResidenceBox()
        {
            var house = interf.Game.GetBuilding(interf.Player.SelectedObjectIndex);
            if (house?.CanTrainCarrier != true)
            {
                interf.ClosePopup();
                return;
            }

            SetText(8, 15, Strings.Popup_ResidenceTitle);
            bool occupied = house.AssignedRoadCarrier != null;
            SetBuilding(0, 53, 39, Building.Type.Residence);
            if (occupied)
                buildings[0].SetSpriteIndex(Render.CustomSprites.ResidenceOccupiedIndex);
            ShowBuildings(1);
            if (occupied) SetIcon(16, 45, WorkerPortrait(9, house.AssignedRoadCarrier));
            SetParagraph(occupied ? Strings.Popup_ResidenceOccupied : Strings.Popup_ResidenceFree,
                8, 80, 3, "residence capacity");
            SetButton(120, 137, 60u, Action.CloseBox);
        }

        void DrawMineBuildingBox()
        {
            int index = 0;
            int num = 4;

            SetBuilding(index++, 24, 17, Building.Type.StoneMine);
            SetBuilding(index++, 72, 17, Building.Type.CoalMine);
            SetBuilding(index++, 40, 86, Building.Type.IronMine);
            SetBuilding(index++, 88, 86, Building.Type.GoldMine);

            if (interf.Game.CanBuildFlag(interf.MapCursorPosition, interf.Player))
            {
                SetFlag(index, 24, 123);
                ++num;
            }

            ShowBuildings(num);
        }

        // flip means the user can change the page
        void DrawBasicBuildingBox(bool flip)
        {
            int index = 0;

            // add hut if military buildings are possible
            if (interf.Game.CanBuildMilitary(interf.MapCursorPosition, interf.Player))
            {
                SetBuilding(index++, 88, 19, Building.Type.Hut);
            }

            SetBuilding(index++, 24, 19, Building.Type.Stonecutter);
            SetBuilding(index++, 8, 57, Building.Type.Lumberjack);
            SetBuilding(index++, 56, 55, Building.Type.Forester);
            SetBuilding(index++, 104, 54, Building.Type.Fisher);
            SetBuilding(index++, 19, 86, Building.Type.Mill);
            SetBuilding(index++, 55, 96, Building.Type.Residence);

            if (interf.Game.CanBuildFlag(interf.MapCursorPosition, interf.Player))
                SetFlag(index++, 99, 112);

            ShowBuildings(index);

            flipButton.MoveTo(8, 137);
            flipButton.Displayed = flip && Displayed;
        }

        void DrawAdv1BuildingBox()
        {
            int index = 0;

            SetBuilding(index++, 8, 24, Building.Type.Butcher);
            SetBuilding(index++, 72, 24, Building.Type.WeaponSmith);
            SetBuilding(index++, 8, 59, Building.Type.SteelSmelter);
            SetBuilding(index++, 72, 59, Building.Type.Sawmill);
            SetBuilding(index++, 24, 109, Building.Type.Baker);
            SetBuilding(index++, 88, 105, Building.Type.GoldSmelter);

            ShowBuildings(6);

            flipButton.MoveTo(8, 137);
            flipButton.Displayed = Displayed;
        }

        void DrawAdv2BuildingBox()
        {
            int index = 0;
            if (interf.Game.CanBuildMilitary(interf.MapCursorPosition, interf.Player))
            {
                SetBuilding(index++, 24, 108, Building.Type.Tower);
                SetBuilding(index++, 72, 93, Building.Type.Fortress);
            }

            SetBuilding(index++, 8, 30, Building.Type.Stock);
            SetBuilding(index++, 72, 10, Building.Type.Farm);
            SetBuilding(index++, 72, 54, Building.Type.PigFarm);

            ShowBuildings(index);

            flipButton.MoveTo(8, 137);
            flipButton.Displayed = Displayed;
        }

        void DrawArenaBuildBox()
        {
            SetBuilding(0, 40, 10, Building.Type.TrainingArena);
            SetBuilding(1, 8, 80, Building.Type.Brewery);
            SetBuilding(2, 68, 75, Building.Type.Tavern);
            ShowBuildings(3);
            flipButton.MoveTo(8, 137);
            flipButton.Displayed = Displayed;
        }

        void DrawTrainingArenaBox()
        {
            var arena = interf.Game.GetBuilding(interf.Player.SelectedObjectIndex);
            if (arena?.BuildingType != Building.Type.TrainingArena || arena.IsBurning || !arena.IsDone)
            {
                interf.ClosePopup();
                return;
            }

            SetText(8, 15, Strings.Popup_TrainingArena);
            SetBuildingIcon(40, 36, Building.Type.TrainingArena);
            displayedArenaState = arena.ArenaDuelActive ? 2 : arena.ArenaParticipantCount > 0 ? 1 : 0;
            string status = displayedArenaState switch
            {
                2 => Strings.Popup_ArenaDuel,
                1 => Strings.Popup_ArenaTravelling,
                _ => Strings.Popup_ArenaWaiting
            };
            SetParagraph(status, 8, 94, 2, "arena status");
            for (int i = 0; i < 4; ++i)
            {
                SetText(8 + 27 * i, 119, (i + 1).ToString());
                SetButton(17 + 27 * i, 117, 0x1du + (uint)i, Action.ArenaRank1 + i);
                SetButton(17 + 27 * i, 135, (arena.ArenaRanks & (1 << i)) != 0 ? 288u : 220u, Action.ArenaRank1 + i);
            }
            SetButton(120, 137, 60u, Action.CloseBox);
        }

        static readonly Resource.Type[] StockGoods =
        [
            Resource.Type.Lumber, Resource.Type.Plank, Resource.Type.Stone,
            Resource.Type.Coal, Resource.Type.IronOre, Resource.Type.Steel, Resource.Type.GoldOre, Resource.Type.GoldBar,
            Resource.Type.Sword, Resource.Type.Shield, Resource.Type.Fish, Resource.Type.Pig,
            Resource.Type.Meat, Resource.Type.Wheat, Resource.Type.Flour, Resource.Type.Bread, Resource.Type.Beer
        ];

        // The next original icon after the shield is the close button.
        static uint GoodIcon(Resource.Type type) =>
            type == Resource.Type.Beer ? Render.CustomSprites.BeerIconIndex : 34u + (uint)type;

        void DrawResourcesBox(ResourceMap resources)
        {
            for (int i = 0; i < StockGoods.Length; ++i)
            {
                var resource = StockGoods[i];
                int x = 24 + 64 * (i / 9);
                int y = 9 + 16 * (i % 9);
                SetIcon(x, y, GoodIcon(resource));
                SetNumberText(x + 16, y + 4, resources[resource]);
            }
        }

        // TODO: If a serf type counts more than 99 the space is too small
        void DrawSerfsBox(uint[] serfCounts, int total)
        {
            SetIcon(16, 9, 0x09);
            SetIcon(16, 25, 0x0a);
            SetIcon(16, 41, 0x0b);
            SetIcon(16, 57, 0x0c);
            SetIcon(16, 73, 0x21);
            SetIcon(16, 89, 0x20);
            SetIcon(16, 105, 0x1f);
            SetIcon(16, 121, 0x1e);
            SetIcon(16, 137, 0x1d);
            SetIcon(56, 9, 0x0d);
            SetIcon(56, 25, 0x0e);
            SetIcon(56, 41, 0x12);
            SetIcon(56, 57, 0x0f);
            SetIcon(56, 73, 0x10);
            SetIcon(56, 89, 0x11);
            SetIcon(56, 121, 0x1b);
            SetIcon(96, 9, 0x13);
            SetIcon(96, 25, 0x14);
            SetIcon(96, 41, 0x15);
            SetIcon(96, 57, 0x16);
            SetIcon(96, 73, 0x17);
            SetIcon(96, 89, 0x18);
            SetIcon(96, 105, 0x1c);

            SetNumberText(32, 13, serfCounts[(int)Serf.Type.Transporter]);
            SetNumberText(32, 29, serfCounts[(int)Serf.Type.Sailor]);
            SetNumberText(32, 45, serfCounts[(int)Serf.Type.Digger]);
            SetNumberText(32, 61, serfCounts[(int)Serf.Type.Builder]);
            SetNumberText(32, 77, serfCounts[(int)Serf.Type.Knight4]);
            SetNumberText(32, 93, serfCounts[(int)Serf.Type.Knight3]);
            SetNumberText(32, 109, serfCounts[(int)Serf.Type.Knight2]);
            SetNumberText(32, 125, serfCounts[(int)Serf.Type.Knight1]);
            SetNumberText(32, 141, serfCounts[(int)Serf.Type.Knight0]);
            SetNumberText(72, 13, serfCounts[(int)Serf.Type.Lumberjack]);
            SetNumberText(72, 29, serfCounts[(int)Serf.Type.Sawmiller]);
            SetNumberText(72, 45, serfCounts[(int)Serf.Type.Smelter]);
            SetNumberText(72, 61, serfCounts[(int)Serf.Type.Stonecutter]);
            SetNumberText(72, 77, serfCounts[(int)Serf.Type.Forester]);
            SetNumberText(72, 93, serfCounts[(int)Serf.Type.Miner]);
            SetNumberText(72, 125, serfCounts[(int)Serf.Type.WeaponSmith]);
            SetNumberText(112, 13, serfCounts[(int)Serf.Type.Fisher]);
            SetNumberText(112, 29, serfCounts[(int)Serf.Type.PigFarmer]);
            SetNumberText(112, 45, serfCounts[(int)Serf.Type.Butcher]);
            SetNumberText(112, 61, serfCounts[(int)Serf.Type.Farmer]);
            SetNumberText(112, 77, serfCounts[(int)Serf.Type.Miller]);
            SetNumberText(112, 93, serfCounts[(int)Serf.Type.Baker]);
            SetNumberText(112, 109, serfCounts[(int)Serf.Type.Geologist]);

            if (total >= 0)
                SetNumberText(94, 141, (uint)total);
        }

        void DrawMissionProgress()
        {
            var objectives = interf.Game.MissionGoals();
            int row = 5;
            int step = 132 / System.Math.Max(1, objectives.Length);
            foreach (var goal in objectives)
            {
                var text = GameInfo.MissionGoalText(goal.Key);
                if (step >= 40) SetCenteredParagraph(text, row, row + 10, row + 20);
                else if (step >= 30) SetCenteredParagraph(text, row, row + 10);
                else SetCenteredText(text.Length > 15 ? text[..14] + "." : text, row);
                SetCenteredText($"{goal.Current}/{goal.Target}", row + step - 11);
                row += step;
            }
            SetButton(120, 137, 60u, Action.ShowStatMenu);
        }

        void DrawStatMenuBox()
        {
            if (interf.Game.HasMissionGoals)
                SetButton(96, 21, 224u, Action.ShowMissionProgress);
            SetButton(16, 21, 72u, Action.ShowFoodProductionCycle);
            SetButton(56, 21, 73u, Action.ShowMaterialProductionCycle);

            SetButton(16, 65, 76u, Action.ShowBuildingStats);
            SetButton(56, 65, 75u, Action.ShowSettlerStats);

            SetButton(16, 109, 71u, Action.ShowResourceStatistics);
            SetButton(56, 109, 70u, Action.ShowPlayerStatistics);

            SetButton(104, 113, 61u, Action.ShowSettlerMenu);
            SetButton(120, 137, 60u, Action.CloseBox);

        }

        void DrawBuildingCount(int x, int y, Building.Type type)
        {
            var player = interf.Player;

            uint numComplete = player.GetCompletedBuildingCount(type);

            SetNumberText(x, y, numComplete);

            int xOffset = 8;

            if (numComplete > 99)
                xOffset = 24;
            else if (numComplete > 9)
                xOffset = 16;

            uint numIncomplete = player.GetIncompleteBuildingCount(type);

            if (numIncomplete > 0)
                SetIcon(x + xOffset, y, 240u + Math.Min(numIncomplete, 10u));
        }

        void DrawBuildingStats1Box()
        {
            SetBuildingIcon(8, 14, Building.Type.Stock);
            SetBuildingIcon(24, 86, Building.Type.Hut);
            SetBuildingIcon(72, 16, Building.Type.Tower);
            SetBuildingIcon(56, 78, Building.Type.Fortress);

            DrawBuildingCount(40, 70, Building.Type.Stock);
            DrawBuildingCount(24, 114, Building.Type.Hut);
            DrawBuildingCount(88, 62, Building.Type.Tower);
            DrawBuildingCount(80, 139, Building.Type.Fortress);

            SetButton(8, 137, 61u, Action.BuildingStatsFlip);
            SetButton(120, 137, 60u, Action.ShowStatMenu);
        }

        void DrawBuildingStats2Box()
        {
            SetBuildingIcon(8, 25, Building.Type.WeaponSmith);
            SetBuildingIcon(72, 15, Building.Type.Sawmill);
            SetBuildingIcon(24, 74, Building.Type.Stonecutter);
            SetBuildingIcon(24, 114, Building.Type.Forester);
            SetBuildingIcon(88, 116, Building.Type.Lumberjack);

            DrawBuildingCount(32, 57, Building.Type.WeaponSmith);
            DrawBuildingCount(88, 57, Building.Type.Sawmill);
            DrawBuildingCount(24, 104, Building.Type.Stonecutter);
            DrawBuildingCount(32, 141, Building.Type.Forester);
            DrawBuildingCount(96, 141, Building.Type.Lumberjack);

            SetButton(8, 137, 61u, Action.BuildingStatsFlip);
            SetButton(120, 137, 60u, Action.ShowStatMenu);
        }

        void DrawBuildingStats3Box()
        {
            SetBuildingIcon(8, 11, Building.Type.PigFarm);
            SetBuildingIcon(72, 12, Building.Type.Farm);
            SetBuildingIcon(8, 70, Building.Type.Fisher);
            SetBuildingIcon(72, 69, Building.Type.Butcher);
            SetBuildingIcon(40, 84, Building.Type.Mill);
            SetBuildingIcon(72, 109, Building.Type.Baker);

            DrawBuildingCount(32, 57, Building.Type.PigFarm);
            DrawBuildingCount(96, 57, Building.Type.Farm);
            DrawBuildingCount(8, 101, Building.Type.Fisher);
            DrawBuildingCount(96, 96, Building.Type.Butcher);
            DrawBuildingCount(48, 143, Building.Type.Mill);
            DrawBuildingCount(88, 143, Building.Type.Baker);

            SetButton(8, 137, 61u, Action.BuildingStatsFlip);
            SetButton(120, 137, 60u, Action.ShowStatMenu);
        }

        void DrawBuildingStats4Box()
        {
            SetBuildingIcon(8, 13, Building.Type.StoneMine);
            SetBuildingIcon(40, 13, Building.Type.CoalMine);
            SetBuildingIcon(72, 13, Building.Type.IronMine);
            SetBuildingIcon(104, 13, Building.Type.GoldMine);
            SetBuildingIcon(24, 99, Building.Type.SteelSmelter);
            SetBuildingIcon(72, 99, Building.Type.GoldSmelter);

            DrawBuildingCount(8, 80, Building.Type.StoneMine);
            DrawBuildingCount(40, 80, Building.Type.CoalMine);
            DrawBuildingCount(72, 80, Building.Type.IronMine);
            DrawBuildingCount(104, 80, Building.Type.GoldMine);
            DrawBuildingCount(40, 139, Building.Type.SteelSmelter);
            DrawBuildingCount(80, 139, Building.Type.GoldSmelter);

            SetButton(8, 137, 61u, Action.BuildingStatsFlip);
            SetButton(120, 137, 60u, Action.ShowStatMenu);
        }

        void DrawBuildingStatsResidencesBox()
        {
            var player = interf.Player;
            SetText(8, 15, Strings.Popup_ResidenceTitle);
            SetBuildingIcon(48, 33, Building.Type.Residence);
            DrawBuildingCount(56, 72, Building.Type.Residence);
            SetParagraph(Strings.Popup_ResidenceAdvancedCount, 8, 91, 2, "advanced carrier count");
            SetNumberText(56, 116, (uint)interf.Game.GetPlayerSerfs(player).Count(serf => serf.IsAdvancedCarrier));
            SetButton(8, 137, 61u, Action.BuildingStatsFlip);
            SetButton(120, 137, 60u, Action.ShowStatMenu);
        }

        void DrawBuildingStatsHospitalityBox()
        {
            SetBuildingIcon(8, 15, Building.Type.Brewery);
            SetBuildingIcon(68, 9, Building.Type.Tavern);
            DrawBuildingCount(26, 73, Building.Type.Brewery);
            DrawBuildingCount(90, 73, Building.Type.Tavern);
            SetBuildingIcon(40, 87, Building.Type.TrainingArena);
            DrawBuildingCount(64, 141, Building.Type.TrainingArena);
            SetButton(8, 137, 61u, Action.BuildingStatsFlip);
            SetButton(120, 137, 60u, Action.ShowStatMenu);
        }

        void DrawResourceStatisticsBox()
        {
            for (int i = 0; i < StockGoods.Length; ++i)
            {
                var choice = StockGoods[i];
                int x = 16 + (i % 6) * 18;
                int y = 85 + (i / 6) * 23;
                SetButton(x, y, GoodIcon(choice), choice);
            }

            // axis icons
            SetIcon(8, 73, 0x59);
            SetIcon(120, 9, 0x5a);

            // exit button
            SetButton(120, 137, 60u, Action.ShowStatMenu);

            int[] sampleWeights = { 4, 6, 8, 9, 10, 9, 8, 6, 4 };

            // Create array of historical counts
            int[] historicalData = new int[112];
            int maxValue = 0;
            int index = interf.Game.GetResourceHistoryIndex();
            Resource.Type resource = (Resource.Type)(currentResourceForStatistics - 1);
            var resourceCountHistory = interf.Player.GetResourceCountHistory(resource);

            for (int i = 0; i < 112; ++i)
            {
                historicalData[i] = 0;
                int j = index;

                for (int k = 0; k < 9; ++k)
                {
                    historicalData[i] += sampleWeights[k] * (int)resourceCountHistory[j];
                    j = j > 0 ? j - 1 : 119;
                }

                if (historicalData[i] > maxValue)
                    maxValue = historicalData[i];

                index = index > 0 ? index - 1 : 119;
            }

            uint[] axisIcons1 = { 110, 109, 108, 107 };
            uint[] axisIcons2 = { 112, 111, 110, 108 };
            uint[] axisIcons3 = { 114, 113, 112, 110 };
            uint[] axisIcons4 = { 117, 116, 114, 112 };
            uint[] axisIcons5 = { 120, 119, 118, 115 };
            uint[] axisIcons6 = { 122, 121, 120, 118 };
            uint[] axisIcons7 = { 125, 124, 122, 120 };
            uint[] axisIcons8 = { 128, 127, 126, 123 };

            uint[] axisIcons;
            int multiplier;

            if (maxValue <= 64)
            {
                axisIcons = axisIcons1;
                multiplier = 0x8000;
            }
            else if (maxValue <= 128)
            {
                axisIcons = axisIcons2;
                multiplier = 0x4000;
            }
            else if (maxValue <= 256)
            {
                axisIcons = axisIcons3;
                multiplier = 0x2000;
            }
            else if (maxValue <= 512)
            {
                axisIcons = axisIcons4;
                multiplier = 0x1000;
            }
            else if (maxValue <= 1280)
            {
                axisIcons = axisIcons5;
                multiplier = 0x666;
            }
            else if (maxValue <= 2560)
            {
                axisIcons = axisIcons6;
                multiplier = 0x333;
            }
            else if (maxValue <= 5120)
            {
                axisIcons = axisIcons7;
                multiplier = 0x199;
            }
            else
            {
                axisIcons = axisIcons8;
                multiplier = 0xa3;
            }

            // draw axis caption icons
            for (int i = 0; i < 4; ++i)
            {
                SetIcon(120, 9 + i * 16, axisIcons[i]);
            }

            // draw chart
            byte[] chartData = new byte[112 * 64 * 4];

            for (int i = 0; i < 112; ++i)
            {
                // the newest value is on the right like in the original game (#138)
                SetResourceChartValue(chartData, 111 - i, Math.Min((historicalData[i] * multiplier) >> 16, 64));
            }

            // we use the minimap for displaying the chart as we can set pixel colors inside the minimap sprite freely
            MiniMap.SetSize(112, 64);
            interf.RenderView.MinimapTextureFactory.ResizeMinimapTexture(112, 64);
            interf.RenderView.MinimapTextureFactory.FillMinimapTexture(chartData);

            MiniMap.SetRedraw();
        }

        static readonly Render.Color chartColor = new Render.Color(0xcf, 0x63, 0x63);

        static void SetResourceChartValue(byte[] data, int x, int value)
        {
            if (value == 0)
                return;

            int index = ((64 - value) * 112 + x) * 4;
            const int rowOffset = 112 * 4;

            for (int i = 0; i < value; ++i)
            {
                data[index + 0] = chartColor.B;
                data[index + 1] = chartColor.G;
                data[index + 2] = chartColor.R;
                data[index + 3] = chartColor.A;

                index += rowOffset;
            }
        }

        static void SetPlayerChartValue(byte[] data, int x, int y, int height, Render.Color color)
        {
            if (x < 0 || x >= 112)
                return;

            if (height <= 0 || y < 0 || y >= 100)
                return;

            if (y + height > 100)
                height = 100 - y;

            int index = (y * 112 + x) * 4;
            const int rowOffset = 112 * 4;

            for (int i = 0; i < height; ++i)
            {
                data[index + 0] = color.B;
                data[index + 1] = color.G;
                data[index + 2] = color.R;
                data[index + 3] = color.A;

                index += rowOffset;
            }
        }

        void DrawPlayerStatisticChart(uint[] playerData, int index, Color playerColor, byte[] chartData)
        {
            const int width = 112;
            const int height = 100;

            var color = new Render.Color(playerColor.Red, playerColor.Green, playerColor.Blue);
            uint previousValue = playerData[index];

            for (int i = 0; i < width; ++i)
            {
                uint value = playerData[index];

                index = index > 0 ? index - 1 : width - 1;

                if (value > 0 || previousValue > 0)
                {
                    if (value == previousValue)
                    {
                        SetPlayerChartValue(chartData, width - i - 1, Misc.Clamp(0, height - (int)value, height), 1, color);
                        SetPlayerChartValue(chartData, width - i, Misc.Clamp(0, height - (int)value, height), 1, color);
                    }
                    else if (value > previousValue)
                    {
                        int difference = (int)value - (int)previousValue;
                        int differenceHeight = difference / 2;

                        SetPlayerChartValue(chartData, width - i, Misc.Clamp(0, height - differenceHeight - (int)previousValue, height), differenceHeight, color);

                        difference -= differenceHeight;

                        SetPlayerChartValue(chartData, width - i - 1, Misc.Clamp(0, height - (int)value, height), difference, color);
                    }
                    else // value < previousValue
                    {
                        int difference = (int)previousValue - (int)value;
                        int differenceHeight = difference / 2;

                        SetPlayerChartValue(chartData, width - i, Misc.Clamp(0, height - (int)previousValue, height), differenceHeight, color);

                        difference -= differenceHeight;

                        SetPlayerChartValue(chartData, width - i - 1, Misc.Clamp(0, height - (int)value - difference, height), difference, color);
                    }
                }

                previousValue = value;
            }
        }

        void DrawPlayerStatisticsBox()
        {
            // axis icons
            SetIcon(120, 9, 0x58);
            SetIcon(8, 109, 0x59);

            // time selection / scaling
            SetButton(72, 121, 0x41, Action.PlayerStatisticsSetScale30Min); // 0.5 hrs
            SetButton(88, 121, 0x42, Action.PlayerStatisticsSetScale120Min); // 2 hrs
            SetButton(72, 137, 0x43, Action.PlayerStatisticsSetScale600Min); // 10 hrs
            SetButton(88, 137, 0x44, Action.PlayerStatisticsSetScale3000Min); // 50 hrs

            // value selection / aspect
            SetButton(24, 121, 0x45, Action.PlayerStatisticsSetAspectAll); // all
            SetButton(40, 121, 0x40, Action.PlayerStatisticsSetAspectLand); // land / territory
            SetButton(24, 137, 0x3e, Action.PlayerStatisticsSetAspectBuildings); // buildings
            SetButton(40, 137, 0x3f, Action.PlayerStatisticsSetAspectMilitary); // military

            SetButton(120, 121, 0x133, Action.ShowPlayerFaces); // player faces
            SetButton(120, 137, 0x3c, Action.ShowStatMenu); // exit

            int aspect = (currentPlayerStatisticsMode >> 2) & 3;
            uint scale = (uint)currentPlayerStatisticsMode & 3;

            // selection checkmarks
            SetIcon(Misc.BitTest(aspect, 0) ? 56 : 16, Misc.BitTest(aspect, 1) ? 141 : 125, 106);
            SetIcon(Misc.BitTest(scale, 0) ? 104 : 64, Misc.BitTest(scale, 1) ? 141 : 125, 106);

            // correct numbers on time scale
            SetIcon(24, 112, 94 + 3 * scale + 0);
            SetIcon(56, 112, 94 + 3 * scale + 1);
            SetIcon(88, 112, 94 + 3 * scale + 2);

            // draw player charts
            var game = interf.Game;
            int index = game.GetPlayerHistoryIndex(scale);
            byte[] chartData = new byte[112 * 100 * 4];
            for (int i = Game.MAX_PLAYER_COUNT - 1; i >= 0; --i)
            {
                if (game.GetPlayer((uint)i) is { } player)
                    DrawPlayerStatisticChart(player.GetPlayerStatHistory(currentPlayerStatisticsMode), index, player.Color, chartData);
            }

            // we use the minimap for displaying the chart as we can set pixel colors inside the minimap sprite freely
            MiniMap.SetSize(112, 100);
            interf.RenderView.MinimapTextureFactory.ResizeMinimapTexture(112, 100);
            interf.RenderView.MinimapTextureFactory.FillMinimapTexture(chartData);

            MiniMap.SetRedraw();
        }

        void DrawGaugeBalance(int x, int y, uint value, uint count)
        {
            uint sprite = 0xd3;

            if (count > 0)
            {
                uint v = (16 * value) / count;

                if (v >= 230)
                {
                    sprite = 0xd2;
                }
                else if (v >= 207)
                {
                    sprite = 0xd1;
                }
                else if (v >= 184)
                {
                    sprite = 0xd0;
                }
                else if (v >= 161)
                {
                    sprite = 0xcf;
                }
                else if (v >= 138)
                {
                    sprite = 0xce;
                }
                else if (v >= 115)
                {
                    sprite = 0xcd;
                }
                else if (v >= 92)
                {
                    sprite = 0xcc;
                }
                else if (v >= 69)
                {
                    sprite = 0xcb;
                }
                else if (v >= 46)
                {
                    sprite = 0xca;
                }
                else if (v >= 23)
                {
                    sprite = 0xc9;
                }
                else
                {
                    sprite = 0xc8;
                }
            }

            SetIcon(x, y, sprite);
        }

        void DrawGaugeBalance(int x, int y, uint[,,] values, Building.Type building, int stockIndex)
        {
            DrawGaugeBalance(x, y, values[(int)building, stockIndex, 0], values[(int)building, stockIndex, 1]);
        }

        void DrawGaugeFull(int x, int y, uint value, uint count)
        {
            uint sprite = 0xc7;

            if (count > 0)
            {
                uint v = (16 * value) / count;

                if (v >= 230)
                {
                    sprite = 0xc6;
                }
                else if (v >= 207)
                {
                    sprite = 0xc5;
                }
                else if (v >= 184)
                {
                    sprite = 0xc4;
                }
                else if (v >= 161)
                {
                    sprite = 0xc3;
                }
                else if (v >= 138)
                {
                    sprite = 0xc2;
                }
                else if (v >= 115)
                {
                    sprite = 0xc1;
                }
                else if (v >= 92)
                {
                    sprite = 0xc0;
                }
                else if (v >= 69)
                {
                    sprite = 0xbf;
                }
                else if (v >= 46)
                {
                    sprite = 0xbe;
                }
                else if (v >= 23)
                {
                    sprite = 0xbd;
                }
                else
                {
                    sprite = 0xbc;
                }
            }

            SetIcon(x, y, sprite);
        }

        void DrawGaugeFull(int x, int y, uint[,,] values, Building.Type building, int stockIndex)
        {
            DrawGaugeFull(x, y, values[(int)building, stockIndex, 0], values[(int)building, stockIndex, 1]);
        }

        static uint[,,] NewGaugeValues() => new uint[Global.NUM_BUILDING_TYPES, Building.MaxStock, 2];

        internal static int[] ProductionLevels(Player player, bool food)
        {
            var values = NewGaugeValues();
            CalculateGaugeValues(player, values);
            int Level(Building.Type type, int stock = 0)
            {
                uint total = values[(int)type, stock, 0], count = values[(int)type, stock, 1];
                if (type == Building.Type.Hut && stock == 1)
                {
                    total += values[(int)Building.Type.Tower, 1, 0] + values[(int)Building.Type.Fortress, 1, 0];
                    count += values[(int)Building.Type.Tower, 1, 1] + values[(int)Building.Type.Fortress, 1, 1];
                }
                return count == 0 ? -1 : (int)Math.Min(100, (100 * total + 8 * count) / (16 * count));
            }

            return food
                ? [Level(Building.Type.Mill), Level(Building.Type.Baker), Level(Building.Type.PigFarm),
                   Level(Building.Type.Butcher), Level(Building.Type.GoldMine), Level(Building.Type.CoalMine),
                   Level(Building.Type.IronMine), Level(Building.Type.StoneMine),
                   Level(Building.Type.Brewery), Level(Building.Type.Tavern)]
                : [Level(Building.Type.GoldSmelter, 1), Level(Building.Type.GoldSmelter),
                   Level(Building.Type.SteelSmelter, 1), Level(Building.Type.SteelSmelter),
                   Level(Building.Type.Sawmill, 1), Level(Building.Type.Hut, 1),
                   Level(Building.Type.WeaponSmith), Level(Building.Type.WeaponSmith, 1),
                   Level(Building.Type.None), Level(Building.Type.None, 1)];
        }

        static void CalculateGaugeValues(Player player, uint[,,] values)
        {
            foreach (var building in player.Game.GetPlayerBuildings(player))
            {
                // A newly placed site already needs materials before its builder
                // arrives. The founding castle uses sentinel inventory slots.
                if (building.IsBurning || (building.IsDone ? !building.HasSerf && building.BuildingType != Building.Type.Tavern :
                    building.BuildingType == Building.Type.Castle))
                    continue;

                int type = (int)building.BuildingType;

                if (!building.IsDone)
                    type = 0;

                for (int i = 0; i < Building.MaxStock; ++i)
                {
                    if (building.GetMaximumInStock(i) > 0)
                    {
                        uint v = 2 * building.GetResourceCountInStock(i) + building.GetRequestedInStock(i);

                        values[type, i, 0] += (16 * v) / (2 * building.GetMaximumInStock(i));
                        values[type, i, 1] += 1;
                    }
                }
            }

            // With no outstanding demand, show the share of the largest
            // single-building requirement available in our own warehouses.
            Reserve(0, Resource.Type.Plank, MaxConstructionPlanks);
            Reserve(1, Resource.Type.Stone, MaxConstructionStones);
            void Reserve(int slot, Resource.Type good, uint maximum)
            {
                if (values[0, slot, 1] != 0) return;
                uint stored = player.Game.GetResourceAmountInInventories(player, good);
                if (stored == 0) return;
                values[0, slot, 0] = 16 * Math.Min(stored, maximum);
                values[0, slot, 1] = maximum;
            }
        }

        static readonly uint MaxConstructionPlanks = Building.ConstructionInfos.Max(cost => cost.Planks);
        static readonly uint MaxConstructionStones = Building.ConstructionInfos.Max(cost => cost.Stones);

        void DrawFoodProductionCycleBox()
        {
            SetIcon(8, 9, 0x18); // baker 
            SetIcon(8, 25, 0xb4);
            SetIcon(8, 33, 0xb3);
            SetIcon(8, 41, 0xb2);
            SetIcon(8, 49, 0xb3);
            SetIcon(8, 57, 0xb2);
            SetIcon(8, 65, 0xb3);
            SetIcon(8, 73, 0xb2);
            SetIcon(8, 81, 0xb3);
            SetIcon(8, 89, 0xb2);
            SetIcon(8, 97, 0xb3);
            SetIcon(8, 105, 0xd4);
            SetIcon(8, 121, 0xb1);
            SetIcon(8, 129, 0x13); // fisher 
            SetIcon(24, 57, 0x15); // butcher 
            SetIcon(24, 73, 0xb4);
            SetIcon(24, 81, 0xb3);
            SetIcon(24, 89, 0xd4);
            SetIcon(24, 105, 0xa4);
            SetIcon(24, 121, 0xa4);
            SetIcon(40, 13, 0xae);
            SetIcon(40, 45, 0xae);
            SetIcon(40, 89, 0xa6);
            SetIcon(40, 105, 0xa6);
            SetIcon(40, 121, 0xa6);
            SetIcon(56, 9, 0x26); // flour 
            SetIcon(56, 41, 0x23); // pig 
            SetIcon(56, 73, 0xb5);
            SetIcon(56, 85, 0x24); // meat 
            SetIcon(56, 101, 0x27); // bread 
            SetIcon(56, 117, 0x22); // fish 
            SetIcon(56, 133, 0xb6);
            SetIcon(72, 9, 0x17); // miller 
            SetIcon(72, 41, 0x14); // pigfarmer 
            SetIcon(72, 73, 0xa6);
            SetIcon(72, 97, 0xab);
            SetIcon(72, 111, 0xab);
            SetIcon(72, 137, 0xa6);
            SetIcon(104, 17, 0xba);
            SetIcon(104, 65, 0x11); // miner 
            SetIcon(104, 89, 0x11); // miner 
            SetIcon(104, 113, 0x11); // miner 
            SetIcon(104, 137, 0x11); // miner 
            SetIcon(120, 9, 0x16); // farmer 
            SetIcon(120, 25, 0x25); // wheat 
            SetIcon(120, 65, 0x2f); // goldore 
            SetIcon(120, 89, 0x2e); // coal 
            SetIcon(120, 113, 0x2c); // ironore 
            SetIcon(120, 137, 0x2b); // stone 

            uint[,,] values = NewGaugeValues();

            CalculateGaugeValues(interf.Player, values);

            DrawGaugeBalance(88, 9, values, Building.Type.Mill, 0);
            DrawGaugeBalance(24, 9, values, Building.Type.Baker, 0);
            DrawGaugeFull(88, 41, values, Building.Type.PigFarm, 0);
            DrawGaugeBalance(24, 41, values, Building.Type.Butcher, 0);
            DrawGaugeFull(88, 65, values, Building.Type.GoldMine, 0);
            DrawGaugeFull(88, 89, values, Building.Type.CoalMine, 0);
            DrawGaugeFull(88, 113, values, Building.Type.IronMine, 0);
            DrawGaugeFull(88, 137, values, Building.Type.StoneMine, 0);
        }

        void DrawMaterialProductionCycleBox()
        {
            SetIcon(8, 9, 0x11); // miner 
            SetIcon(8, 33, 0x11); // miner 
            SetIcon(8, 65, 0x11); // miner 
            SetIcon(8, 89, 0xd); // lumberjack 
            SetIcon(8, 113, 0x11); // miner 
            SetIcon(8, 137, 0xf); // stonecutter 
            SetIcon(24, 9, 0x2f); // goldore 
            SetIcon(24, 33, 0x2e); // coal 
            SetIcon(24, 49, 0xb0);
            SetIcon(24, 65, 0x2c); // ironore 
            SetIcon(24, 89, 0x28); // lumber 
            SetIcon(24, 113, 0x2b); // stone 
            SetIcon(24, 137, 0x2b); // stone 
            SetIcon(40, 13, 0xaa);
            SetIcon(40, 33, 0xab);
            SetIcon(40, 41, 0xad);
            SetIcon(40, 49, 0xa8);
            SetIcon(40, 69, 0xac);
            SetIcon(40, 93, 0xaa);
            SetIcon(40, 117, 0xbb);
            SetIcon(56, 41, 0xa4);
            SetIcon(56, 105, 0xe); // sawmiller 
            SetIcon(56, 141, 0xa5);
            SetIcon(72, 9, 0x30); // gold 
            SetIcon(72, 25, 0x12); // smelter 
            SetIcon(72, 41, 0xa4);
            SetIcon(72, 49, 0x2d); // steel 
            SetIcon(72, 65, 0x12); // smelter 
            SetIcon(72, 89, 0xb8);
            SetIcon(72, 105, 0x29); // planks 
            SetIcon(72, 121, 0xaf);
            SetIcon(72, 141, 0xa5);
            SetIcon(88, 13, 0xaa);
            SetIcon(88, 33, 0xb9);
            SetIcon(88, 49, 0xab);
            SetIcon(88, 105, 0xaa);
            SetIcon(88, 121, 0xa6);
            SetIcon(88, 141, 0xa7);
            SetIcon(120, 9, 0x21); // knight 4 
            SetIcon(120, 37, 0x1b); // weaponsmith 
            SetIcon(120, 129, 0xc); // builder 

            uint[,,] values = NewGaugeValues();

            CalculateGaugeValues(interf.Player, values);

            DrawGaugeBalance(56, 9, values, Building.Type.GoldSmelter, 1);
            DrawGaugeBalance(56, 25, values, Building.Type.GoldSmelter, 0);
            DrawGaugeBalance(56, 49, values, Building.Type.SteelSmelter, 0);
            DrawGaugeBalance(56, 65, values, Building.Type.SteelSmelter, 1);
            DrawGaugeBalance(56, 89, values, Building.Type.Sawmill, 1);

            uint goldValue =
                values[(int)Building.Type.Hut, 1, 0] +
                values[(int)Building.Type.Tower, 1, 0] +
                values[(int)Building.Type.Fortress, 1, 0];
            uint goldCount =
                values[(int)Building.Type.Hut, 1, 1] +
                values[(int)Building.Type.Tower, 1, 1] +
                values[(int)Building.Type.Fortress, 1, 1];

            DrawGaugeFull(104, 9, goldValue, goldCount);

            DrawGaugeBalance(104, 29, values, Building.Type.WeaponSmith, 0);
            DrawGaugeBalance(104, 45, values, Building.Type.WeaponSmith, 1);
            DrawGaugeFull(104, 121, values[0, 0, 0], values[0, 0, 1]); // construction planks
            DrawGaugeFull(104, 137, values[0, 1, 0], values[0, 1, 1]); // construction stones
        }

        // The inventory transporter is already counted as a transporter.
        // A stored generic from an older save has no current profession.
        internal static int CountWorkforce(Player player, int[] byProfession = null)
        {
            int total = 0;
            for (int i = 0; i <= (int)Serf.Type.Knight4; ++i)
            {
                var type = (Serf.Type)i;
                if (!Serf.IsAvailable(type) || type is Serf.Type.Generic or Serf.Type.TransporterInventory)
                    continue;
                int count = (int)player.GetSerfCount(type);
                if (byProfession != null) byProfession[i] = count;
                total += count;
            }
            return total;
        }

        void DrawSerfCountBox()
        {
            var player = interf.Player;
            DrawSerfsBox(player.GetSerfCounts(), CountWorkforce(player));

            SetButton(120, 137, 60u, Action.ShowStatMenu);
        }

        void SetTree(int x, int y, uint index)
        {
            SetBuildingIcon(x, y, index);
        }

        void DrawStartAttackBox()
        {
            if (sortieTarget != null) return; // External attack panel only.
            // draw some trees
            SetTree(24, 42, 0x0);
            SetTree(56, 39, 0xa);
            SetTree(88, 42, 0x7);
            SetTree(120, 39, 0xc);
            SetTree(24, 45, 0xe);
            SetTree(56, 48, 0x2);
            SetTree(88, 45, 0xb);
            SetTree(104, 48, 0x4);
            SetTree(72, 51, 0x8);
            SetTree(104, 51, 0xf);

            var player = interf.Player;
            var building = interf.Game.GetBuilding((uint)player.BuildingToAttack);

            int y = 0;

            switch (building.BuildingType)
            {
                case Building.Type.Hut: y = 59; break;
                case Building.Type.Tower: y = 41; break;
                case Building.Type.Fortress: y = 26; break;
                case Building.Type.Castle: y = 9; break;
                case Building.Type.Harbour: return; // External attack panel only.
                default: Debug.NotReached(); return;
            }

            // TODO: maybe adjust the icon locations
            // TODO: with the big castle it looks very bad
            SetBuildingIcon(8, y, building.BuildingType);

            // Note: Set buttons after building icon to display them infront of it
            SetButton(16, 89, 216, Action.AttackingSelectAll1); // closest knights icon
            SetButton(48, 89, 217, Action.AttackingSelectAll2); // close knights icon
            SetButton(80, 89, 218, Action.AttackingSelectAll3); // far knights icon
            SetButton(112, 89, 219, Action.AttackingSelectAll4); // farthest knights icon
            SetButton(40, 121, 220, Action.AttackingKnightsDec); // minus icon
            SetButton(88, 121, 221, Action.AttackingKnightsInc); // plus icon
            SetButton(8, 137, 222, Action.StartAttack); // attack icon

            SetButton(120, 137, 60u, Action.CloseBox); // exit button

            // draw number of knights at each distance
            for (int i = 0; i < 4; ++i)
            {
                SetNumberText(16 + i * 32, 105, (uint)player.MaxAttackingKnightsByDistance[i]);
            }

            SetNumberText(64, 125, (uint)player.TotalKnightsAttacking);
        }

        // Translate resource amount to text
        internal static string GetResourceAmountText(uint amount)
        {
            if (amount == 0) return Strings.Popup_ResourceAmountNotPresent;
            else if (amount < 100) return Strings.Popup_ResourceAmountMinimum;
            else if (amount < 180) return Strings.Popup_ResourceAmountVeryFew;
            else if (amount < 240) return Strings.Popup_ResourceAmountFew;
            else if (amount < 300) return Strings.Popup_ResourceAmountBelowAverage;
            else if (amount < 400) return Strings.Popup_ResourceAmountAverage;
            else if (amount < 500) return Strings.Popup_ResourceAmountAboveAverage;
            else if (amount < 600) return Strings.Popup_ResourceAmountMuch;
            else if (amount < 800) return Strings.Popup_ResourceAmountVeryMuch;
            return Strings.Popup_ResourceAmountPerfect;
        }

        void DrawGroundAnalysisBox()
        {
            SetIcon(64, 19, 0x1c); // geologist
            SetIcon(16, 59, 0x2f); // gold ore
            SetIcon(16, 79, 0x2c); // iron ore
            SetIcon(16, 99, 0x2e); // coal
            SetIcon(16, 119, 0x2b); // stone

            SetButton(120, 137, 60u, Action.CloseBox); // exit button

            var position = interf.MapCursorPosition;
            uint[] estimates = new uint[5];

            interf.Game.PrepareGroundAnalysis(position, estimates);

            SetText(8, 39, Strings.Popup_GroundAnalysis);

            // gold
            SetText(32, 63, GetResourceAmountText(2u * estimates[(int)Map.Minerals.Gold]));

            // iron
            SetText(32, 83, GetResourceAmountText(estimates[(int)Map.Minerals.Iron]));

            // coal
            SetText(32, 103, GetResourceAmountText(estimates[(int)Map.Minerals.Coal]));

            // stone
            SetText(32, 123, GetResourceAmountText(2u * estimates[(int)Map.Minerals.Stone]));
        }

        void DrawSettlerMenuBox()
        {
            SetButton(16, 17, 230u, Action.ShowFoodDistribution);

            SetButton(32, 57, 235u, Action.ShowTransportPriorities);

            SetButton(16, 97, 233u, Action.ShowKnightLevel);
            SetButton(56, 97, 298u, Action.ShowKnightSettings);

            SetButton(104, 113, 61u, Action.ShowStatMenu);
            SetButton(120, 137, 60u, Action.CloseBox);

            SetButton(40, 137, 285u, Action.ShowOptions);
            SetButton(8, 137, 286u, Action.ShowQuit);
            SetButton(72, 137, 224u, Action.ShowSave);
        }

        void DrawFoodDistributionBox()
        {
            SetBuildingIcon(104, 30, Building.Type.StoneMine);
            SetBuildingIcon(72, 50, Building.Type.CoalMine);
            SetBuildingIcon(40, 70, Building.Type.IronMine);
            SetBuildingIcon(8, 90, Building.Type.GoldMine);

            SetIcon(40, 10, 34u); // fish icon
            SetIcon(64, 10, 36u); // meat icon
            SetIcon(88, 10, 39u); // bread icon

            SetButton(120, 137, 60u, Action.ShowSettlerMenu); // exit button
            SetButton(16, 17, 295u, Action.DefaultFoodDistribution); // reset values button

            var player = interf.Player;

            slideBars[0].MoveTo(40, 30);
            slideBars[0].Displayed = Displayed;
            slideBars[0].Fill = (int)player.GetFoodStonemine() / SlideBarFactor;

            slideBars[1].MoveTo(8, 50);
            slideBars[1].Displayed = Displayed;
            slideBars[1].Fill = (int)player.GetFoodCoalmine() / SlideBarFactor;

            slideBars[2].MoveTo(72, 123);
            slideBars[2].Displayed = Displayed;
            slideBars[2].Fill = (int)player.GetFoodIronmine() / SlideBarFactor;

            slideBars[3].MoveTo(40, 142);
            slideBars[3].Displayed = Displayed;
            slideBars[3].Fill = (int)player.GetFoodGoldmine() / SlideBarFactor;
        }

        void DrawKnightLevelBox()
        {
            string[] levelTexts = new string[]
            {
                Strings.Popup_KnightLevelMinimum, Strings.Popup_KnightLevelWeak,
                Strings.Popup_KnightLevelMedium, Strings.Popup_KnightLevelGood,
                Strings.Popup_KnightLevelFull, Strings.Popup_KnightLevelError,
                Strings.Popup_KnightLevelError, Strings.Popup_KnightLevelError
            };

            var levels = Building.GarrisonLevels;
            for (int row = 0; row < levels.Length; ++row)
            {
                byte level = levels[^(row + 1)];
                int y = 9 + 46 * row;
                var first = Action.KnightLevelClosestMinDec + 4 * row;
                SetIcon(8, y, 229u - level);
                SetButton(40, y, 220, first + 2);
                SetButton(56, y, 221, first + 3);
                SetButton(40, y + 16, 220, first);
                SetButton(56, y + 16, 221, first + 1);
                uint setting = interf.Player.GetKnightOccupation(level);
                SetText(72, y + 5, levelTexts[(setting >> 4) & 0x7]);
                SetText(72, y + 19, levelTexts[setting & 0x7]);
            }
            SetButton(120, 137, 60u, Action.ShowSettlerMenu);
        }

        internal static IEnumerable<Resource.Type> GoodsByPriority(byte[] order) =>
            StockGoods.OrderByDescending(resource => order[(int)resource]);

        void DrawPopupResourceStairs(byte[] order)
        {
            int position = 0;
            foreach (var resource in GoodsByPriority(order))
            {
                // The short first row leaves room for the reset button.
                int row = (position + 1) / 6;
                int column = (position + 1) % 6;
                int step = row % 2 == 0 ? column : 5 - column;
                SetButton(20 + step * 18, 14 + row * 36 + column * 3, GoodIcon(resource), resource);
                ++position;
            }
        }

        void DrawTransportPrioritiesBox()
        {
            SetButton(16, 129, 237u, Action.TransportPriorityToTop);
            SetButton(32, 129, 238u, Action.TransportPriorityUp);
            SetButton(80, 129, 239u, Action.TransportPriorityDown);
            SetButton(96, 129, 240u, Action.TransportPriorityToBottom);

            SetButton(120, 137, 60u, Action.ShowSettlerMenu); // exit button
            SetButton(16, 13, 295u, Action.DefaultTransportPriorities); // reset values button

            if (Box == Type.TransportPriorities)
            {
                SetIcon(56, 129, GoodIcon((Resource.Type)(CurrentTransportPriorityItem - 1)));
                DrawPopupResourceStairs(interf.Player.GetFlagPriorities());
            }
            else
            {
                SetIcon(56, 129, GoodIcon((Resource.Type)(CurrentInventoryPriorityItem - 1)));
                DrawPopupResourceStairs(interf.Player.GetInventoryPriorities());
            }
        }

        void DrawQuitConfirmBox()
        {
            SetParagraph(Strings.Popup_QuitQuestion, 8, 19, 3, "quit question");
            foreach (var choice in GetQuitChoices(false))
                SetText(choice.X, choice.Y, choice.Text);
        }

        void DrawNoSaveQuitConfirmBox()
        {
            SetParagraph(Strings.Popup_UnsavedQuitQuestion, 8, 79, 5, "unsaved quit question");
            foreach (var choice in GetQuitChoices(true))
                SetText(choice.X, choice.Y, choice.Text);
        }

        internal static ChoiceText[] GetQuitChoices(bool unsaved) => unsaved
            ? ChoiceText.Layout(134, Strings.Popup_QuitSave, Strings.Popup_QuitYes, Strings.Popup_QuitNo)
            : ChoiceText.Layout(54, Strings.Popup_QuitYes, Strings.Popup_QuitNo);

        internal static Action? GetQuitChoiceAction(bool unsaved, int x, int y)
        {
            int index = ChoiceText.HitTest(GetQuitChoices(unsaved), x, y);
            return (unsaved, index) switch
            {
                (false, 0) => Action.QuitConfirm,
                (false, 1) => Action.QuitCancel,
                (true, 0) => Action.SaveAndQuit,
                (true, 1) => Action.NoSaveQuitConfirm,
                (true, 2) => Action.QuitCancel,
                _ => null
            };
        }

        void DrawExtendedOptionsBox(Action closeAction)
        {
            SetWrappedLabel(Strings.Popup_FastMapclick, 16, 12, 20, 29);
            SetWrappedLabel(Strings.Popup_FastBuilding, 16, 12, 45, 54);

            SetButton(112, 21, interf.GetOption(Option.FastMapClick) ? 288u : 220u, Action.OptionsFastMapclick);
            SetButton(112, 47, interf.GetOption(Option.FastBuilding) ? 288u : 220u, Action.OptionsFastBuilding);

            string value = Strings.Popup_MessagesAll;

            if (!interf.GetOption(Option.MessagesAll))
            {
                value = Strings.Popup_MessagesMost;

                if (!interf.GetOption(Option.MessagesMost))
                {
                    value = Strings.Popup_MessagesFew;

                    if (!interf.GetOption(Option.MessagesFew))
                    {
                        value = Strings.Popup_MessagesNone;
                    }
                }
            }

            SetText(16, 104, Strings.Popup_Messages);
            clickableTextField = SetText(96, 104, value);

            SetButton(104, 137, 61u, Action.ShowScrollOptions); // flip
            SetButton(120, 137, 60u, closeAction); // exit
        }

        void DrawScrollOptionsBox(Action closeAction)
        {
            SetWrappedLabel(Strings.Popup_PathwayScrolling, 16, 12, 20, 29);
            SetWrappedLabel(Strings.Popup_InvertScrolling, 16, 12, 45, 54);
            SetWrappedLabel(Strings.Popup_HideMouseWhileScrolling, 16, 12, 70, 79);
            SetWrappedLabel(Strings.Popup_ResetMouseAfterScrolling, 16, 12, 95, 104);

            SetButton(112, 21, interf.GetOption(Option.PathwayScrolling) ? 288u : 220u, Action.OptionsPathwayScrolling);
            SetButton(112, 47, interf.GetOption(Option.InvertScrolling) ? 288u : 220u, Action.OptionsInvertScrolling);
            SetButton(112, 73, interf.GetOption(Option.HideCursorWhileScrolling) ? 288u : 220u, Action.OptionsHideCursorWhileScrolling);
            SetButton(112, 98, interf.GetOption(Option.ResetCursorAfterScrolling) ? 288u : 220u, Action.OptionsResetCursorAfterScrolling);

            SetButton(104, 137, 61u, Action.ShowOptions); // flip
            SetButton(120, 137, 60u, closeAction); // exit
        }

        void DrawOptionsBox(Action closeAction)
        {
            SetText(16, 23, Strings.Popup_Music);
            SetWrappedLabel(Strings.Popup_SoundEffects, 16, 12, 39, 48);
            SetText(16, 63, Strings.Popup_Volume);

            // Music
            var player = Audio?.GetMusicPlayer();
            SetButton(112, 19, (player != null && player.Enabled) ? 288u : 220u, Action.OptionsMusic);

            // Sfx
            player = Audio?.GetSoundPlayer();
            SetButton(112, 39, (player != null && player.Enabled) ? 288u : 220u, Action.OptionsSfx);

            // Volume
            SetButton(96, 59, 220u, Action.OptionsVolumeMinus); // Volume minus 
            SetButton(112, 59, 221u, Action.OptionsVolumePlus); // Volume plus 

            float volume = 0.0f;
            Audio.Audio.IVolumeController volumeController = Audio?.GetVolumeController();

            if (volumeController != null)
            {
                volume = 99.0f * volumeController.Volume;
            }

            SetNumberText(72, 63, (uint)Misc.Round(volume));

            // Fullscreen
            SetText(16, 90, Strings.Popup_Fullscreen);

            SetButton(112, 86, interf.RenderView.Fullscreen ? 288u : 220u, Action.OptionsFullscreen);

            SetText(16, 108, Strings.Popup_Language);
            SetText(16, 120, LanguageSettings.DisplayName);
            SetButton(96, 115, 220u, Action.OptionsLanguagePrevious);
            SetButton(112, 115, 221u, Action.OptionsLanguageNext);

            SetButton(104, 137, 61u, Action.ShowExtendedOptions); // flip
            SetButton(120, 137, 60u, closeAction); // exit
        }

        void DrawMineOutputBox()
        {
            var building = TryToOpenBuildingPopup();

            if (building == null)
                return;

            if (building.BuildingType < Building.Type.StoneMine ||
                building.BuildingType > Building.Type.GoldMine)
            {
                interf.ClosePopup();
                return;
            }

            // Draw food present at mine
            uint stock = building.GetResourceCountInStock(0);
            uint stockLeftColumn = (stock + 1u) >> 1;
            uint stockRightColumn = stock >> 1;

            // Left column
            for (uint i = 0; i < stockLeftColumn; ++i)
            {
                SetIcon(16, 99 - 8 * (int)stockLeftColumn + (int)i * 16, 0x24); // meat (food) sprite
            }

            // Right column
            for (uint i = 0; i < stockRightColumn; ++i)
            {
                SetIcon(112, 99 - 8 * (int)stockLeftColumn + (int)i * 16, 0x24); // meat (food) sprite
            }

            // Calculate output percentage (simple WMA)
            int[] outputWeight = { 10, 10, 9, 9, 8, 8, 7, 7, 6, 6, 5, 5, 4, 3, 2, 1 };
            int output = 0;

            for (int i = 0; i < 15; ++i)
            {
                output += Misc.BitTest(building.Progress, i) ? outputWeight[i] : 0;
            }

            // Print output precentage
            SetText(56, 47, FormatPercentage(output));

            // draw picture of serf present
            uint serfSprite = 0xdcu; // minus box

            if (building.HasSerf)
                serfSprite = 0x11; // miner

            SetIcon(88, 84, BuildingPortrait(serfSprite, building));

            // draw building
            var info = interf.RenderView.DataSource.GetSpriteInfo(Data.Resource.MapObject, Render.RenderBuilding.MapBuildingSprite[(int)building.BuildingType]);

            int x = (Width - info.Width) / 2;
            SetBuildingIcon(x, 69, Render.RenderBuilding.MapBuildingSprite[(int)building.BuildingType]);

            // draw texts
            SetText(16, 13, Strings.Popup_MiningOutput);

            SetButton(120, 137, 60u, Action.CloseBox); // exit
        }

        // A campaign teaches this later. What a save already uses can still be switched off.
        bool MayPrioritize(Building site) => site is { CanPrioritizeConstruction: true } &&
            (site.ConstructionPriority || interf.Game.Unlocked(Game.Lessons.SitePriority));

        bool CanPrioritize(Building site) =>
            Box == Type.OrderedBld && MayPrioritize(site) &&
            ReferenceEquals(site, demolitionTarget) && site.Index == interf.Player.SelectedObjectIndex && CanDemolishTarget();

        void DrawOrderedBuildingBox()
        {
            if (wagonSite != null) return; // External site panel only.
            var building = TryToOpenBuildingPopup();

            if (building == null)
                return;

            var type = building.BuildingType;
            var info = interf.RenderView.DataSource.GetSpriteInfo(Data.Resource.MapObject, Render.RenderBuilding.MapBuildingSprite[(int)type]);

            int x = (Width - info.Width) / 2;

            SetBuildingIcon(x, 49, type);

            SetWrappedLabel(Strings.Popup_OrderedBuilding, 16, 15, 13, 23);
            if (CanPrioritize(building))
            {
                SetText(16, 37, Strings.Popup_Prioritize);
                SetButton(116, 32, building.ConstructionPriority ? 288u : 220u, Action.ToggleConstructionPriority);
            }

            if (building.HasSerf)
            {
                if (building.Progress == 0)
                {
                    // Digger 
                    SetIcon(18, 121, 0xbu);
                }
                else
                {
                    // Builder 
                    SetIcon(18, 121, 0xcu);
                }
            }
            else
            {
                // Minus box 
                SetIcon(18, 121, 0xdcu);
            }

#if !WIMPELTAL_BROWSER
            if (!building.IsDone && building.BuildingType != Building.Type.Castle)
            {
                DrawMaterialRow(0, 41u, 115, 136);
                DrawMaterialRow(1, 43u, 132, 118); // Keep the close button clear.
            }

            void DrawMaterialRow(int slot, uint icon, int y, int right)
            {
                const int left = 36, width = 16;
                int present = (int)building.GetResourceCountInStock(slot);
                int count = Math.Max(present, (int)building.GetMaximumInStock(slot));
                int step = count < 2 ? width : Math.Min(width, (right - left - width) / (count - 1));
                for (int i = 0; i < count; i++)
                    SetIcon(left + i * step, y, icon,
                        atlasIndex: i < present ? icon : icon + Render.TextureAtlasManager.MissingMaterialOffset);
            }
#endif

            SetButton(120, 137, 0x3c, Action.CloseBox); // exit
        }

        void DrawDefendersBox()
        {
            var player = interf.Player;

            if (player.SelectedObjectIndex == 0)
            {
                interf.ClosePopup();
                return;
            }

            var building = player.Game.GetBuilding(player.SelectedObjectIndex);

            if (building == null || building.IsBurning || building.Player != player.Index)
            {
                interf.ClosePopup();
                return;
            }

            var buildingType = building.BuildingType;

            if (buildingType != Building.Type.Hut &&
                buildingType != Building.Type.Tower &&
                buildingType != Building.Type.Fortress)
            {
                interf.ClosePopup();
                return;
            }

            // draw building sprite
            int x = 0;
            int y = 0;

            switch (buildingType)
            {
                case Building.Type.Hut:
                    x = 56;
                    y = 29;
                    break;
                case Building.Type.Tower:
                    x = 40;
                    y = 15;
                    break;
                case Building.Type.Fortress:
                    x = 40;
                    y = 10;
                    break;
                default:
                    Debug.NotReached();
                    return;
            }

            SetBuildingIcon(x, y, buildingType);

            // draw gold stock
            uint goldStock = building.GetResourceCountInStock(1);

            if (building.MilitaryBeerCount > 0)
            {
                // Gold arriving after beer can fill both stores at once.
                SetIcon(16, 25, GoodIcon(Resource.Type.GoldBar));
                SetNumberText(20, 44, goldStock);
                SetIcon(112, 25, GoodIcon(Resource.Type.Beer));
                SetNumberText(116, 44, (uint)building.MilitaryBeerCount);
            }
            else if (goldStock > 0)
            {
                uint left = (goldStock + 1) / 2;
                uint right = goldStock / 2;

                for (uint i = 0; i < left; ++i)
                {
                    SetIcon(16, (int)(41u - 8u * left + 16u * i), 0x30u);
                }

                for (uint i = 0; i < right; ++i)
                {
                    SetIcon(112, (int)(41u - 8u * left + 16u * i), 0x30u);
                }
            }

            // draw heading string
            SetText(32, 71, Strings.Popup_Defenders);

            // draw knights
            uint nextKnight = building.FirstKnight;
            int columns = buildingType == Building.Type.Fortress ? 4 : 3;
            int leftKnight = columns == 4 ? 16 : 32;

            for (int i = 0; nextKnight != 0; ++i)
            {
                var knight = player.Game.GetSerf(nextKnight);

                SetIcon(leftKnight + 32 * (i % columns), 81 + 16 * (i / columns), WorkerPortrait(7u + (uint)knight.SerfType, knight));

                nextKnight = knight.NextKnight;
            }

            DrawArenaReservations(building, 108, 114);
            DrawPatrolButton(building);
            SetButton(120, 137, 0x3c, Action.CloseBox); // exit
        }

        bool patrolButtonVisible;
        uint displayedArenaReservations;
        int displayedArenaState;

        void DrawArenaReservations(Building building, int x, int y)
        {
            displayedArenaReservations = building.ArenaReservedKnights;
            if (displayedArenaReservations == 0)
                return;

            SetIcon(x, y, Render.CustomSprites.ArenaAwayIconIndex);
            SetNumberText(x + 17, y + 4, displayedArenaReservations);
        }

        bool ShowsPatrolButton(Building building) => interf.AccessRights == Viewer.Access.Player &&
            building?.BuildingType is Building.Type.Tower or Building.Type.Fortress &&
            building.CanSendPatrol(interf.Player);

        uint lastDetailTime;
        internal void RefreshBuildingPopups()
        {
            // Browser detail pages pull their own fresh snapshots.
            if (Displayed && !interf.RenderView.UseExternalPanel &&
                Box is Type.BuildingStock or Type.MineOutput or Type.Defenders &&
                lastDetailTime != interf.Game.GameTime)
            {
                lastDetailTime = interf.Game.GameTime;
                SetRedraw();
            }
            if (!Displayed || Box is not (Type.Defenders or Type.ResourceDirections or Type.TrainingArena))
                return;

            var building = interf.Game.GetBuilding(interf.Player.SelectedObjectIndex);
            if (Box == Type.TrainingArena)
            {
                int currentState = building?.ArenaDuelActive == true ? 2 : building?.ArenaParticipantCount > 0 ? 1 : 0;
                if (building == null || building.IsBurning || currentState != displayedArenaState)
                    SetRedraw();
                return;
            }

            if (displayedArenaReservations != (building?.ArenaReservedKnights ?? 0) ||
                Box == Type.Defenders && patrolButtonVisible != ShowsPatrolButton(building))
                SetRedraw();
        }

        void DrawPatrolButton(Building building)
        {
            patrolButtonVisible = ShowsPatrolButton(building);
            if (!patrolButtonVisible)
                return;

            SetButton(8, 137, 0x3fu, Action.SendPatrol);
            SetText(27, 141, Strings.Popup_SendPatrol);
        }

        static readonly int[] FlagLayout = new int[]
        {
            9, 24,
            5, 24,
            3, 44,
            5, 64,
            9, 64,
            11, 44
        };

        // flag menu
        void DrawTransportInfoBox()
        {
            if (interf.Player.SelectedObjectIndex == 0)
            {
                interf.ClosePopup();
                return;
            }

            var flag = interf.Game.GetFlag(interf.Player.SelectedObjectIndex);

            if (flag.CanMergeNearbyPaths())
                SetButton(64, 60, 0x135, Action.MergePaths, true);

            SetFlagIcon(72, 49);

            var cycle = DirectionCycleCW.CreateDefault();
            List<Direction> nearbyPathPositions = new List<Direction>();

            foreach (var direction in cycle)
            {
                int index = 5 - (int)direction;
                int x = 8 + 8 * FlagLayout[index * 2];
                int y = 9 + FlagLayout[index * 2 + 1];

                if (flag.HasPath(direction))
                {
                    nearbyPathPositions.Add(direction);

                    uint sprite = 0xdcu; // minus box

                    if (flag.HasTransporter(direction))
                        sprite = 0x120u; // check box

                    SetIcon(x, y, sprite);
                }
            }

            SetText(8, 13, Strings.Popup_TransportInfo);

            if (interf.AccessRights == Viewer.Access.Player)
                SetButton(24, 105, 0x1cu, Action.SendGeologist); // send geologist

            SetButton(120, 137, 0x3c, Action.CloseBox); // exit

            // draw resources
            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                if (Resource.Goods.IsAvailable(flag.GetResourceAtSlot(i)))
                {
                    SetIcon(8 + 8 * (7 + 2 * (i & 3)), 97 + 16 * (i >> 2), GoodIcon(flag.GetResourceAtSlot(i)));
                }
            }
        }

        Building TryToOpenBuildingPopup()
        {
            if (interf.Player.SelectedObjectIndex == 0)
            {
                interf.ClosePopup();
                return null;
            }

            var building = interf.Game.GetBuilding(interf.Player.SelectedObjectIndex);

            if (building == null || building.IsBurning)
            {
                interf.ClosePopup();
                return null;
            }

            return building;
        }

        static readonly uint[] MapBuildingSerfSprite = new uint[]
        {
            0xdc, 0x13, 0x0d, 0x19,
            0x0f, 0xdc, 0xdc, 0xdc,
            0xdc, 0x10, 0xdc, 0xdc,
            0x16, 0x15, 0x14, 0x17,
            0x18, 0x0e, 0x12, 0x1a,
            0x1b, 0xdc, 0xdc, 0x12,
            0xdc, 0xdc, 0xdc, 0x18, 0xdc, 0xdc, 0x1b, 0xdc, 0x0e
        };

        void DrawBuildingStockBox()
        {
            var building = TryToOpenBuildingPopup();

            if (building == null)
                return;

            // draw list of resources
            for (int j = 0; j < Building.MaxStock; ++j)
            {
                if (building.IsStockActive(j))
                {
                    uint stock = building.GetResourceCountInStock(j);

                    if (stock > 0)
                    {
                        uint sprite = GoodIcon(building.GetResourceTypeInStock(j));

                        for (int i = 0; i < stock; ++i)
                            SetIcon(8 + 8 * (8 - (int)stock + 2 * i), 119 - j * 20, sprite);
                    }
                    else
                    {
                        SetIcon(64, 119 - j * 20, 0xdcu); // minus box
                    }
                }
            }

            // draw picture of serf present
            uint serfSprite = 0xdcu; // minus box

            if (building.HasSerf)
                serfSprite = MapBuildingSerfSprite[(int)building.BuildingType];

            if (building.BuildingType == Building.Type.Tavern)
            {
                int guest = 0;
                foreach (var visitor in building.TavernGuests())
                    SetIcon(16 + 32 * guest++, 98, 8u + (uint)visitor.SerfType);
                SetText(10, 48, $"{guest}/{Building.TavernSeats}");
            }
            else
                SetIcon(16, 45, BuildingPortrait(serfSprite, building));

            // draw building
            var info = interf.RenderView.DataSource.GetSpriteInfo(Data.Resource.MapObject, Render.RenderBuilding.MapBuildingSprite[(int)building.BuildingType]);

            int x = (Width - info.Width) / 2;
            SetBuildingIcon(x, building.BuildingType == Building.Type.Tavern ? 31 : 39, building.BuildingType);

            // draw texts
            if (building.BuildingType == Building.Type.Tavern)
                SetCenteredText(Strings.Popup_Tavern, 13);
            else if (building.BuildingType == Building.Type.Brewery)
                SetCenteredText(Strings.Popup_Brewery, 13);
            else
                SetWrappedLabel(Strings.Popup_BuildingStock, 16, 15, 13, 23);

            SetButton(120, 137, 60u, Action.CloseBox); // exit
        }

        void DrawCastleResourcesBox()
        {
            var building = TryToOpenBuildingPopup();

            if (building == null)
                return;

            var inventory = building.Inventory;
            var resources = inventory.GetAllResources();

            DrawResourcesBox(resources);

            SetButton(104, 137, 61u, Action.ShowCastleSerfs); // flip
            SetButton(120, 137, 60u, Action.CloseBox); // exit
        }

        void DrawCastleSerfBox()
        {
            var building = TryToOpenBuildingPopup();

            if (building == null)
                return;

            var type = building.BuildingType;

            if (type is not (Building.Type.Stock or Building.Type.Castle or Building.Type.Harbour))
            {
                interf.ClosePopup();
                return;
            }

            uint[] serfCounts = new uint[27];
            var inventory = building.Inventory;

            foreach (var serf in interf.Game.GetSerfsInInventory(inventory))
            {
                ++serfCounts[(int)serf.SerfType];
            }

            DrawSerfsBox(serfCounts, -1);

            SetButton(104, 137, 61u, Action.ShowResourceDirections); // flip
            SetButton(120, 137, 60u, Action.CloseBox); // exit
        }

        void DrawResourceDirectionBox()
        {
            var building = TryToOpenBuildingPopup();

            if (building == null)
                return;

            var type = building.BuildingType;

            if (type == Building.Type.Castle)
            {
                uint[] knights = new uint[5];

                // follow linked list of knights on duty
                uint serfIndex = building.FirstKnight;

                while (serfIndex != 0)
                {
                    var serf = interf.Game.GetSerf(serfIndex);
                    var serfType = serf.SerfType;

                    if (serfType < Serf.Type.Knight0 || serfType > Serf.Type.Knight4)
                        throw new WimpeltalException(interf.Game, ErrorSystemType.UI, "Not a knight among the castle defenders.");

                    ++knights[serfType - Serf.Type.Knight0];

                    serfIndex = serf.NextKnight;
                }

                // 5 knight types
                for (int i = 0; i < 5; ++i)
                {
                    SetIcon(104, 25 + i * 20, (uint)(33 - i));
                    SetNumberText(120, 29 + i * 20, knights[4 - i]);
                }
                DrawArenaReservations(building, 8, 117);
            }
            else if (type is not (Building.Type.Stock or Building.Type.Harbour))
            {
                interf.ClosePopup();
                return;
            }
            else
                displayedArenaReservations = 0;

            SetIcon(40, 25, 0x128); // resource direction box
            SetIcon(40, 89, 0x129); // serf direction box

            var inventory = building.Inventory;
            var resourceMode = inventory.ResourceMode;
            var serfMode = inventory.SerfMode;

            switch (resourceMode)
            {
                case Inventory.Mode.In:
                    SetIcon(80, 25, 288);
                    SetButton(80, 41, 220, Action.ResourceModeStop, true);
                    SetButton(80, 57, 220, Action.ResourceModeOut, true);
                    break;
                case Inventory.Mode.Stop:
                    SetButton(80, 25, 220, Action.ResourceModeIn, true);
                    SetIcon(80, 41, 288);
                    SetButton(80, 57, 220, Action.ResourceModeOut, true);
                    break;
                case Inventory.Mode.Out:
                    SetButton(80, 25, 220, Action.ResourceModeIn, true);
                    SetButton(80, 41, 220, Action.ResourceModeStop, true);
                    SetIcon(80, 57, 288);
                    break;
            }

            switch (serfMode)
            {
                case Inventory.Mode.In:
                    SetIcon(80, 89, 288);
                    SetButton(80, 105, 220, Action.SerfModeStop, true);
                    SetButton(80, 121, 220, Action.SerfModeOut, true);
                    break;
                case Inventory.Mode.Stop:
                    SetButton(80, 89, 220, Action.SerfModeIn, true);
                    SetIcon(80, 105, 288);
                    SetButton(80, 121, 220, Action.SerfModeOut, true);
                    break;
                case Inventory.Mode.Out:
                    SetButton(80, 89, 220, Action.SerfModeIn, true);
                    SetButton(80, 105, 220, Action.SerfModeStop, true);
                    SetIcon(80, 121, 288);
                    break;
            }

            SetButton(104, 137, 61u, Action.ShowCastleResources); // flip
            SetButton(120, 137, 60u, Action.CloseBox); // exit
        }

        void DrawKnightSettingsBox()
        {
            var player = interf.Player;

            // The top row shows actual knights by rank. Recruitment is automatic.
            for (int rank = 0; rank < 5; ++rank)
            {
                int x = 16 + 24 * rank;
                SetIcon(x, 13, (uint)(29 + rank));
                SetNumberText(x, 32, player.GetSerfCount((Serf.Type)((int)Serf.Type.Knight0 + rank)));
            }
            SetIcon(24, 49, 58u); // sword
            SetIcon(40, 49, 59u); // shield
            SetNumberText(64, 53, player.KnightEquipmentSets());

            // knight morale and gold deposit
            SetText(56, 72, FormatPercentage((100 * player.KnightMorale) / 0x1000));
            SetText(56, 82, player.GoldDeposited.ToString());
            SetIcon(32, 73, 304u); // scared knight
            SetIcon(96, 73, 303u); // angry knight

            // castle knights wanted
            SetNumberText(56, 128, player.CastleKnightsWanted);
            SetNumberText(56, 138, player.CastleKnights);
            SetButton(32, 129, 220u, Action.DecreaseCastleKnights); // minus
            SetButton(80, 129, 221u, Action.IncreaseCastleKnights); // plus

            // send strongest
            SetButton(24, 93, 302u, Action.SetCombatMode); // send strongest control
            // checkbox for send strongest
            if (player.SendStrongest)
            {
                SetButton(56, 93, 220u, Action.SetCombatModeWeak);
                SetIcon(56, 109, 288u);
            }
            else
            {
                SetIcon(56, 93, 288u);
                SetButton(56, 109, 220u, Action.SetCombatModeStrong);
            }

            // cycle knights
            SetButton(88, 93, 301u, Action.CycleKnights, true);

            // exit
            SetButton(120, 137, 60u, Action.ShowSettlerMenu); // exit button
        }

        // The original has two by two faces. A fifth realm needs a third column.
        internal static (int X, int Y, int Width, int Height) GetPlayerFaceCell(int player, int seats)
        {
            int columns = seats > 4 ? 3 : 2;
            int column = player % columns;
            int left = column * 128 / columns;

            return (8 + left, 9 + player / columns * 72, (column + 1) * 128 / columns - left, 72);
        }

        void DrawPlayerFacesBox()
        {
            int seats = interf.Game.GetPlayer(4) == null ? 4 : Game.MAX_PLAYER_COUNT;

            for (int i = 0; i < Game.MAX_PLAYER_COUNT; ++i)
            {
                playerFaceBackgrounds[i].Visible = i < seats;

                if (i >= seats)
                    continue;

                var (x, y, width, height) = GetPlayerFaceCell(i, seats);

                playerFaceBackgrounds[i].X = TotalX + x;
                playerFaceBackgrounds[i].Y = TotalY + y;
                playerFaceBackgrounds[i].Resize(width, height);
                playerFaceBackgrounds[i].Layer = Layer;

                // The portraits are 32 pixels wide.
                x += (width - 32) / 2;
                y += 4;

                if (interf.Game.GetPlayer((uint)i) is { } player)
                {
                    SetButton(x, y, GetPlayerFaceSprite(player.Face), Action.JumpToPlayer1 + i);
                }
                else
                {
                    SetIcon(x, y, 281u);
                }
            }
        }

        /* Picture of the current game end stage, or -1: first the result (the
           human player won, player 2 won a two player game, lost), then after a
           won mission the mission's picture from the table @0x1d943, by the
           mission number (Amiga @0x1d6e8). */
        int GetGameEndPicture()
        {
            var game = interf.Game;
            int winner = Math.Max(0, game.WinningPlayer);

            if (ShowsDefeat)
                return gameEndStage == 0 ? 2 : -1;

            if (gameEndStage == 0)
            {
                if (winner == 0)
                    return 0;

                if (game.GameTypeValue == (int)Game.GameType.TwoPlayers && winner == 1)
                    return 1;

                return 2;
            }
            else if (gameEndStage == 2)
            {
                int[] missionPicture = {
                    -1, 3, -1, -1, 4, -1, -1, 5, -1, -1, 6, -1, -1, 7, -1, -1,
                    8, -1, -1, 9, -1, -1, 10, -1, -1, 11, -1, -1, 12, -1, 13
                };
                int mission = game.MissionLevel + 1;

                if (game.GameTypeValue != (int)Game.GameType.Mission || winner != 0 ||
                    mission < 1 || mission > 30)
                {
                    return -1;
                }

                return missionPicture[mission];
            }

            return -1;
        }

        // One text per seat, in the order of PlayerInfo.PlayerColors.
        internal static string GetVictoryMessage(int winner)
        {
            string[] victoryMessages = {
                Strings.Popup_BlueVictory, Strings.Popup_RedVictory,
                Strings.Popup_VioletVictory, Strings.Popup_YellowVictory,
                Strings.Popup_GreenVictory
            };

            return victoryMessages[winner];
        }

        /* End of the game: the result picture, then the winner and the result
           with the texts of the original, then the mission's picture (Amiga popup
           box 54 @0x1d6e8). */
        void DrawGameEndBox()
        {
            if (gameEndStage != 1)
            {
                for (int i = 0; i < Game.MAX_PLAYER_COUNT; ++i)
                    playerFaceBackgrounds[i].Visible = false;

                int picture = GetGameEndPicture();

                if (picture >= 0)
                {
                    SetIcon(8, 9, (uint)picture, Data.Resource.ArtBox);
                }

                return;
            }

            var game = interf.Game;
            int winner = Math.Max(0, game.WinningPlayer);

            if (ShowsDefeat)
            {
                SetCenteredParagraph(Strings.Popup_RealmDefeated, 15, 25, 35, 45, 55);
                return;
            }

            if (game.GetPlayer((uint)winner) is { } player)
            {
                playerFaceBackgrounds[winner].X = TotalX + 48;
                playerFaceBackgrounds[winner].Y = TotalY + 65;
                playerFaceBackgrounds[winner].Resize(48, 72);
                playerFaceBackgrounds[winner].Layer = Layer;
                playerFaceBackgrounds[winner].Visible = true;

                SetIcon(56, 69, GetPlayerFaceSprite(player.Face));
            }

            switch (game.GameTypeValue)
            {
                case (int)Game.GameType.Mission:
                    if (winner == 0)
                    {
                        SetCenteredParagraph(Strings.Popup_MissionWon, 13, 25, 35, 45, 55);
                    }
                    else
                    {
                        SetCenteredParagraph(Strings.Popup_MissionLost, 15, 25, 35, 45, 55);
                    }
                    break;
                case (int)Game.GameType.Tutorial:
                    SetCenteredParagraph(Strings.Popup_TutorialCompleted, 13, 25, 35, 45);
                    break;
                default:
                    SetCenteredParagraph(GetVictoryMessage(winner), 15, 25, 35, 45);
                    break;
            }
        }

        /* The task of the tutorial, shown when it starts. The original
           only gives it in the manual; these are the goals the game
           checks. */
        void DrawTutorialOrdersBox()
        {
            /* The font has no comma. */
            string[] orders = {
                Strings.Popup_TutorialOrder1,
                Strings.Popup_TutorialOrder2,
                Strings.Popup_TutorialOrder3,
                Strings.Popup_TutorialOrder4,
                Strings.Popup_TutorialOrder5,
                Strings.Popup_TutorialOrder6
            };

            var game = interf.Game;
            int level = game.TutorialLevel;

            if (level < 1 || level > 6)
            {
                return;
            }

            SetCenteredText(FormatTutorialTitle(level), 15);
            SetCenteredText(Strings.Popup_TutorialOrders, 35);

            SetParagraph(orders[level - 1], 8, 55, 9, "tutorial orders");
        }

        void DrawDemolishBox()
        {
            SetButton(120, 137, 60u, Action.CloseBox); // exit button
            SetButton(64, 54, 288u, Action.Demolish); // checkbox

            SetCenteredText(Strings.Popup_Demolish, 19, 39, 77, 95);
        }

        void DrawBld1Box()
        {
            SetBuildingIcon(8, 14, Building.Type.Stock);
            SetBuildingIcon(24, 86, Building.Type.Hut);
            SetBuildingIcon(72, 16, Building.Type.Tower);
            SetBuildingIcon(56, 78, Building.Type.Fortress);

            SetFlagIcon(40, 121);

            SetIcon(8, 137, 61u); // flipbox
            SetIcon(120, 137, 60u); // exit
        }

        void DrawBld2Box()
        {
            SetBuildingIcon(24, 13, Building.Type.Residence);
            SetBuildingIcon(72, 15, Building.Type.Sawmill);
            SetBuildingIcon(8, 77, Building.Type.WeaponSmith);
            SetBuildingIcon(72, 74, Building.Type.Stonecutter);
            SetBuildingIcon(40, 114, Building.Type.Forester);
            SetBuildingIcon(72, 116, Building.Type.Lumberjack);

            SetIcon(8, 137, 61u); // flipbox
            SetIcon(120, 137, 60u); // exit
        }

        void DrawBld3Box()
        {
            SetBuildingIcon(8, 11, Building.Type.PigFarm);
            SetBuildingIcon(72, 12, Building.Type.Farm);
            SetBuildingIcon(8, 70, Building.Type.Fisher);
            SetBuildingIcon(72, 69, Building.Type.Butcher);
            SetBuildingIcon(40, 84, Building.Type.Mill);
            SetBuildingIcon(72, 109, Building.Type.Baker);

            SetIcon(8, 137, 61u); // flipbox
            SetIcon(120, 137, 60u); // exit
        }

        void DrawBld4Box()
        {
            SetBuildingIcon(8, 13, Building.Type.StoneMine);
            SetBuildingIcon(40, 13, Building.Type.CoalMine);
            SetBuildingIcon(72, 13, Building.Type.IronMine);
            SetBuildingIcon(104, 13, Building.Type.GoldMine);
            SetBuildingIcon(24, 99, Building.Type.SteelSmelter);
            SetBuildingIcon(72, 99, Building.Type.GoldSmelter);

            SetIcon(8, 137, 61u); // flipbox
            SetIcon(120, 137, 60u); // exit
        }

        void DrawSaveBox()
        {
            SetText(32, 11, Strings.Popup_SaveGame);

            SetButton(8, 137, 224u, Action.Save); // save button
            SetButton(120, 137, 60u, Action.ShowSettlerMenu); // exit button
        }

        void DrawDiskMessageBox()
        {
            uint iconIndex = 220u;
            var closeAction = Action.CloseBox;

            switch (GameStore.Instance.LastOperationResult)
            {
                case GameStore.LastOperationStatus.SaveSuccess:
                    SetCenteredText(Strings.Popup_SaveSuccess, 33, 74);
                    iconIndex = 288u;
                    closeAction = Action.QuitConfirm;
                    break;
                case GameStore.LastOperationStatus.SaveFail:
                    SetCenteredText(Strings.Popup_SaveFail, 33, 74);
                    closeAction = Action.QuitCancel;
                    break;
                case GameStore.LastOperationStatus.LoadSuccess:
                    SetCenteredText(Strings.Popup_LoadSuccess, 33, 74);
                    iconIndex = 288u;
                    break;
                case GameStore.LastOperationStatus.LoadFail:
                    SetCenteredText(Strings.Popup_LoadFail, 33, 74);
                    break;
                default:
                    SetRedraw();
                    interf.ClosePopup();
                    return;
            }

            SetIcon(48, 110, 93u); // disk symbol
            SetIcon(80, 110, iconIndex); // success/failed symbol
            SetButton(120, 137, 60u, closeAction); // exit button
        }

        void SelectPriorityItem(Resource.Type resource)
        {
            if (Box == Type.TransportPriorities)
                CurrentTransportPriorityItem = (uint)resource + 1;
            else
                CurrentInventoryPriorityItem = (uint)resource + 1;
        }

        void MoveTransportItem(bool up, bool toEnd)
        {
            var player = interf.Player;
            DirtyArrayWithEnumIndex<Resource.Type, byte> priorities;
            int currentItem;

            if (Box == Type.TransportPriorities)
            {
                priorities = player.GetFlagPriorities();
                currentItem = (int)CurrentTransportPriorityItem - 1;
            }
            else // inventory priorities
            {
                priorities = player.GetInventoryPriorities();
                currentItem = (int)CurrentInventoryPriorityItem - 1;
            }

            if (interf.Game.Online is { } online) online.Queue(22, (uint)currentItem, up ? 1u : 0u, toEnd ? 1u : 0u);
            else player.MoveTransportItemPriority(up, toEnd, priorities, (Resource.Type)currentItem);

            byte clientMoveFlags = 0;

            if (up)
                clientMoveFlags |= 0x01;
            if (toEnd)
                clientMoveFlags |= 0x02;

            if (Box == Type.TransportPriorities)
                SendClientSettingChange(UserActionGameSetting.FlagPriority, (byte)currentItem, clientMoveFlags);
            else
                SendClientSettingChange(UserActionGameSetting.InventoryPriority, (byte)currentItem, clientMoveFlags);
        }

        void SendClientSettingChange(UserActionGameSetting setting, params byte[] values)
        {
            SendClientUserAction(() => UserActionData.CreateChangeSettingUserAction(Network.Global.SpontaneousMessage, interf.Game, setting, values));
        }

        void SendClientSettingChange(UserActionGameSetting setting, ushort value)
        {
            SendClientUserAction(() => UserActionData.CreateChangeSettingUserAction(Network.Global.SpontaneousMessage, interf.Game, setting, value));
        }

        void SendClientUserAction(Func<UserActionData> userActionDataProvider)
        {
            if (interf.Viewer is ClientViewer clientViewer)
                clientViewer.SendUserAction(userActionDataProvider?.Invoke());
        }

        void HandleAction(Action action, int x, int y, object tag = null)
        {
            SetRedraw();

            var player = interf.Player;
            bool spectator = interf.AccessRights != Viewer.Access.Player;

            switch (action)
            {
                case Action.CloseBox:
                    interf.ClosePopup();
                    break;
                case Action.ShowSettlerMenu:
                    SetBox(Type.SettlerMenu);
                    break;
                case Action.ShowMissionProgress:
                    if (interf.Game.HasMissionGoals) SetBox(Type.MissionProgress);
                    break;
                case Action.ShowStatMenu:
                    SetBox(Type.StatMenu);
                    break;
                case Action.BuildFlag:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        interf.BuildFlag();
                        interf.ClosePopup();
                    }
                    break;
                case Action.ToggleConstructionPriority:
                    if (CanPrioritize(demolitionTarget))
                    {
                        var site = demolitionTarget;
                        bool enabled = !site.ConstructionPriority;
                        if (interf.Game.Online?.Queue(15, site.Index, site.Position, enabled ? 1u : 0u) ?? site.SetConstructionPriority(enabled))
                            SendClientUserAction(() => UserActionData.CreateConstructionPriorityUserAction(
                                Network.Global.SpontaneousMessage, interf.Game, site, enabled));
                    }
                    break;
                case >= Action.ArenaRank1 and <= Action.ArenaRank4:
                    if (Box == Type.TrainingArena && interf.Game.GetBuilding(player.SelectedObjectIndex) is { } arena &&
                        SetTrainingRanks((int)arena.Index, arena.ArenaRanks ^ (1 << (action - Action.ArenaRank1))))
                        SetRedraw();
                    break;
                case Action.PromoteCarrier:
                    var carrier = interf.Game.GetSerf(CarrierIndex);
                    bool queued = interf.PromoteCarrier(carrier, carrier?.FindTrainingResidence());
                    PlaySound(queued ? Wimpeltal.Audio.Audio.TypeSfx.Accepted : Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    if (queued)
                        interf.ClosePopup();
                    else
                        SetRedraw();
                    break;
                case Action.SendPatrol:
                    var patrolBuilding = interf.Game.GetBuilding(player.SelectedObjectIndex);
                    bool patrolSent = ShowsPatrolButton(patrolBuilding) && interf.SendPatrol(patrolBuilding);
                    PlaySound(patrolSent ? Wimpeltal.Audio.Audio.TypeSfx.Accepted : Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    if (patrolSent)
                        interf.ClosePopup();
                    break;
                case Action.BuildBuilding:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        interf.BuildBuilding((Building.Type)tag);
                        interf.ClosePopup();
                    }
                    break;
                case Action.ShowFoodProductionCycle:
                    SetBox(Type.FoodProductionCycle);
                    break;
                case Action.ShowMaterialProductionCycle:
                    SetBox(Type.MaterialProductionCycle);
                    break;
                case Action.ShowBuildingStats:
                    SetBox(Type.BuildingStats1);
                    break;
                case Action.ShowSettlerStats:
                    SetBox(Type.SettlerStats);
                    break;
                case Action.ShowFoodDistribution:
                    SetBox(Type.FoodDistribution);
                    break;
                case Action.ShowTransportPriorities:
                    SetBox(Type.TransportPriorities);
                    break;
                case Action.ShowInventoryPriorities:
                    SetBox(Type.InventoryPriorities);
                    break;
                case Action.ShowKnightSettings:
                    SetBox(Type.KnightSettings);
                    break;
                case Action.ShowOptions:
                    SetBox(Type.Options);
                    break;
                case Action.ShowExtendedOptions:
                    SetBox(Box == Type.GameInitOptions ? Type.ExtendedGameInitOptions : Type.ExtendedOptions);
                    break;
                case Action.ShowScrollOptions:
                    SetBox(Box == Type.ExtendedGameInitOptions ? Type.GameInitScrollOptions : Type.ScrollOptions);
                    break;
                case Action.ShowQuit:
                    if (interf.CanLeaveAfterSave)
                        goto case Action.QuitConfirm;
                    SetBox(Type.QuitConfirm);
                    break;
                case Action.DefaultFoodDistribution:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        if (interf.Game.Online is { } food) food.Queue(25, 1);
                        else player.ResetFoodPriority();
                        SendClientSettingChange(UserActionGameSetting.ResetFoodDistribution);
                    }
                    break;
                case Action.DefaultTransportPriorities:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        if (Box == Type.TransportPriorities)
                        {
                            if (interf.Game.Online is { } flags) flags.Queue(25, 0);
                            else player.ResetFlagPriority();
                            SendClientSettingChange(UserActionGameSetting.FlagPriority, (byte)0xff);
                        }
                        else
                        {
                            player.ResetInventoryPriority();
                            SendClientSettingChange(UserActionGameSetting.InventoryPriority, (byte)0xff);
                        }
                    }
                    break;
                case Action.TransportPriorityToTop:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        MoveTransportItem(true, true);
                    }
                    break;
                case Action.TransportPriorityToBottom:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        MoveTransportItem(false, true);
                    }
                    break;
                case Action.TransportPriorityUp:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        MoveTransportItem(true, false);
                    }
                    break;
                case Action.TransportPriorityDown:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        MoveTransportItem(false, false);
                    }
                    break;
                case Action.BuildingStatsFlip:
                    SetBox(Box switch
                    {
                        Type.BuildingStats4 => Type.BuildingStatsResidences,
                        Type.BuildingStatsResidences => Type.BuildingStatsHospitality,
                        Type.BuildingStatsHospitality => Type.BuildingStats1,
                        _ => Box + 1
                    });
                    break;
                case Action.ShowResourceStatistics:
                    SetBox(Type.ResourceStatistics);
                    break;
                case Action.ShowPlayerStatistics:
                    SetBox(Type.PlayerStatistics);
                    break;
                case Action.PlayerStatisticsSetScale30Min:
                case Action.PlayerStatisticsSetScale120Min:
                case Action.PlayerStatisticsSetScale600Min:
                case Action.PlayerStatisticsSetScale3000Min:
                    currentPlayerStatisticsMode = (currentPlayerStatisticsMode & 0xc) | (action - Action.PlayerStatisticsSetScale30Min);
                    break;
                case Action.PlayerStatisticsSetAspectAll:
                case Action.PlayerStatisticsSetAspectLand:
                case Action.PlayerStatisticsSetAspectBuildings:
                case Action.PlayerStatisticsSetAspectMilitary:
                    currentPlayerStatisticsMode = (currentPlayerStatisticsMode & 0x3) | ((action - Action.PlayerStatisticsSetAspectAll) << 2);
                    break;
                case Action.ShowPlayerFaces:
                    SetBox(Type.PlayerFaces);
                    break;
                case Action.ShowKnightLevel:
                    SetBox(Type.KnightLevel);
                    break;
                case Action.SetCombatMode:
                    // the button/icon is 32x32 but we use only the right 16x32 half of it
                    if (x >= 16)
                    {
                        if (y < 16)
                            HandleAction(Action.SetCombatModeWeak, x, y);
                        else
                            HandleAction(Action.SetCombatModeStrong, x, y);
                    }
                    break;
                case Action.SetCombatModeWeak:
                case Action.SetCombatModeStrong:
                case Action.SetCombatModeMiddle:
                    var priority = action switch
                    {
                        Action.SetCombatModeMiddle => AttackOrder.Middle,
                        Action.SetCombatModeStrong => AttackOrder.Strongest,
                        _ => AttackOrder.Weakest
                    };
                    if (spectator || (priority == AttackOrder.Middle && !interf.Game.MiddleAttackRules))
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else if (player.AttackPriority != priority)
                    {
                        if (interf.Game.Online is { } match) match.Queue(20, (uint)priority);
                        else player.AttackPriority = priority;
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                        SendClientSettingChange(priority switch
                        {
                            AttackOrder.Strongest => UserActionGameSetting.SendStrongest,
                            AttackOrder.Middle => UserActionGameSetting.SendMiddle,
                            _ => UserActionGameSetting.SendWeakest
                        });
                    }
                    break;
                case Action.CycleKnights:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        if (interf.Game.Online is { } cycle) cycle.Queue(21, 0);
                        else player.CycleKnights();
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                        SendClientUserAction(() => UserActionData.CreateCycleKnightsUserAction(Network.Global.SpontaneousMessage, interf.Game));
                    }
                    break;
                case Action.DecreaseCastleKnights:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        if (interf.Game.Online is { } decrease) decrease.Queue(19, 0);
                        else if (player.DecreaseCastleKnightsWanted())
                            SendClientSettingChange(UserActionGameSetting.CastleKnightsWanted, (byte)player.CastleKnightsWanted);
                    }
                    break;
                case Action.IncreaseCastleKnights:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        if (interf.Game.Online is { } increase) increase.Queue(19, 1);
                        else if (player.IncreaseCastleKnightsWanted())
                            SendClientSettingChange(UserActionGameSetting.CastleKnightsWanted, (byte)player.CastleKnightsWanted);
                    }
                    break;
                case >= Action.KnightLevelClosestMinDec and <= Action.KnightLevelFarthestMaxInc:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        int offset = action - Action.KnightLevelClosestMinDec;
                        byte level = Building.GarrisonLevels[^(offset / 4 + 1)];
                        bool adjustMax = offset % 4 >= 2;
                        int delta = offset % 2 == 0 ? -1 : 1;
                        if (player.ChangeKnightOccupation(level, adjustMax, delta))
                            SendClientSettingChange(UserActionGameSetting.KnightOccupation, player.GetKnightOccupationPacket());
                    }
                    break;
                case Action.ShowCastleResources:
                    SetBox(Type.CastleResources);
                    break;
                case Action.ShowCastleSerfs:
                    SetBox(Type.CastleSerfs);
                    break;
                case Action.ShowResourceDirections:
                    SetBox(Type.ResourceDirections);
                    break;
                case Action.ResourceModeIn:
                case Action.ResourceModeStop:
                case Action.ResourceModeOut:
                case Action.SerfModeIn:
                case Action.SerfModeStop:
                case Action.SerfModeOut:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        SetInventoryMode(action);
                    }
                    break;
                case Action.MinimapMode:
                    if (MiniMap.GetOwnershipMode() == MinimapGame.OwnershipMode.Last)
                        MiniMap.SetOwnershipMode(MinimapGame.OwnershipMode.None);
                    else
                        MiniMap.SetOwnershipMode(MiniMap.GetOwnershipMode() + 1);
                    break;
                case Action.MinimapRoads:
                    MiniMap.SetDrawRoads(!MiniMap.DrawRoads);
                    break;
                case Action.MinimapBuildings:
                    /* A special click opens the building filter (as the original). */
                    if (specialClick)
                    {
                        SetBox(Type.Bld1);
                        break;
                    }
                    if (MiniMap.GetAdvanced() >= 0)
                    {
                        MiniMap.SetAdvanced(-1);
                        MiniMap.SetDrawBuildings(true);
                    }
                    else
                    {
                        MiniMap.SetDrawBuildings(!MiniMap.DrawBuildings);
                    }
                    SetBox(Type.Map);
                    break;
                case Action.MinimapScale:
                    MiniMap.SetScale(MiniMap.GetScale() == 1 ? 2 : 1);
                    break;
                case Action.MinimapBld1:
                case Action.MinimapBld2:
                case Action.MinimapBld3:
                case Action.MinimapBld4:
                case Action.MinimapBld5:
                case Action.MinimapBld6:
                case Action.MinimapBld7:
                case Action.MinimapBld8:
                case Action.MinimapBld9:
                case Action.MinimapBld10:
                case Action.MinimapBld11:
                case Action.MinimapBld12:
                case Action.MinimapBld13:
                case Action.MinimapBld14:
                case Action.MinimapBld15:
                case Action.MinimapBld16:
                case Action.MinimapBld17:
                case Action.MinimapBld18:
                case Action.MinimapBld19:
                case Action.MinimapBld20:
                case Action.MinimapBld21:
                case Action.MinimapBld22:
                case Action.MinimapBld23:
                    MiniMap.SetAdvanced(action - Action.MinimapBld1 + 1);
                    MiniMap.SetDrawBuildings(true);
                    SetBox(Type.Map);
                    break;
                case Action.MinimapBldFlag:
                    MiniMap.SetAdvanced(0);
                    SetBox(Type.Map);
                    break;
                case Action.MinimapBldNext:
                    SetBox(Box + 1);
                    if (Box > Type.Bld4)
                        SetBox(Type.Bld1);
                    break;
                case Action.MinimapBldExit:
                    SetBox(Type.Map);
                    break;
                case Action.SendGeologist:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        var position = interf.MapCursorPosition;
                        var flag = interf.Game.GetFlagAtPosition(position);

                        if (!interf.Game.SendGeologist(flag))
                        {
                            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                        }
                        else
                        {
                            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                            SendClientUserAction(() => UserActionData.CreateSendGeologistUserAction(Network.Global.SpontaneousMessage, interf.Game, position));
                            interf.ClosePopup();
                        }
                    }
                    break;
                case Action.MergePaths:
                    if (spectator)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        var position = interf.MapCursorPosition;
                        var flag = interf.Game.GetFlagAtPosition(position);

                        if (flag == null || flag.Player != player.Index || !(interf.Game.Online?.Queue(10, flag.Position, flag.Index) ?? flag.MergeNearbyPaths()))
                        {
                            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                        }
                        else
                        {
                            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                            SendClientUserAction(() => UserActionData.CreateMergePathsUserAction(Network.Global.SpontaneousMessage, interf.Game, position));
                            interf.ClosePopup();
                        }
                    }
                    break;
                case Action.StartAttack:
                    if (!spectator && player.TotalKnightsAttacking > 0)
                    {
                        if (player.AttackingBuildingCount > 0)
                        {
                            int requested = player.TotalKnightsAttacking;
                            if (interf.Game.GetBuilding((uint)player.BuildingToAttack) is not { } target) break;
                            uint[] escorts = interf.Game.RulesV56 && escortChoices.Count > 0
                                ? player.EscortPlan(escortChoices).Where(c => c.Selected).Select(c => c.Id).ToArray()
                                : null;
                            if (interf.Game.Online is { } match)
                            {
                                if (escorts == null) match.Queue(11, target.Position, target.Index, (uint)requested);
                                else match.Queue([11, target.Position, target.Index, (uint)requested, (uint)escorts.Length, ..escorts]);
                                PlaySound(interf.RenderView.UseExternalPanel ? Wimpeltal.Audio.Audio.TypeSfx.CrossedBlades : Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                                interf.ClosePopup();
                                break;
                            }
                            player.StartAttack(escorts);
                            int dispatched = requested - player.TotalKnightsAttacking;
                            if (dispatched <= 0)
                            {
                                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                                break;
                            }
                            PlaySound(interf.RenderView.UseExternalPanel
                                ? Wimpeltal.Audio.Audio.TypeSfx.CrossedBlades : Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                            SendClientUserAction(() => UserActionData.CreateAttackUserAction(Network.Global.SpontaneousMessage, interf.Game, target.Position, dispatched));
                            // TODO: I guess we need a full player sync including knights for each attack
                        }

                        interf.ClosePopup();
                    }
                    else
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    break;
                case Action.AttackingSelectAll1:
                    player.TotalKnightsAttacking = player.MaxAttackingKnightsByDistance[0];
                    break;
                case Action.AttackingSelectAll2:
                    player.TotalKnightsAttacking = player.MaxAttackingKnightsByDistance[0] +
                                              player.MaxAttackingKnightsByDistance[1];
                    break;
                case Action.AttackingSelectAll3:
                    player.TotalKnightsAttacking = player.MaxAttackingKnightsByDistance[0] +
                                              player.MaxAttackingKnightsByDistance[1] +
                                              player.MaxAttackingKnightsByDistance[2];
                    break;
                case Action.AttackingSelectAll4:
                    player.TotalKnightsAttacking = player.MaxAttackingKnightsByDistance[0] +
                                              player.MaxAttackingKnightsByDistance[1] +
                                              player.MaxAttackingKnightsByDistance[2] +
                                              player.MaxAttackingKnightsByDistance[3];
                    break;
                case Action.AttackingKnightsDec:
                    player.TotalKnightsAttacking = Math.Max(player.TotalKnightsAttacking - 1, 0);
                    break;
                case Action.AttackingKnightsInc:
                    player.TotalKnightsAttacking = Math.Min(player.TotalKnightsAttacking + 1, Math.Min(player.MaxAttackingKnights, 100));
                    break;
                case Action.OptionsLanguagePrevious:
                case Action.OptionsLanguageNext:
                    string language = action == Action.OptionsLanguagePrevious
                        ? LanguageSettings.Previous(UserConfig.Game.Language)
                        : LanguageSettings.Next(UserConfig.Game.Language);
                    if (!UserConfig.SaveLanguage(language, FileSystem.Paths.UserConfigPath))
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    SetRedraw();
                    break;
                case Action.OptionsFullscreen:
                    interf.RenderView.Fullscreen = !interf.RenderView.Fullscreen;
                    UserConfig.Video.Fullscreen = interf.RenderView.Fullscreen;
                    SetRedraw();
                    break;
                case Action.OptionsMusic:
                    {
                        var music = Audio?.GetMusicPlayer();

                        if (music != null)
                        {
                            music.Enabled = !music.Enabled;
                            UserConfig.Audio.Music = music.Enabled;
                            SetRedraw();
                        }
                        else
                        {
                            UserConfig.Audio.Music = false;
                        }
                    }
                    break;
                case Action.OptionsSfx:
                    {
                        var sfx = Audio?.GetSoundPlayer();

                        if (sfx != null)
                        {
                            sfx.Enabled = !sfx.Enabled;
                            UserConfig.Audio.Sound = sfx.Enabled;
                            SetRedraw();
                        }
                        else
                        {
                            UserConfig.Audio.Sound = false;
                        }
                    }
                    break;
                case Action.OptionsVolumeMinus:
                    {
                        var volumeControl = Audio?.GetVolumeController();

                        if (volumeControl != null)
                        {
                            volumeControl.VolumeDown();
                            UserConfig.Audio.Volume = volumeControl.Volume;
                            SetRedraw();
                        }
                        else
                        {
                            UserConfig.Audio.Volume = 0.0f;
                        }
                    }
                    break;
                case Action.OptionsVolumePlus:
                    {
                        var volumeControl = Audio?.GetVolumeController();

                        if (volumeControl != null)
                        {
                            volumeControl.VolumeUp();
                            UserConfig.Audio.Volume = volumeControl.Volume;
                            SetRedraw();
                        }
                        else
                        {
                            UserConfig.Audio.Volume = 0.0f;
                        }
                    }
                    break;
                case Action.OptionsMessageCount:
                    if (interf.GetOption(Option.MessagesAll))
                    {
                        interf.ResetOption(Option.MessagesAll);
                        interf.SetOption(Option.MessagesMost);
                    }
                    else if (interf.GetOption(Option.MessagesMost))
                    {
                        interf.ResetOption(Option.MessagesMost);
                        interf.SetOption(Option.MessagesFew);
                    }
                    else if (interf.GetOption(Option.MessagesFew))
                    {
                        interf.ResetOption(Option.MessagesFew);
                    }
                    else
                    {
                        interf.SetOption(Option.MessagesAll);
                        interf.SetOption(Option.MessagesMost);
                        interf.SetOption(Option.MessagesFew);
                    }
                    UserConfig.Game.Options = interf.Options;
                    SetRedraw();
                    break;
                case Action.OptionsPathwayScrolling:
                    interf.SwitchOption(Option.PathwayScrolling);
                    UserConfig.Game.Options = interf.Options;
                    break;
                case Action.OptionsFastMapclick:
                    interf.SwitchOption(Option.FastMapClick);
                    UserConfig.Game.Options = interf.Options;
                    break;
                case Action.OptionsFastBuilding:
                    interf.SwitchOption(Option.FastBuilding);
                    UserConfig.Game.Options = interf.Options;
                    break;
                case Action.OptionsInvertScrolling:
                    interf.SwitchOption(Option.InvertScrolling);
                    UserConfig.Game.Options = interf.Options;
                    break;
                case Action.OptionsHideCursorWhileScrolling:
                    interf.SwitchOption(Option.HideCursorWhileScrolling);
                    UserConfig.Game.Options = interf.Options;
                    break;
                case Action.OptionsResetCursorAfterScrolling:
                    interf.SwitchOption(Option.ResetCursorAfterScrolling);
                    UserConfig.Game.Options = interf.Options;
                    break;
                case Action.QuitCancel:
                    if (Box == Type.QuitConfirm || Box == Type.NoSaveQuitConfirm || Box == Type.DiskMsg)
                        SetBox(Type.SettlerMenu);
                    // TODO
                    break;
                case Action.QuitConfirm:
                case Action.NoSaveQuitConfirm:
                    interf.ReturnToMainMenu();
                    break;
                case Action.SaveAndQuit:
                    {
                        GameManager.Instance.SaveCurrentGame();

                        SetBox(Type.DiskMsg);
                    }
                    break;
                case Action.Save:
                    SaveCurrentGame();
                    break;
                case Action.ShowSave:
                    SetBox(Type.LoadSave);
                    break;
                case Action.Demolish:
                    // A capture, fire or replacement may occur while the question is open.
                    if (Box == Type.Demolish && wagonSite != null) CancelWagonSite();
                    else if (Box == Type.Demolish && CanDemolishTarget())
                        interf.DemolishObject(viaFlag);
                    interf.ClosePopup();
                    break;
                case Action.JumpToPlayer1:
                case Action.JumpToPlayer2:
                case Action.JumpToPlayer3:
                case Action.JumpToPlayer4:
                case Action.JumpToPlayer5:
                    {
                        var castlePos = interf.Game.GetPlayer((uint)(action - Action.JumpToPlayer1)).CastlePosition;

                        if (castlePos != Global.INVALID_MAPPOS)
                            interf.Viewport.MoveToMapPosition(castlePos, true);

                        SetBox(Type.PlayerStatistics);
                    }
                    break;
                default:
                    Log.Warn.Write(ErrorSystemType.UI, "unhandled action " + action.ToString());
                    break;
            }
        }

        void HandleBuildingClick(object tag, int x, int y)
        {
            if (interf.AccessRights != Viewer.Access.Player)
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                return;
            }

            if (Box == Type.Residence)
                return;

            if (tag is Building.Type)
            {
                HandleAction(Action.BuildBuilding, x, y, tag);
            }
            else if (tag is Map.Object && (Map.Object)tag == Map.Object.Flag)
            {
                HandleAction(Action.BuildFlag, x, y);
            }
        }

        protected override void InternalHide()
        {
            base.InternalHide();

            for (int i = 0; i < Game.MAX_PLAYER_COUNT; ++i)
            {
                playerFaceBackgrounds[i].Visible = false;
            }
        }

        internal string ExternalMenu => interf.RenderView.UseExternalPopupMenus && Displayed
            ? Box switch { Type.BasicBld or Type.BasicBldFlip or Type.Adv1Bld or Type.Adv2Bld or Type.ArenaBuild or Type.MineBuilding => "construction",
                Type.SettlerStats => "people",
                Type.CastleResources => "local-stocks",
                Type.Demolish => "demolish", Type.GameEnd => "result",
                Type.Options or Type.GameInitOptions => "options",
                Type.LoadSave => "save",
                Type.Carrier or Type.Residence or Type.TrainingArena or Type.BuildingStock
                    or Type.OrderedBld or Type.MineOutput => "workplace",
                Type.StartAttack => "attack",
                Type.TransportInfo => "flag", Type.ResourceDirections => "directions",
                Type.PlayerStatistics => "report",
                Type.QuitConfirm or Type.NoSaveQuitConfirm => "quit",
                Type.Map => "map", Type.GameMenu => "game", Type.SettlerMenu or Type.StatMenu => "statistics",
                Type.FoodDistribution => "rations",
                Type.KnightSettings => "knights", Type.Defenders => "defenders",
                Type.TransportPriorities => "transport", _ => "" }
            : "";

        Action? DistributionReset => Box switch
        {
            Type.FoodDistribution => Action.DefaultFoodDistribution,
            Type.TransportPriorities => Action.DefaultTransportPriorities,
            _ => null
        };

        // Reading priorities must never fire SlideBar.FillChanged. Some defaults lie
        // between two native slider ticks (for example 5% for the boatbuilder).
        internal int[] DistributionValues(string menu)
        {
            if (menu == "archers") return ArcherData();
            if (menu == "stores") return StoreData();
            // The islands that exchange their knights on their own: place of the store, its kind, the zones under way, in view.
            if (menu == "swap-isles")
            {
                if (!Enabled || ExternalMenu != "knights" || interf.Player.SwapStores() is not { Count: > 1 } stores) return [];
                var land = interf.Game.Map;
                int seen = land.RenderMap == null ? -1 : land.IsleAt(land.RenderMap.GetCenteredPosition());
                return [.. stores.SelectMany(s => new[] { (int)s.Position, (int)s.BuildingType,
                    interf.Player.SwapsAt(s.Position).Select((left, zone) => left > 0 ? 1 << zone : 0).Sum(), land.IsleAt(s.Position) == seen ? 1 : 0 })];
            }
            if (!Enabled || menu != ExternalMenu && !(menu == "garrison" && ExternalMenu == "knights"))
                return [];

            var player = interf.Player;
            if (menu == "result") return [interf.Game.WinningPlayer, (int)player.Index,
                interf.Game.GameTypeValue == (int)Game.GameType.Tutorial ? 1 : 0,
                interf.Game.GameTypeValue == (int)Game.GameType.Mission && interf.Game.WinningPlayer == 0 && player.Index == 0
                    ? interf.Game.MissionLevel + 1 : 0,
                // 1: defeat without a winner yet; "CloseBox" keeps watching (B1/E1).
                ShowsDefeat ? 1 : 0];
            if (menu == "workplace") return WorkplaceData();
            if (menu is "attack" or "flag" or "directions" or "local-stocks") return SiteData();
            if (Box is Type.Options or Type.GameInitOptions)
            {
                int Flag(Option option) => interf.GetOption(option) ? 1 : 0;
                return [Audio?.GetMusicPlayer()?.Enabled == true ? 1 : 0,
                    Audio?.GetSoundPlayer()?.Enabled == true ? 1 : 0,
                    (int)Math.Round((Audio?.GetSoundPlayer()?.GetVolumeController()?.Volume ?? 0f) * 100),
                    interf.GetOption(Option.MessagesAll) ? 3 : interf.GetOption(Option.MessagesMost) ? 2 :
                        interf.GetOption(Option.MessagesFew) ? 1 : 0,
                    Flag(Option.FastBuilding), Flag(Option.FastMapClick), Flag(Option.PathwayScrolling),
                    Flag(Option.InvertScrolling),
                    (int)Math.Round((Audio?.GetMusicPlayer()?.GetVolumeController()?.Volume ?? 0f) * 100)];
            }
            if (Box == Type.Defenders)
            {
                var post = player.Game.GetBuilding(player.SelectedObjectIndex);
                if (post == null || post.IsBurning || post.Player != player.Index ||
                    post.BuildingType is not (Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress))
                {
                    interf.ClosePopup();
                    return [];
                }
                int kind = post.BuildingType == Building.Type.Hut ? 0 : post.BuildingType == Building.Type.Tower ? 1 : 2;
                var result = new System.Collections.Generic.List<int> { kind, (int)post.GetResourceCountInStock(1),
                    (int)post.ArenaReservedKnights, ShowsPatrolButton(post) ? 1 : 0,
                    post.MilitaryBeerCount, (int)post.MilitaryBeerSeconds, post.MilitaryGoldCapacity,
                    Building.NormalGarrisonSizes(4)[kind] };
                uint next = post.FirstKnight;
                for (int i = 0; next != 0 && i < 12; i++)
                {
                    var knight = player.Game.GetSerf(next);
                    if (knight == null || knight.SerfType is < Serf.Type.Knight0 or > Serf.Type.Knight4) break;
                    result.Add(KnightPortrait(knight));
                    next = knight.NextKnight;
                }
                AppendTrainees(post, result);
                return result.ToArray();
            }
            if (menu == "knights")
            {
                var game = interf.Game;
                int[] reserve = [];
                if (game.RulesV53 && game.BowRules)
                {
                    var stock = game.StandingCastle(player)?.Inventory;
                    reserve = [game.Online?.DisplayedBowReserveTarget(player) ?? player.BowReserveTarget,
                        player.BowReserveLimit, player.BowReserveCount, player.BowReserveTraining ? 1 : 0,
                        (int)(stock?.GetCountOf(Resource.Type.Bow) ?? 0),
                        (int)(stock?.GetCountOf(Resource.Type.ArrowBundle) ?? 0),
                        player.Color.Red, player.Color.Green, player.Color.Blue,
                        player.GetCompletedBuildingCount(Building.Type.Bowyer) > 0 ? 1 : 0];
                }
                return [(int)player.TotalKnightCount, (int)player.AttackPriority + (interf.Game.MiddleAttackRules ? 0 : 4),
                    !interf.Game.Unlocked(Game.Lessons.SwapKnights) ? -1 : interf.Game.RulesV39 ? player.BowSwapStatus() | player.Swaps.ToArray().Select((left, zone) => left > 0 ? 1 << zone : 0).Sum() :
                        player.CyclingKnights ? 7 : 0, (int)(100 * player.KnightMorale / 0x1000), (int)player.GoldDeposited,
                    interf.Game.GetPlayerBuildings(player).Sum(post => post.MilitaryBeerCount),
                    interf.Game.GetPlayerBuildings(player).Sum(post => post.EffectiveMilitaryGold),
                    interf.Game.GetPlayerBuildings(player).Sum(post => post.MilitaryGoldCapacity),
                    interf.Game.Inventories.Where(s => s.Player == player.Index).Sum(s => (int)s.GetCountOf(Resource.Type.Sword)),
                    interf.Game.Inventories.Where(s => s.Player == player.Index).Sum(s => (int)s.GetCountOf(Resource.Type.Shield)),
                    (int)player.KnightEquipmentSets(), interf.Game.RulesV39 && interf.Game.Unlocked(Game.Lessons.Recruiting) ? (int)player.Recruiting : -1,
                    .. Enumerable.Range(0, 5).Select(rank => (int)player.GetSerfCount((Serf.Type)((int)Serf.Type.Knight0 + rank))),
                    .. reserve];
            }
            if (menu == "garrison")
            {
                // Per zone: normal target, attack reserve, then the three building counts for each.
                return Building.GarrisonLevels.ToArray().SelectMany(level =>
                {
                    int setting = (int)player.GetKnightOccupation(level);
                    int target = Math.Min(4, setting >> 4);
                    int reserve = Math.Min(target, setting & 15);
                    return new[] { target, reserve }.Concat(Building.NormalGarrisonSizes(target))
                        .Concat(Player.AttackReserveSizes(reserve));
                }).Concat(interf.Game.BowRules && interf.Game.AutoBowRulesV20 ?
                    Building.GarrisonLevels.ToArray().Select((level, zone) =>
                        Building.StaffArchers(zone, (int)player.GetKnightOccupation(level) >> 4) ? 1 : 0) : []).ToArray();
            }
            if (DistributionReset == null)
                return [];
            if (Box == Type.TransportPriorities)
                return Enumerable.Range(0, player.TransportGoodsLimit).Select(i =>
                    (int)player.GetFlagPriority((Resource.Type)i)).ToArray();

            uint[] values = Box switch
            {
                Type.FoodDistribution when interf.Game.SupplyRules => [player.FoodStonemine, player.FoodCoalmine,
                    player.FoodIronmine, player.FoodGoldmine, player.BeerTavern, player.BeerMilitary],
                Type.FoodDistribution => [player.FoodStonemine, player.FoodCoalmine, player.FoodIronmine, player.FoodGoldmine],
                _ => []
            };
            return values.Select(v => (int)((v + PriorityPercent / 2) / PriorityPercent)).ToArray();
        }

        const uint PriorityPercent = SlideBarFactor / 2;

        bool SetTrainingRanks(int index, int ranks)
        {
            var arena = TryToOpenBuildingPopup();
            return arena != null && arena.Index == index && arena.Player == interf.Player.Index &&
                interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player) &&
                (interf.Game.Online?.Queue(16, arena.Index, arena.Position, (uint)ranks) ?? arena.SetArenaRanks(ranks));
        }

        internal bool SetDistributionValue(string menu, int index, int value)
        {
            if (menu == "archers") return ArcherOrder(index, value);
            if (menu == "stores") return BlockGood(index, value);
            if (menu == "swap-isles")
            {
                // index: the zone, 3 shows the island. value: the place of its store.
                if (!Enabled || ExternalMenu != "knights" || value < 0 || value >= interf.Game.Map.TileCount) return false;
                if (index == 3) { interf.GotoMapPosition((uint)value); return true; }
                return index is >= 0 and < 3 && interf.Game.Unlocked(Game.Lessons.SwapKnights) && interf.Game.TakesOrders(interf.Player) &&
                    (interf.Game.Online?.Queue(36, (uint)index, (uint)value) ?? interf.Player.SwapKnights((uint)index, (uint)value));
            }
            if (menu == "archer-priority")
                return value is 0 or 1 && ArcherPost() is { } post && MayPrioritize(post) &&
                    post.Index == index && interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player) &&
                    (interf.Game.Online?.Queue(15, post.Index, post.Position, (uint)value) ?? post.SetConstructionPriority(value == 1));
            if (Enabled && menu == "workplace" && menu == ExternalMenu && wagonSite != null)
                return PrioritizeWagonSite(index, value);
            if (Enabled && menu == "workplace" && menu == ExternalMenu && Box == Type.OrderedBld)
                return value is 0 or 1 && CanPrioritize(demolitionTarget) && demolitionTarget.Index == index &&
                    (interf.Game.Online?.Queue(15, demolitionTarget.Index, demolitionTarget.Position, (uint)value) ?? demolitionTarget.SetConstructionPriority(value == 1));
            if (Enabled && menu == "workplace" && menu == ExternalMenu && Box == Type.TrainingArena)
                return SetTrainingRanks(index, value);
            if (Enabled && menu == "workplace" && menu == ExternalMenu && Box == Type.MineOutput)
                return value is 0 or 1 && TryToOpenBuildingPopup() is { } mine && mine.Index == index &&
                    mine.Player == interf.Player.Index && interf.Game.RulesV33 && interf.AccessRights == Viewer.Access.Player &&
                    interf.Game.TakesOrders(interf.Player) && (interf.Game.Online?.Queue(32, mine.Index, mine.Position, (uint)value)
                        ?? mine.SetMinePaused(value == 1));
            if (Enabled && menu == "workplace" && menu == ExternalMenu && Box == Type.BuildingStock)
            {
                var building = TryToOpenBuildingPopup();
                return value is 0 or 1 && building != null && building.Index == index &&
                    building.Player == interf.Player.Index && interf.AccessRights == Viewer.Access.Player &&
                    interf.Game.TakesOrders(interf.Player) && (interf.Game.Online?.Queue(17, building.Index, building.Position, (uint)value) ?? building.SetWoodFuel(value == 1));
            }
            if (Enabled && menu == ExternalMenu && menu is ("attack" or "flag" or "directions"))
                return SetSiteValue(index, value);
            if (Enabled && menu == "options" && menu == ExternalMenu)
            {
                if (index is 2 or 8 && value is >= 0 and <= 100)
                {
                    var channel = index == 2 ? Audio?.GetSoundPlayer() : Audio?.GetMusicPlayer();
                    if (channel?.GetVolumeController() is not { } audio)
                        return false;
                    audio.SetVolume(value / 100f);
                    return true;
                }
                if (index == 3 && value is >= 0 and <= 3)
                {
                    interf.ResetOption(Option.MessagesAll);
                    interf.ResetOption(Option.MessagesMost);
                    interf.ResetOption(Option.MessagesFew);
                    if (value > 0) interf.SetOption(Option.MessagesFew);
                    if (value > 1) interf.SetOption(Option.MessagesMost);
                    if (value > 2) interf.SetOption(Option.MessagesAll);
                    UserConfig.Game.Options = interf.Options;
                    return true;
                }
                return false;
            }
            if (!Enabled || interf.AccessRights != Viewer.Access.Player || menu != ExternalMenu || index < 0)
                return false;

            int zones = Building.GarrisonLevels.Length;
            if (Box == Type.KnightSettings && index == 2 * zones + 2)
            {
                var game = interf.Game;
                var owner = interf.Player;
                if (!game.RulesV53 || !game.BowRules || !owner.HasCastle || !game.TakesOrders(owner) ||
                    value < 0 || value > owner.BowReserveLimit) return false;
                if (game.Online is { } network) return network.Queue(38, (uint)value);
                owner.SetBowReserveTarget(value);
                return true;
            }
            if (Box == Type.KnightSettings && index == 2 * zones)
                return value is >= 0 and <= 4 && interf.Game.Unlocked(Game.Lessons.Recruiting) && interf.Game.TakesOrders(interf.Player) &&
                    (interf.Game.Online?.Queue(35, (uint)value) ?? interf.Player.RecruitOrder((uint)value));
            if (Box == Type.KnightSettings && index == 2 * zones + 1 && value == 3)
                return interf.Game.TakesOrders(interf.Player) && interf.Player.BowSwapStatus() == 8 &&
                    (interf.Game.Online?.Queue(36, 3) ?? interf.Player.SwapArchers());
            if (Box == Type.KnightSettings && index == 2 * zones + 1)
                return value >= 0 && value < zones && interf.Game.Unlocked(Game.Lessons.SwapKnights) && interf.Game.TakesOrders(interf.Player) &&
                    (interf.Game.Online is { } match ? interf.Game.RulesV39 ? match.Queue(36, (uint)value) : match.Queue(21, 0)
                        : interf.Player.SwapKnights((uint)value));
            if (Box == Type.KnightSettings)
            {
                if (index >= 2 * Building.GarrisonLevels.Length || value is < 0 or > 4)
                    return false;
                int zone = Building.GarrisonLevels[index / 2];
                bool target = index % 2 == 0;
                var player = interf.Player;
                int current = (int)(player.GetKnightOccupation(zone) >> (target ? 4 : 0)) & 15;
                if (interf.Game.Online is { } online) return online.Queue(18, (uint)index, (uint)value);
                if (player.ChangeKnightOccupation(zone, target, value - current))
                    SendClientSettingChange(UserActionGameSetting.KnightOccupation, player.GetKnightOccupationPacket());
                return true;
            }

            if (Box == Type.TransportPriorities)
            {
                var good = (Resource.Type)index;
                if (!interf.Player.CanPrioritizeGood((uint)index))
                    return false;

                var player = interf.Player;
                var order = player.TransportOrder();
                if (value < 1 || value > order.Length)
                    return false;

                // Resolve the target rank against the order at the relay tick.
                // Several drags may be outstanding on the same displayed list.
                if (interf.Game.Online is { } transport)
                    return transport.Queue(22, (uint)index, (uint)value);
                int steps = Array.IndexOf(order, good) + 1 - value;
                if (steps == 0)
                    return true;

                SelectPriorityItem(good);
                if (value == 1 || value == order.Length)
                    MoveTransportItem(steps > 0, true);
                else
                {
                    for (int i = 0; i < Math.Abs(steps); i++)
                        MoveTransportItem(steps > 0, false);
                }
                return true;
            }

            int count = Box switch
            {
                Type.FoodDistribution => interf.Game.SupplyRules ? 6 : 4,
                _ => 0
            };
            if (index >= count || value is < 0 or > 100)
                return false;

            if (interf.Game.Online is { } food) return food.Queue(23, (uint)index, (uint)value * PriorityPercent);
            ApplyPriority(index, (uint)value * PriorityPercent);
            return true;
        }

        internal bool ChooseExternalMenuAction(string option)
        {
            if (option == "StoneFlag") return Enabled && Box == Type.TransportInfo && ConvertFlag();
            if (option == "RequestDemolition" && Enabled && Box == Type.OrderedBld && wagonSite != null)
            {
                SetBox(Type.Demolish);
                return true;
            }
            if (option == "RequestDemolition" && Enabled && Box == Type.TransportInfo &&
                interf.SelectedFlagBuilding != null && interf.Game.GetFlagAtPosition(interf.MapCursorPosition)?.Index == interf.Player.SelectedObjectIndex)
            {
                SetBox(Type.Demolish);
                return true;
            }
            if (option == "RequestDemolition" && Enabled &&
                ExternalMenu is "workplace" or "defenders" or "local-stocks" && CanDemolishTarget())
            {
                SetBox(Type.Demolish);
                return true;
            }
            if (Enabled && ExternalMenu == "options" && option?.StartsWith("Language:", StringComparison.Ordinal) == true)
            {
                string preference = option.Substring(9);
                if (!LanguageSettings.IsSupported(preference)) return false;
                UserConfig.Game.Language = preference;
                return true;
            }
            if (Enabled && ExternalMenu == "construction" && option?.StartsWith("Build:", StringComparison.Ordinal) == true)
                return TryChooseConstruction(option.Substring(6));
            if (interf.Game?.Online != null && option == "ShowSave") return false;
            if (Enabled && option == "BackToGame" && Box is Type.Options or Type.LoadSave or Type.QuitConfirm or Type.NoSaveQuitConfirm)
            {
                SetBox(Type.GameMenu);
                return true;
            }
            if (!Enabled || !Enum.TryParse<Action>(option, out var action))
                return false;

            if (ExternalMenu == "workplace") return WorkplaceAction(action);
            if (ExternalMenu is "attack" or "flag" or "directions") return SiteAction(action);
            if (Box == Type.GameInitOptions && action == Action.ShowSettlerMenu) return false;
            bool allowed = ExternalMenu switch
            {
                "construction" or "map" => action == Action.CloseBox,
                "demolish" => action == Action.CloseBox || action == Action.Demolish && interf.AccessRights == Viewer.Access.Player,
                "result" => action == Action.QuitConfirm || action == Action.CloseBox && ShowsDefeat,
                "save" => action is Action.CloseBox or Action.ShowSettlerMenu,
                "options" => action is Action.OptionsMusic or Action.OptionsSfx or Action.OptionsFastBuilding
                    or Action.OptionsFastMapclick or Action.OptionsPathwayScrolling or Action.OptionsInvertScrolling
                    or Action.ShowSettlerMenu or Action.CloseBox,
                "defenders" => action is Action.SendPatrol or Action.CloseBox,
                "knights" => action is Action.CloseBox or Action.SetCombatModeWeak
                    or Action.SetCombatModeStrong or Action.SetCombatModeMiddle or Action.CycleKnights,
                "quit" => action is Action.CloseBox or Action.QuitConfirm,
                "game" => action is Action.ShowOptions or Action.ShowQuit or Action.ShowSave or Action.CloseBox,
                "rations" or "transport" =>
                    action is Action.ShowSettlerMenu or Action.CloseBox || action == DistributionReset,
                "local-stocks" => action is Action.ShowResourceDirections or Action.CloseBox ||
                    action is (Action.DecreaseCastleKnights or Action.IncreaseCastleKnights) &&
                    interf.AccessRights == Viewer.Access.Player &&
                    interf.Game.GetBuilding(interf.Player.SelectedObjectIndex)?.BuildingType == Building.Type.Castle,
                "people" or "report" => action is Action.ShowStatMenu or Action.CloseBox,
                "statistics" => action is Action.ShowFoodDistribution or Action.ShowTransportPriorities
                    or Action.ShowSettlerStats or Action.ShowPlayerStatistics
                    or Action.ShowSettlerMenu or Action.CloseBox,
                _ => false
            };
            if (allowed && action != Action.CloseBox && ExternalMenu == "local-stocks"
                && SelectedInventory() == null)
                return false;
            if (allowed)
                HandleAction(action, 0, 0);
            return allowed;
        }

        protected override void InternalDraw()
        {
            // first hide all building sprites
            ShowBuildings(0);

            // hide all icons, buttons, slidebars and texts
            ClearIcons();
            ClearButtons();
            ClearSlideBars();
            ClearTexts();

            if (ExternalMenu.Length != 0)
            {
                HideChrome();
                return;
            }

            // TODO

            // Dispatch to one of the popup box functions above. 
            switch (Box)
            {
                case Type.Map:
                    DrawMapBox();
                    break;
                case Type.MineBuilding:
                    DrawMineBuildingBox();
                    break;
                case Type.BasicBld:
                    DrawBasicBuildingBox(false);
                    break;
                case Type.BasicBldFlip:
                    DrawBasicBuildingBox(true);
                    break;
                case Type.Adv1Bld:
                    DrawAdv1BuildingBox();
                    break;
                case Type.Adv2Bld:
                    DrawAdv2BuildingBox();
                    break;
                case Type.ArenaBuild:
                    DrawArenaBuildBox();
                    break;
                case Type.MissionProgress:
                    DrawMissionProgress();
                    break;
                case Type.StatMenu:
                    DrawStatMenuBox();
                    break;
                case Type.BuildingStats1:
                    DrawBuildingStats1Box();
                    break;
                case Type.BuildingStats2:
                    DrawBuildingStats2Box();
                    break;
                case Type.BuildingStats3:
                    DrawBuildingStats3Box();
                    break;
                case Type.BuildingStats4:
                    DrawBuildingStats4Box();
                    break;
                case Type.BuildingStatsResidences:
                    DrawBuildingStatsResidencesBox();
                    break;
                case Type.BuildingStatsHospitality:
                    DrawBuildingStatsHospitalityBox();
                    break;
                case Type.PlayerStatistics:
                    DrawPlayerStatisticsBox();
                    break;
                case Type.ResourceStatistics:
                    DrawResourceStatisticsBox();
                    break;
                case Type.FoodProductionCycle:
                    DrawFoodProductionCycleBox();
                    break;
                case Type.MaterialProductionCycle:
                    DrawMaterialProductionCycleBox();
                    break;
                case Type.SettlerStats:
                    DrawSerfCountBox();
                    break;
                case Type.StartAttack:
                    DrawStartAttackBox();
                    break;
                case Type.GroundAnalysis:
                    DrawGroundAnalysisBox();
                    break;
                case Type.SettlerMenu:
                    DrawSettlerMenuBox();
                    break;
                case Type.FoodDistribution:
                    DrawFoodDistributionBox();
                    break;
                case Type.KnightLevel:
                    DrawKnightLevelBox();
                    break;
                case Type.TransportPriorities:
                case Type.InventoryPriorities:
                    DrawTransportPrioritiesBox();
                    break;
                case Type.QuitConfirm:
                    DrawQuitConfirmBox();
                    break;
                case Type.NoSaveQuitConfirm:
                    DrawQuitConfirmBox();
                    DrawNoSaveQuitConfirmBox();
                    break;
                case Type.Options:
                    DrawOptionsBox(Action.ShowSettlerMenu);
                    break;
                case Type.ExtendedOptions:
                    DrawExtendedOptionsBox(Action.ShowSettlerMenu);
                    break;
                case Type.ScrollOptions:
                    DrawScrollOptionsBox(Action.ShowSettlerMenu);
                    break;
                case Type.GameInitOptions:
                    DrawOptionsBox(Action.CloseBox);
                    break;
                case Type.ExtendedGameInitOptions:
                    DrawExtendedOptionsBox(Action.CloseBox);
                    break;
                case Type.GameInitScrollOptions:
                    DrawScrollOptionsBox(Action.CloseBox);
                    break;
                case Type.CastleResources:
                    DrawCastleResourcesBox();
                    break;
                case Type.MineOutput:
                    DrawMineOutputBox();
                    break;
                case Type.OrderedBld:
                    DrawOrderedBuildingBox();
                    break;
                case Type.Defenders:
                    DrawDefendersBox();
                    break;
                case Type.TransportInfo:
                    DrawTransportInfoBox();
                    break;
                case Type.CastleSerfs:
                    DrawCastleSerfBox();
                    break;
                case Type.ResourceDirections:
                    DrawResourceDirectionBox();
                    break;
                case Type.KnightSettings:
                    DrawKnightSettingsBox();
                    break;
                case Type.Bld1:
                    DrawBld1Box();
                    break;
                case Type.Bld2:
                    DrawBld2Box();
                    break;
                case Type.Bld3:
                    DrawBld3Box();
                    break;
                case Type.Bld4:
                    DrawBld4Box();
                    break;
                case Type.Carrier:
                    DrawCarrierBox();
                    break;
                case Type.Residence:
                    DrawResidenceBox();
                    break;
                case Type.TrainingArena:
                    DrawTrainingArenaBox();
                    break;
                case Type.BuildingStock:
                    DrawBuildingStockBox();
                    break;
                case Type.PlayerFaces:
                    DrawPlayerFacesBox();
                    break;
                case Type.GameEnd:
                    DrawGameEndBox();
                    break;
                case Type.TutorialOrders:
                    DrawTutorialOrdersBox();
                    break;
                case Type.Demolish:
                    DrawDemolishBox();
                    break;
                case Type.LoadSave:
                    DrawSaveBox();
                    break;
                case Type.DiskMsg:
                    DrawDiskMessageBox();
                    break;
                default:
                    break;
            }

            base.InternalDraw();
        }

        protected override bool HandleDoubleClick(int x, int y, Event.Button button)
        {
            // This prevents the popup from closing when double clicking it.
            return true;
        }

        /* A special click (right button) is handled like a click with the
           special click flag set, where the original has a special action. */
        protected override bool HandleClickRight(int x, int y)
        {
            switch (Box)
            {
                case Type.Map:
                case Type.ResourceDirections:
                    specialClick = true;
                    HandleClickLeft(x, y, false);
                    specialClick = false;
                    return true;
                default:
                    return false;
            }
        }

        /* Handle a click on one of the building filter boxes (Bld1-4). */
        void HandleBldClick(int x, int y)
        {
            int contentX = x - TotalX - 8;
            int contentY = y - TotalY - 9;

            switch (Box)
            {
                case Type.Bld1:
                    HandleClickMap(contentX, contentY, Bld1ClickMap);
                    break;
                case Type.Bld2:
                    HandleClickMap(contentX, contentY, Bld2ClickMap);
                    break;
                case Type.Bld3:
                    HandleClickMap(contentX, contentY, Bld3ClickMap);
                    break;
                case Type.Bld4:
                    HandleClickMap(contentX, contentY, Bld4ClickMap);
                    break;
            }
        }

        bool HandleClickMap(int x, int y, int[] clickMap)
        {
            for (int i = 0; i < clickMap.Length; i += 5)
            {
                if (x >= clickMap[i + 1] && x < clickMap[i + 1] + clickMap[i + 3] &&
                    y >= clickMap[i + 2] && y < clickMap[i + 2] + clickMap[i + 4])
                {
                    HandleAction((Action)clickMap[i], x, y);
                    return true;
                }
            }

            return false;
        }

        /* The result box without a winner: the own castle fell while two or more
           rivals fight on (B1/E1). The game goes on; the player may watch or leave. */
        internal bool ShowsDefeat => Box == Type.GameEnd && interf.Game is { WinningPlayer: < 0 } game &&
            game.IsRealmEliminated(interf.Player);

        /* Every click advances to the next picture (Amiga wait_for_mouse_click).
           At the end the game resumes and asks whether to quit (@0x1d982). */
        void HandleGameEndClick(int x, int y)
        {
            gameEndStage += 1;

            if (gameEndStage == 2 && GetGameEndPicture() < 0)
            {
                gameEndStage += 1;
            }

            if (gameEndStage <= 2)
            {
                SetRedraw();
                return;
            }

            interf.CloseGameEndBox();
            interf.OpenPopup(Type.QuitConfirm);
        }

        void HandleTutorialOrdersClick(int x, int y)
        {
            interf.ClosePopup();
        }

        protected override bool HandleClickLeft(int x, int y, bool delayed)
        {
            if (delayed)
                return true;

            if (Box == Type.Bld1 || Box == Type.Bld2 || Box == Type.Bld3 || Box == Type.Bld4)
            {
                HandleBldClick(x, y);

                return true;
            }

            if (Box == Type.GameEnd)
            {
                HandleGameEndClick(x, y);

                return true;
            }

            if (Box == Type.Carrier && x - TotalX >= 33 && x - TotalX < 115 &&
                y - TotalY >= 103 && y - TotalY < 119 &&
                interf.Game.GetSerf(CarrierIndex)?.FindTrainingResidence() != null)
            {
                HandleAction(Action.PromoteCarrier, x, y);
                return true;
            }

            if (Box == Type.Defenders && x - TotalX is >= 27 and < 104 &&
                y - TotalY is >= 137 and < 153 && ShowsPatrolButton(interf.Game.GetBuilding(interf.Player.SelectedObjectIndex)))
            {
                HandleAction(Action.SendPatrol, x, y);
                return true;
            }

            if (Box == Type.TutorialOrders)
            {
                HandleTutorialOrdersClick(x, y);

                return true;
            }

            if (Box == Type.PlayerFaces)
            {
                SetBox(Type.PlayerStatistics);

                return true;
            }
            else if (Box == Type.FoodProductionCycle || Box == Type.MaterialProductionCycle)
            {
                SetBox(Type.StatMenu);

                return true;
            }
            else if (Box == Type.ExtendedOptions && clickableTextField != null)
            {
                if (x >= clickableTextField.TotalX && x < clickableTextField.TotalX + clickableTextField.Width &&
                    y >= clickableTextField.TotalY && y < clickableTextField.TotalY + clickableTextField.Height)
                {
                    HandleAction(Action.OptionsMessageCount, x, y);
                }

                return true;
            }
            else if (Box == Type.QuitConfirm || Box == Type.NoSaveQuitConfirm)
            {
                var action = GetQuitChoiceAction(Box == Type.NoSaveQuitConfirm, x - TotalX, y - TotalY);
                if (action == Action.QuitConfirm && GameManager.Instance.NeedSave() &&
                    interf.AccessRights == Viewer.Access.Player)
                {
                    SetBox(Type.NoSaveQuitConfirm);
                }
                else if (action.HasValue)
                {
                    HandleAction(action.Value, x, y);
                }
                return true;
            }

            base.HandleClickLeft(x, y, delayed);

            return true; // always return true to avoid passing click events through
        }

        void SetInventoryMode(Action action)
        {
            var building = interf.Game.GetBuilding(interf.Player.SelectedObjectIndex);
            var inventory = building.Inventory;
            if (interf.Game.Online is { } match)
            {
                var mode = action switch
                {
                    Action.ResourceModeIn or Action.SerfModeIn => Inventory.Mode.In,
                    Action.ResourceModeStop or Action.SerfModeStop => Inventory.Mode.Stop,
                    _ => Inventory.Mode.Out
                };
                bool people = action is Action.SerfModeIn or Action.SerfModeStop or Action.SerfModeOut;
                match.Queue(24, inventory.Index, people ? 1u : 0u, (uint)mode);
                return;
            }

            switch (action)
            {
                case Action.ResourceModeIn:
                    inventory.Game.SetInventoryResourceMode(inventory, Inventory.Mode.In);
                    break;
                case Action.ResourceModeStop:
                    inventory.Game.SetInventoryResourceMode(inventory, Inventory.Mode.Stop);
                    break;
                case Action.ResourceModeOut:
                    inventory.Game.SetInventoryResourceMode(inventory, Inventory.Mode.Out);
                    break;
                case Action.SerfModeIn:
                    inventory.Game.SetInventorySerfMode(inventory, Inventory.Mode.In);
                    break;
                case Action.SerfModeStop:
                    inventory.Game.SetInventorySerfMode(inventory, Inventory.Mode.Stop);
                    break;
                case Action.SerfModeOut:
                    inventory.Game.SetInventorySerfMode(inventory, Inventory.Mode.Out);
                    break;
                default:
                    return;
            }

            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
            SendClientUserAction(() => UserActionData.CreateSetInventoryModeUserAction(Network.Global.SpontaneousMessage, interf.Game, inventory));
        }
    }
}
