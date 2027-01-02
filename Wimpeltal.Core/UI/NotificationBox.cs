/*
 * NotificationBox.cs - Notification GUI component
 *
 * Copyright (C) 2013       Jon Lund Steffensen
 * Copyright (C) 2018-2019  Robert Schneckenhaus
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
using System.Linq;
using Wimpeltal.Localization;

namespace Wimpeltal.UI
{
    using Data = Data.Data;

    enum Decoration
    {
        Opponent = 0,
        Mine,
        Building,
        MapObject,
        Icon,
        Menu
    }

    struct NotificationView
    {
        public NotificationView(Notification.Type type, Decoration decoration, uint icon, Func<string> text)
        {
            Type = type;
            Decoration = decoration;
            Icon = icon;
            getText = text;
        }

        public Notification.Type Type;
        public Decoration Decoration;
        public uint Icon;
        readonly Func<string> getText;
        public string Text => getText?.Invoke();
    }

    internal class NotificationBox : Box
    {
        static readonly Dictionary<Notification.Type, NotificationView> notificationViews = new Dictionary<Notification.Type, NotificationView>(20)
        {
            { Notification.Type.UnderAttack, new NotificationView(Notification.Type.UnderAttack,
                Decoration.Opponent,
                0,
                () => Strings.Notification_UnderAttack) },
            { Notification.Type.UnderSiege, new NotificationView(Notification.Type.UnderSiege,
                Decoration.Opponent, 0, () => Strings.Notification_UnderSiege) },
            { Notification.Type.TribockUnderAttack, new NotificationView(Notification.Type.TribockUnderAttack,
                Decoration.Opponent, 0, () => Strings.Notification_TribockUnderAttack) },
            { Notification.Type.LoseFight, new NotificationView(Notification.Type.LoseFight,
                Decoration.Opponent,
                0,
                () => Strings.Notification_LoseFight) },
            { Notification.Type.WinFight, new NotificationView(Notification.Type.WinFight,
                Decoration.Opponent,
                0,
                () => Strings.Notification_WinFight) },
            { Notification.Type.MineEmpty, new NotificationView(Notification.Type.MineEmpty,
                Decoration.Mine,
                0,
                () => Strings.Notification_MineEmpty) },
            { Notification.Type.KnightOccupied, new NotificationView(Notification.Type.KnightOccupied,
                Decoration.Building,
                0,
                () => Strings.Notification_KnightOccupied) },
            { Notification.Type.NewStock, new NotificationView(Notification.Type.NewStock,
                Decoration.MapObject,
                Render.RenderBuilding.MapBuildingSprite[(int)Building.Type.Stock],
                () => Strings.Notification_NewStock) },
            { Notification.Type.LostLand, new NotificationView(Notification.Type.LostLand,
                Decoration.Opponent,
                0,
                () => Strings.Notification_LostLand) },
            { Notification.Type.LostLandWithFire, new NotificationView(Notification.Type.LostLandWithFire,
                Decoration.Opponent,
                0,
                () => Strings.Notification_LostLandWithFire) },
            { Notification.Type.EmergencyActive, new NotificationView(Notification.Type.EmergencyActive,
                Decoration.MapObject,
                Render.RenderBuilding.MapBuildingFrameSprite[(int)Building.Type.Stock],
                () => Strings.Notification_EmergencyActive) },
            { Notification.Type.EmergencyNeutral, new NotificationView(Notification.Type.EmergencyNeutral,
                Decoration.MapObject,
                Render.RenderBuilding.MapBuildingSprite[(int)Building.Type.Castle],
                () => Strings.Notification_EmergencyNeutral) },
            { Notification.Type.FoundGold, new NotificationView(Notification.Type.FoundGold,
                Decoration.Icon,
                0x2f,
                () => Strings.Notification_FoundGold) },
            { Notification.Type.FoundIron, new NotificationView(Notification.Type.FoundIron,
                Decoration.Icon,
                0x2c,
                () => Strings.Notification_FoundIron) },
            { Notification.Type.FoundCoal, new NotificationView(Notification.Type.FoundCoal,
                Decoration.Icon,
                0x2e,
                () => Strings.Notification_FoundCoal) },
            { Notification.Type.FoundStone, new NotificationView(Notification.Type.FoundStone,
                Decoration.Icon,
                0x2b,
                () => Strings.Notification_FoundStone) },
            { Notification.Type.CallToMenu, new NotificationView(Notification.Type.CallToMenu,
                Decoration.Menu,
                0,
                () => Strings.Notification_CallToMenu) },
            { Notification.Type.ThirtyMinutesSinceSave, new NotificationView(Notification.Type.ThirtyMinutesSinceSave,
                Decoration.Icon,
                0x5d,
                () => Strings.Notification_ThirtyMinutesSinceSave) },
            { Notification.Type.TradeArrival, new NotificationView(Notification.Type.TradeArrival,
                Decoration.Icon, 0x5d, () => Strings.ResourceManager.GetString("Notification_TradeArrival", Strings.Culture)) },
            { Notification.Type.TradeLost, new NotificationView(Notification.Type.TradeLost,
                Decoration.Icon, 0x5d, () => Strings.ResourceManager.GetString("Notification_TradeLost", Strings.Culture)) },
            { Notification.Type.RivalLetter, new NotificationView(Notification.Type.RivalLetter,
                Decoration.Opponent, 0, () => Strings.Notification_RivalLetter) },
            { Notification.Type.MissionReminder, new NotificationView(Notification.Type.MissionReminder,
                Decoration.Icon, 0x5d, () => Strings.ResourceManager.GetString("Notification_MissionReminder", Strings.Culture)) },
            // The browser adds the pictures and texts of the mission's lessons.
            { Notification.Type.MissionLesson, new NotificationView(Notification.Type.MissionLesson,
                Decoration.Icon, 0x5d, () => Strings.ResourceManager.GetString("Notification_MissionLesson", Strings.Culture)) },
            { Notification.Type.OneHourSinceSave, new NotificationView(Notification.Type.OneHourSinceSave,
                Decoration.Icon,
                0x5d,
                () => Strings.Notification_OneHourSinceSave) },
            { Notification.Type.CallToStock, new NotificationView(Notification.Type.CallToStock,
                Decoration.MapObject,
                Render.RenderBuilding.MapBuildingSprite[(int)Building.Type.Stock],
                () => Strings.Notification_CallToStock) },
            { Notification.Type.PlayerLeft, new NotificationView(Notification.Type.PlayerLeft,
                Decoration.Opponent,
                0,
                () => Strings.Notification_PlayerLeft) },
            { Notification.Type.PlayerRejoined, new NotificationView(Notification.Type.PlayerRejoined,
                Decoration.Opponent,
                0,
                () => Strings.Notification_PlayerRejoined) },
            // Beginner hints (BeginnerHints.cs).
            { Notification.Type.HintNoRoad, new NotificationView(Notification.Type.HintNoRoad,
                Decoration.MapObject,
                Render.RenderBuilding.MapBuildingFrameSprite[(int)Building.Type.Stock],
                () => Strings.Notification_HintNoRoad) },
            { Notification.Type.HintMineFood, new NotificationView(Notification.Type.HintMineFood,
                Decoration.Mine,
                0,
                () => Strings.Notification_HintMineFood) },
            { Notification.Type.HintUnreachableMilitary, new NotificationView(Notification.Type.HintUnreachableMilitary,
                Decoration.Building,
                0,
                () => Strings.Notification_HintUnreachableMilitary) },
            { Notification.Type.HintNoForester, new NotificationView(Notification.Type.HintNoForester,
                Decoration.MapObject,
                Render.RenderBuilding.MapBuildingSprite[(int)Building.Type.Forester],
                () => Strings.Notification_HintNoForester) },
            { Notification.Type.None, new NotificationView(Notification.Type.None, 0, 0, null) }
        };

        static readonly uint[] MapMenuSprite = new uint[]
        {
            0xe6, 0xe7, 0xe8, 0xe9,
            0xea, 0xeb, 0x12a, 0x12b
        };

        readonly Interface interf = null;
        Notification notification = null;

        // rendering
        Icon checkBox = null;
        Icon icon = null;
        Icon menuIcon = null;
        Render.IColoredRect playerFaceBackground = null;
        Icon playerFace = null;
        BuildingIcon building = null; // cross, mine, stock, castle or military buildings
        // The emergency instructions use the space normally occupied by the picture.
        const int AdviceLines = 11;
        readonly TextField[] textFieldMessage = new TextField[AdviceLines];

        public NotificationBox(Interface interf)
            : base
            (
                interf,
                BackgroundPattern.CreateNotificationBoxBackground(interf.RenderView.SpriteFactory),
                Border.CreateNotificationBoxBorder(interf.RenderView.SpriteFactory)
            )
        {
            this.interf = interf;

            InitRenderComponents();
        }

        void InitRenderComponents()
        {
            var spriteFactory = interf.RenderView.SpriteFactory;
            var coloredRectFactory = interf.RenderView.ColoredRectFactory;
            var type = Data.Resource.Icon;
            byte iconLayer = 2;
            byte borderLayer = 1;

            checkBox = new Icon(interf, 16, 16, type, 288u, iconLayer);
            AddChild(checkBox, 14 * 8, 128);

            icon = new Icon(interf, 16, 16, type, 93u, iconLayer); // initialize with save icon
            AddChild(icon, 64, 72, false); // initially not visible

            menuIcon = new Icon(interf, 32, 32, type, 230u, iconLayer);
            AddChild(menuIcon, 56, 72, false); // initially not visible

            playerFace = new Icon(interf, 32, 64, type, 281u, iconLayer); // initialize with empty face
            AddChild(playerFace, 56, 48, false); // initially not visible

            building = new BuildingIcon(interf, 64, 97, 178u, iconLayer); // initialize with castle
            AddChild(building, 20 * 8, 14, false); // initially not visible

            for (int i = 0; i < textFieldMessage.Length; ++i)
            {
                textFieldMessage[i] = new TextField(interf, 3);
                AddChild(textFieldMessage[i], 0, 0, false);
            }

            playerFaceBackground = coloredRectFactory.Create(48, 72, Render.Color.Transparent, borderLayer);
            playerFaceBackground.Layer = Layer;
        }

        bool UpdateBuildingSprite(Decoration decoration, uint data, uint spriteIndex)
        {
            switch (decoration)
            {
                case Decoration.MapObject:  // cross, stock or castle
                case Decoration.Building:   // military buildings
                case Decoration.Mine:       // mine
                    break;
                default:
                    return false;
            }

            var spriteInfo = interf.RenderView.DataSource.GetSpriteInfo(Data.Resource.MapObject, spriteIndex);
            int yOffset = (spriteIndex == 0x90) ? 24 : 0; // adjust position for location indicator (cross)

            building.Resize(spriteInfo.Width, spriteInfo.Height);
            building.MoveTo((Width - spriteInfo.Width) / 2, Math.Min(yOffset + 64, Height - 16 - spriteInfo.Height));

            building.SetSpriteIndex(spriteIndex);

            return true;
        }

        public void Show(Notification message)
        {
            if (message.NotificationType == Notification.Type.None)
            {
                Displayed = false;
                return;
            }

            NativeLines(GetView(message.NotificationType));
            notification = message;
            Displayed = true;
            checkBox.Displayed = !interf.RenderView.UseExternalPanel;
        }

        internal static NotificationView GetView(Notification.Type type) => notificationViews[type];

        protected override void InternalHide()
        {
            base.InternalHide();

            playerFaceBackground.Visible = false;
        }

        internal static string LetterText(NotificationView view) =>
            view.Type == Notification.Type.EmergencyActive
                ? $"{view.Text}\n{Strings.Emergency_Priority} {Strings.Emergency_Recovery}"
                : view.Text;

        internal static string MissionLetter(Game game)
        {
            var goals = game.MissionGoals();
            if (goals.Length == 0) return GameInfo.MissionGoalText("Conquest");
            return GetView(Notification.Type.MissionReminder).Text + "\n" + string.Join("\n", goals.Select(g => $"{GameInfo.MissionGoalText(g.Key)} {g.Current}/{g.Target}"))
                + "\n" + GameInfo.GoalRule(goals);
        }

        internal Player LetterSender => notification.NotificationType == Notification.Type.RivalLetter
            ? interf.Game.GetPlayer(notification.Data) : null;
        internal string Message => notification.NotificationType switch
        {
            Notification.Type.MissionReminder => MissionLetter(interf.Game),
            Notification.Type.RivalLetter => RivalLetters.Text(LetterSender.StrategyFace, notification.AlternateLetter, notification.LetterOccasion),
            Notification.Type.NewStock when SeaLetter is { } sea => Strings.ResourceManager.GetString("Notification_" + sea, Strings.Culture),
            _ => LetterText(GetView(notification.NotificationType))
        };
        internal string MessageKind => SeaLetter ?? notification.NotificationType.ToString();
        // The news of seafaring share the letter of a new warehouse.
        string SeaLetter => notification.NotificationType != Notification.Type.NewStock ? null : notification.Data switch
        {
            1 => "NewHarbour", 2 => "ShipLost", 3 => "ShipLaunched", 4 => "ShipEquipped", 5 => "SeaGift", _ => null
        };
        internal Notification CurrentNotification => notification;

        // The data field identifies the other side, even on our own victory.
        internal Player BattleWinner => notification.NotificationType switch
        {
            Notification.Type.WinFight => interf.Player,
            Notification.Type.LoseFight => interf.Game.Players.FirstOrDefault(p => p.Index == notification.Data),
            _ => null
        };

        protected override void InternalDraw()
        {
            if (interf.RenderView.UseExternalPanel)
            {
                HideChrome();
                return;
            }
            base.InternalDraw();

            DrawNotification(GetView(notification.NotificationType));
        }

        protected override bool HandleClickLeft(int x, int y, bool delayed)
        {
            if (interf.RenderView.UseExternalPanel) return false;
            if (!delayed)
                Displayed = false;

            return true;
        }

        void DrawNotification(NotificationView view)
        {
            var sender = LetterSender;
            var lines = sender == null ? NativeLines(view) :
                MessageText.Wrap(PlayerInfo.Characters[(int)sender.Face].Name + "\n" + Message,
                    MessageText.Columns, 6, "rival");
            DrawMessage(8, 12, lines);

            var mapBuildingSprite = Render.RenderBuilding.MapBuildingSprite;

            uint spriteIndex = 0u;
            bool showPlayerFace = false;
            bool showIcon = false;
            bool showMenuIcon = false;
            bool showBuilding = false;

            switch (view.Decoration)
            {
                case Decoration.Opponent:
                    {
                        var player = BattleWinner ?? interf.Game.GetPlayer(notification.Data);
                        var color = player.Color;
                        playerFaceBackground.Color = new Render.Color()
                        {
                            R = color.Red,
                            G = color.Green,
                            B = color.Blue,
                            A = 255
                        };
                        playerFace.SetSpriteIndex(GetPlayerFaceSprite(player.Face));
                        playerFaceBackground.X = TotalX + 48;
                        int top = sender == null ? 44 : 72;
                        playerFace.MoveTo(56, top + 4);
                        playerFaceBackground.Y = TotalY + top;
                        playerFaceBackground.DisplayLayer = (byte)(BaseDisplayLayer + 2);
                        showPlayerFace = Displayed;
                    }
                    break;
                case Decoration.Mine:
                    spriteIndex = mapBuildingSprite[(int)Building.Type.StoneMine] + notification.Data;
                    showBuilding = Displayed;
                    break;
                case Decoration.Building:
                    showBuilding = Displayed;
                    switch (notification.Data)
                    {
                        case 0:
                            spriteIndex = mapBuildingSprite[(int)Building.Type.Hut];
                            break;
                        case 1:
                            spriteIndex = mapBuildingSprite[(int)Building.Type.Tower];
                            break;
                        case 2:
                            spriteIndex = mapBuildingSprite[(int)Building.Type.Fortress];
                            break;
                        default:
                            showBuilding = false;
                            Debug.NotReached();
                            break;
                    }
                    break;
                case Decoration.MapObject:
                    spriteIndex = view.Icon;
                    showBuilding = Displayed;
                    break;
                case Decoration.Icon:
                    showIcon = Displayed;
                    icon.SetSpriteIndex(view.Icon);
                    break;
                case Decoration.Menu:
                    showMenuIcon = Displayed;
                    menuIcon.SetSpriteIndex(MapMenuSprite[(int)notification.Data]);
                    break;
                default:
                    break;
            }

            if (!UpdateBuildingSprite(view.Decoration, notification.Data, spriteIndex))
                showBuilding = false;

            building.Displayed = showBuilding && view.Type != Notification.Type.EmergencyActive;
            menuIcon.Displayed = showMenuIcon;
            icon.Displayed = showIcon;
            playerFace.Displayed = showPlayerFace;
            playerFaceBackground.Visible = showPlayerFace;
        }

        void DrawString(int x, int y, TextField textField, string str)
        {
            textField.Text = str;

            if (textField.Parent == null)
                AddChild(textField, x, y);
            else
            {
                textField.MoveTo(x, y);
                textField.Displayed = Displayed;
            }

            // TODO: textField.ColorText = Color.Green;
            // TODO: textField.ColorBg = Color.Black;
        }

        internal static string[] WrapMessage(string text) =>
            MessageText.Wrap(text, MessageText.Columns, 5, "notification");

        internal static string[] NativeLines(NotificationView view) =>
            view.Type == Notification.Type.EmergencyActive
                ? MessageText.Wrap($"{view.Text} {Strings.Emergency_Priority}", MessageText.Columns, AdviceLines, "emergency")
                : WrapMessage(view.Text);

        void DrawMessage(int x, int y, string[] lines)
        {
            for (int i = 0; i < textFieldMessage.Length; ++i)
            {
                if (i >= lines.Length)
                {
                    textFieldMessage[i].Displayed = false;
                    textFieldMessage[i].Destroy();
                }
                else
                {
                    DrawString(x, y, textFieldMessage[i], lines[i]);
                    y += MessageText.LineHeight;
                }
            }
        }

        static uint GetPlayerFaceSprite(PlayerFace face)
        {
            // This also handles the additional multiplayer faces.
            return face.GetGraphicIndex();
        }
    }
}
