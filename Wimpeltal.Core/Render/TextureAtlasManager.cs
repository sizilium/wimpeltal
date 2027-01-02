using Wimpeltal.Data;
using Wimpeltal.UI;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;

namespace Wimpeltal.Render
{
    using Data = Data.Data;
    using PixelColor = Sprite.Color;

    public class TextureAtlasManager
    {
#if !WIMPELTAL_BROWSER
        internal const uint MissingMaterialOffset = 700;

        internal static Sprite MissingMaterialIcon(Sprite original)
        {
            var icon = Sprite.CreateFromData(original.Width, original.Height, original.GetData());
            var pixels = icon.GetData();
            // TextureShader discards fragments below 0.5. Use the lowest visible
            // alpha for opaque pixels and preserve the transparent background.
            for (int i = 3; i < pixels.Length; i += 4)
                pixels[i] = Math.Min(pixels[i], (byte)128);
            return icon;
        }
#endif
        static TextureAtlasManager instance = null;
#if WIMPELTAL_BROWSER
        const int PlayerColors = Game.PlayerCapacity;
#else
        const int PlayerColors = Game.MAX_PLAYER_COUNT;
#endif
        static ITextureAtlasBuilderFactory factory = null;
        readonly Dictionary<Layer, ITextureAtlasBuilder> atlasBuilders = new Dictionary<Layer, ITextureAtlasBuilder>();
        readonly Dictionary<Layer, ITextureAtlas> atlas = new Dictionary<Layer, ITextureAtlas>();
        readonly Dictionary<Data.Resource, uint> guiResourceOffsets = new Dictionary<Data.Resource, uint>();

        public static TextureAtlasManager Instance
        {
            get
            {
                if (instance == null)
                    instance = new TextureAtlasManager();

                return instance;
            }
        }

        TextureAtlasManager()
        {

        }

        public static void RegisterFactory(ITextureAtlasBuilderFactory factory)
        {
            TextureAtlasManager.factory = factory;
        }

        public uint GetGuiTypeOffset(Data.Resource type)
        {
            if (!guiResourceOffsets.ContainsKey(type))
                throw new WimpeltalException(ErrorSystemType.Textures, "The given resource type is not part of the gui.");

            return guiResourceOffsets[type];
        }

        public void AddSprite(Layer layer, uint spriteIndex, Sprite sprite)
        {
            if (factory == null)
                throw new WimpeltalException(ErrorSystemType.Textures, "No TextureAtlasBuilderFactory was registered.");

            if (layer == Layer.GuiBuildings)
                throw new WimpeltalException(ErrorSystemType.Textures, "Adding sprites for layer GuiBuildings is not allowed.");

            if (atlas.ContainsKey(layer))
                throw new WimpeltalException(ErrorSystemType.Textures, "Texture atlas already created.");

            if (!atlasBuilders.ContainsKey(layer))
                atlasBuilders.Add(layer, factory.Create(layer));

            atlasBuilders[layer].AddSprite(spriteIndex, sprite);
        }

        public ITextureAtlas GetOrCreate(Layer layer)
        {
            if (layer == Layer.GuiBuildings)
                layer = Layer.Buildings; // Use the same atlas as for layer Buildings

            if (!atlas.ContainsKey(layer))
                atlas.Add(layer, atlasBuilders[layer].Create());

            return atlas[layer];
        }

        // Clears all created atlases and builders. Must be called when the
        // render context is recreated,
        // because GPU textures are invalid after an EGL context loss.
        public void Reset()
        {
            atlas.Clear();
            atlasBuilders.Clear();
            guiResourceOffsets.Clear();
        }

        internal async Task AddWorkers(DataSource data, Func<Task> pause)
        {
            const Layer atlasIndex = Layer.Serfs;
            var color = PixelColor.Transparent;
            uint i;
            Sprite sprite;

            // for all player colors

            // heads
            for (uint serfHeadSprite = 0u; serfHeadSprite <= 629u; ++serfHeadSprite)
            {
                if (pause != null && serfHeadSprite % 64 == 0) await pause();
                sprite = data.GetSprite(Data.Resource.SerfHead, serfHeadSprite, color);

                if (sprite != null)
                {
                    // Keep dimensions when the browser releases its painted frames.
                    // Otherwise the first worker regenerates the whole set for offsets.
                    if (data is IWorkerMotionSource)
                        data.CacheSpriteInfo(Data.Resource.SerfHead, serfHeadSprite, sprite);
                    AddSprite(atlasIndex, serfHeadSprite, sprite);
                }
            }

            // torsos
            for (uint c = 0; c < PlayerColors; ++c)
            {
                var playerColor = PlayerInfo.PlayerColors[c];
                var serfColor = new PixelColor()
                {
                    Red = playerColor.Red,
                    Green = playerColor.Green,
                    Blue = playerColor.Blue,
                    Alpha = 255
                };

                for (uint serfTorsoSprite = 0u; serfTorsoSprite < RenderSerf.TorsoFrameCount; ++serfTorsoSprite)
                {
                    if (pause != null && serfTorsoSprite % 64 == 0) await pause();
                    sprite = data.GetSprite(Data.Resource.SerfTorso, serfTorsoSprite, serfColor);

                    if (sprite != null)
                    {
                        if (c == 0 && data is IWorkerMotionSource)
                            data.CacheSpriteInfo(Data.Resource.SerfTorso, serfTorsoSprite, sprite);
                        uint torsoIndex = RenderSerf.TorsoIndex(c, serfTorsoSprite);
                        AddSprite(atlasIndex, torsoIndex, sprite);
                        if (AdvancedCarrierSprites.HasTorso(serfTorsoSprite))
                            AddSprite(atlasIndex, AdvancedCarrierSprites.TorsoAtlasOffset + torsoIndex,
                                AdvancedCarrierSprites.CreateTorso(sprite));
                    }
                }
            }

            // shadow
            AddSprite(atlasIndex, 5000u, data.GetSprite(Data.Resource.SerfShadow, 0u, color));
#if !WIMPELTAL_BROWSER
            if (data is not IWorkerMotionSource)
            {
                AddSprite(atlasIndex, CustomSprites.TavernBadge, CustomSprites.BonusBadge);
                AddSprite(atlasIndex, CustomSprites.BeerHand, CustomSprites.BeerLoad);
                AddSprite(atlasIndex, CustomSprites.WheatHand, data.GetSprite(Data.Resource.GameObject, (uint)Resource.Type.Wheat, color));
            }
#endif
            var promotionFrames = data.GetArenaPromotionFrames();
            for (uint frame = 0; frame < promotionFrames.Length; ++frame)
                AddSprite(atlasIndex, CustomSprites.ArenaPromotionStart + frame, promotionFrames[frame]);

            // add fighting stuff (offset is 5000)
            for (i = 197u; i <= 200u; ++i)
            {
                sprite = data.GetSprite(Data.Resource.GameObject, i, color);

                if (sprite != null)
                    AddSprite(atlasIndex, 5000u + i, sprite);
            }


        }

        public void AddAll(DataSource data, bool includeWorkers = true)
        {
            // Native startup has no event-loop breaks. All tasks complete inline.
            AddWorld(data, includeWorkers, null).GetAwaiter().GetResult();
            AddInterface(data);
        }

        internal async Task AddWorld(DataSource data, bool includeWorkers, Func<Task> pause)
        {
            uint i;
            Layer atlasIndex;
            Sprite sprite;

            var color = PixelColor.Transparent;

            // Note: Don't add sprites to the layer GuiBuildings.
            // We use the same atlas as for layer Buildings.


            #region Landscape

            atlasIndex = Layer.Landscape;

            // Note:
            // We enlarge all tile sprites to the maximum height of 41 (max mask height) with repeated texture data.
            // The masks are also enlarged to this height but with cleared data (full transparency).
            // This way the masked tiles will show up correctly and we don't need to change sizes when tiles change.

            // add all normal landscape tile sprites
            for (i = 0; i < 33u; ++i) // 33 map tile sprites
                AddSprite(atlasIndex, i, data.GetSprite(Data.Resource.MapGround, i, color).RepeatTo(RenderMap.TILE_RENDER_MAX_HEIGHT));

            // add all tile up mask sprites
            uint numUpMasks = 61u; // 61 tile up mask sprites
            i = 0;
            uint maskIndex = 0;

            while (maskIndex < numUpMasks)
            {
                var mask = data.GetSprite(Data.Resource.MapMaskUp, i, color);

                if (mask != null)
                {
                    AddSprite(atlasIndex, maskIndex + 33u, mask.ClearTo(RenderMap.TILE_RENDER_MAX_HEIGHT));
                    ++maskIndex;
                }

                ++i;
            }

            // add all tile down mask sprites
            uint numDownMasks = 61u; // 61 tile down mask sprites
            i = 0;
            maskIndex = 0;

            while (maskIndex < numDownMasks)
            {
                var mask = data.GetSprite(Data.Resource.MapMaskDown, i, color);

                if (mask != null)
                {
                    AddSprite(atlasIndex, maskIndex + 33u + 61u, mask.ClearTo(RenderMap.TILE_RENDER_MAX_HEIGHT));
                    ++maskIndex;
                }

                ++i;
            }

            #endregion


            #region Waves

            atlasIndex = Layer.Waves;

            // add water waves
            for (i = 0; i < 16; ++i)
            {
                sprite = data.GetSprite(Data.Resource.MapWaves, i, color);

                if (sprite != null)
                    AddSprite(atlasIndex, i, sprite);
            }

            // we also need 3 masks
            // the wave sprites have a size of 48x19
            // the masks have a size of 32x25
            // the masks will therefore be sized to 48x25
            sprite = Sprite.CreateFullMask(48u, 25u);

            if (sprite != null)
                AddSprite(atlasIndex, 16u, sprite);

            sprite = data.GetSprite(Data.Resource.MapMaskUp, 40u, color).ClearTo(48, 25);

            if (sprite != null)
                AddSprite(atlasIndex, 17u, sprite);

            sprite = data.GetSprite(Data.Resource.MapMaskDown, 40u, color).ClearTo(48, 25);

            if (sprite != null)
                AddSprite(atlasIndex, 18u, sprite);

            #endregion


            #region Buildings

            atlasIndex = Layer.Buildings;

            // building sprites include the original sprites and the small residence.
            for (uint buildingSprite = 144; buildingSprite <= CustomSprites.ResidenceIndex; ++buildingSprite)
            {
                if (pause != null) await pause();
                sprite = data.GetSprite(Data.Resource.MapObject, buildingSprite, color);

                if (sprite != null)
                    AddSprite(atlasIndex, buildingSprite, sprite);

                // shadow
                sprite = data.GetSprite(Data.Resource.MapShadow, buildingSprite, color);

                if (sprite != null)
                    AddSprite(atlasIndex, 1000u + buildingSprite, sprite); // we use 1000 as the shadow offset (see RenderBuilding)
            }

            AddSprite(atlasIndex, CustomSprites.ResidenceOccupiedIndex,
                data.GetSprite(Data.Resource.MapObject, CustomSprites.ResidenceOccupiedIndex, color)
#if !WIMPELTAL_BROWSER
                ?? CustomSprites.ResidenceOccupied
#endif
                );
            for (uint id = CustomSprites.ArenaIndex; id <= CustomSprites.BowyerIndex; id++)
            {
                if (data is not IBuildingMotion && id is CustomSprites.LumberjackFrameIndex or
                    CustomSprites.ForesterFrameIndex or CustomSprites.MerchantFrameIndex) continue;
                AddSprite(atlasIndex, id, data.GetSprite(Data.Resource.MapObject, id, color));
                AddSprite(atlasIndex, 1000u + id, data.GetSprite(Data.Resource.MapShadow, id, color));
            }

            for (int cell = 0; cell < 2 * CampaignProject.Count; cell++)
                AddSprite(atlasIndex, CampaignProject.ArtIndex + (uint)cell, data.GetMonument(cell));

            AddSprite(atlasIndex, GuildBanner.Wheat, data.GetGuildBanner(true));
            AddSprite(atlasIndex, GuildBanner.Crown, data.GetGuildBanner(false));

            // we also add the build-in-progress mask
            AddSprite(atlasIndex, 5000u, Sprite.CreateHalfMask(data is IBuildingMotion ? 96u : 80u, 2 * RenderBuilding.BuildMaskHeight, true));

            // as we use this texture atlas also for gui buildings we add the basic flag sprite as well (for each player color)
            for (i = 0; i < PlayerColors; ++i)
            {
                if (pause != null) await pause();
                var playerColor = PlayerInfo.PlayerColors[i];
                var flagColor = new PixelColor()
                {
                    Red = playerColor.Red,
                    Green = playerColor.Green,
                    Blue = playerColor.Blue,
                    Alpha = 255
                };

                AddSprite(atlasIndex, 128u + i, data.GetSprite(Data.Resource.MapObject, 128u, flagColor));
            }

            // also we need some trees in gui (for the start attack popup)
            // they start at index 0
            for (i = 0; i < 16; ++i)
            {
                AddSprite(atlasIndex, i, data.GetSprite(Data.Resource.MapObject, i, color));
            }

            // we also add the burning sprites
            for (i = 0; i < 16; ++i)
            {
                AddSprite(atlasIndex, 2000u + i, data.GetSprite(Data.Resource.GameObject, 135u + i, color));
            }

            #endregion


            if (includeWorkers) await AddWorkers(data, pause);



            #region Map Objects

            atlasIndex = Layer.Objects;

            // sprites 0 - 127 are normal map objects
            for (uint objectSprite = 0; objectSprite < 128; ++objectSprite)
            {
                if (pause != null && objectSprite % 8 == 0) await pause();
                sprite = data.GetSprite(Data.Resource.MapObject, objectSprite, color);

                if (sprite != null)
                    AddSprite(atlasIndex, objectSprite, sprite);

                // shadow
                sprite = data.GetSprite(Data.Resource.MapShadow, objectSprite, color);

                if (sprite != null)
                    AddSprite(atlasIndex, 1000u + objectSprite, sprite); // we use 1000 as the shadow offset
            }

            // 128 - 143 are flags
            for (uint objectSprite = 128; objectSprite <= 143; ++objectSprite)
            {
                // shadow
                sprite = data.GetSprite(Data.Resource.MapShadow, objectSprite, color);

                if (sprite != null)
                {
                    AddSprite(atlasIndex, 1000u + objectSprite, sprite.ClearTo(20)); // we use 1000 as the shadow offset
                }

                for (uint c = 0; c < PlayerColors; ++c)
                {
                    var playerColor = PlayerInfo.PlayerColors[c];
                    var flagColor = new PixelColor()
                    {
                        Red = playerColor.Red,
                        Green = playerColor.Green,
                        Blue = playerColor.Blue,
                        Alpha = 255
                    };

                    sprite = data.GetSprite(Data.Resource.MapObject, objectSprite, flagColor);

                    if (sprite != null)
                    {
                        // We enlarge the height to 20 as for example the castle
                        // will have a lower/equal baseline otherwise.
                        AddSprite(atlasIndex, objectSprite + c * 16u, sprite.ClearTo(20));
                    }
                }
            }

            // also add resources/materials that can be found at flags or building constructions
            for (uint resourceSprite = 0; resourceSprite <= (uint)Resource.Type.ArrowBundle; ++resourceSprite)
            {
                if (!Resource.Goods.IsRoadGood((Resource.Type)resourceSprite)) continue;
                sprite = data.GetSprite(Data.Resource.GameObject, resourceSprite, color);

                if (sprite != null)
                {
                    AddSprite(atlasIndex, 2000u + resourceSprite, sprite.ClearTo(20)); // we use 2000 as the resource offset
                    if (resourceSprite == (uint)Resource.Type.Fish)
                    {
                        for (int frame = 0; frame < RenderFishJump.FrameCount; ++frame)
                            AddSprite(atlasIndex, RenderFishJump.FirstFrameAtlasIndex + (uint)frame,
                                data.CreateFishJumpFrame(sprite, frame));
                        if (data is IFishSplashSource splashSource)
                        {
                            for (int frame = 0; frame < RenderFishJump.SplashFrameCount; ++frame)
                                AddSprite(atlasIndex, RenderFishJump.FirstSplashAtlasIndex + (uint)frame,
                                    splashSource.CreateFishSplashFrame(frame));
                        }
                    }
                }
            }

#if !WIMPELTAL_BROWSER
            if (data is not IBuildingMotion) CustomSprites.AddTavernGuests(this);
#endif

            // add special building stuff (offset is 10000)
            for (i = 127u; i <= 196; ++i)
            {
                sprite = data.GetSprite(Data.Resource.GameObject, i, color);

                if (sprite != null)
                    AddSprite(atlasIndex, 10000u + i, sprite);
            }

            // add borders (offset is 20000)
            for (i = 0; i < 10; ++i)
            {
                sprite = data.GetSprite(Data.Resource.MapBorder, i, color);

                if (sprite == null)
                    continue;

                for (uint owner = 0; owner < PlayerColors; ++owner)
                    AddSprite(atlasIndex, RenderBorderSegment.AtlasIndex(owner, i),
                        data.GetBorderPost(i, sprite, PlayerInfo.PlayerColors[owner].ToSpriteColor()));
            }

            #endregion


            #region Paths

            atlasIndex = Layer.Paths;

            // Note:
            // We enlarge all path sprites to the maximum height of 41 (max mask height) with repeated texture data.
            // The masks are also enlarged to this height but with cleared data (full transparency).
            // This way the masked tiles will show up correctly and we don't need to change sizes when tiles change.

            // 10 path grounds
            for (i = 0; i < 10; ++i)
            {
                sprite = data.GetSprite(Data.Resource.PathGround, i, color);

                if (sprite != null)
                    AddSprite(atlasIndex, i, sprite.RepeatTo(RenderMap.TILE_RENDER_MAX_HEIGHT));
            }

            // 27 path masks
            for (i = 0; i < 27; ++i)
            {
                sprite = data.GetSprite(Data.Resource.PathMask, i, color);

                if (sprite != null)
                    AddSprite(atlasIndex, 10u + i, sprite.ClearTo(RenderMap.TILE_WIDTH, RenderMap.TILE_RENDER_MAX_HEIGHT));
            }

            #endregion


            #region Builds

            atlasIndex = Layer.Builds;

            // build sprites are located in sprites 31 to 52 (with a gap)
            // these are build indicators and road build symbols
            for (uint buildSprite = 31; buildSprite <= 52; ++buildSprite)
            {
                if (pause != null) await pause();
                sprite = data.GetSprite(Data.Resource.GameObject, buildSprite, color);

                if (sprite != null)
                    AddSprite(atlasIndex, buildSprite, sprite);
            }


            #endregion


            #region Cursor

            atlasIndex = Layer.Cursor;

            AddSprite(atlasIndex, 0u, GameCursor.Create(data));

            #endregion


        }

        internal void AddInterface(DataSource data)
        {
            #region Gui

            uint i;
            Sprite sprite;
            var color = PixelColor.Transparent;

            uint index = 0u;
            var fontColor = new PixelColor() { Red = 0x73, Green = 0xb3, Blue = 0x43, Alpha = 0xff };
            var fontShadowColor = new PixelColor() { Red = 0x00, Green = 0x00, Blue = 0x00, Alpha = 0xff };

            AddGuiElements(Data.Resource.ArtBox, 14, ref index, data, color);
            AddGuiElements(Data.Resource.ArtFlag, 7, ref index, data, color);
            AddGuiElements(Data.Resource.ArtLandscape, 1, ref index, data, color);
            AddGuiElements(Data.Resource.CreditsBg, 1, ref index, data, color);
            AddGuiElements(Data.Resource.DottedLines, 7, ref index, data, fontColor); // not sure about the color here
            AddGuiElements(Data.Resource.Font, 44, ref index, data, fontColor);
            AddSprite(Layer.Gui, index++, CreateParenthesis(true, fontColor));
            AddSprite(Layer.Gui, index++, CreateParenthesis(false, fontColor));
            AddSprite(Layer.Gui, index++, CreateSlash(fontColor));
            foreach (char glyph in TextRenderer.ExtraGlyphs)
            {
#if WIMPELTAL_BROWSER
                var letter = data.GetSprite(Data.Resource.Font, TextRenderer.MapCharacterToSpriteIndex(glyph), fontColor);
#else
                var letter = CreateLegacyLetter(glyph, data, fontColor);
#endif
                AddSprite(Layer.Gui, index++, letter);
            }
            AddGuiElements(Data.Resource.FontShadow, 44, ref index, data, fontShadowColor);
            AddGuiElements(Data.Resource.FrameBottom, 26, ref index, data, color); // actually there are only 23 sprites but we have to pass the max sprite number + 1 (non-existent sprites are skipped)
            AddGuiElements(Data.Resource.FramePopup, 4, ref index, data, color);
            AddGuiElements(Data.Resource.FrameSplit, 3, ref index, data, color);
            AddGuiElements(Data.Resource.FrameTop, 4, ref index, data, color);
            AddGuiElements(Data.Resource.Indicator, 8, ref index, data, color);
            AddGuiElements(Data.Resource.Logo, 1, ref index, data, color);
            AddGuiElements(Data.Resource.PanelButton, Data.GetResourceCount(Data.Resource.PanelButton), ref index, data, color);
            //AddGuiElements(Data.Resource.Symbol, 16, ref index, data); // TODO: skip them for now. maybe re-add later
            AddGuiElements(Data.Resource.Icon, 318, ref index, data, color);
#if !WIMPELTAL_BROWSER
            foreach (uint material in new[] { 41u, 43u })
            {
                var original = data.GetSprite(Data.Resource.Icon, material, color);
                if (original != null)
                    AddSprite(Layer.Gui, guiResourceOffsets[Data.Resource.Icon] + MissingMaterialOffset + material,
                        MissingMaterialIcon(original));
            }
#endif

            AddSprite(Layer.Gui, guiResourceOffsets[Data.Resource.Icon] + CustomSprites.BeerIconIndex,
                data.GetSprite(Data.Resource.Icon, CustomSprites.BeerIconIndex, color));
            AddSprite(Layer.Gui, guiResourceOffsets[Data.Resource.Icon] + CustomSprites.ArenaAwayIconIndex,
                data.GetSprite(Data.Resource.Icon, CustomSprites.ArenaAwayIconIndex, color));

            if (data is IWorkerMotionSource)
                for (uint job = 9; job <= 33; job++)
                {
                    if (job == 26) continue;
                    var id = CustomSprites.AlternatePortraitBase + job;
                    AddSprite(Layer.Gui, guiResourceOffsets[Data.Resource.Icon] + id,
                        data.GetSprite(Data.Resource.Icon, id, color));
                }

            // game init box background
            // we add a compound background of sprites 290-293 with a bigger size
            var backgroundSprites = new Sprite[5];
            backgroundSprites[0] = data.GetSprite(Data.Resource.Icon, 290u, color);
            backgroundSprites[1] = data.GetSprite(Data.Resource.Icon, 291u, color);
            backgroundSprites[2] = data.GetSprite(Data.Resource.Icon, 292u, color);
            backgroundSprites[3] = data.GetSprite(Data.Resource.Icon, 293u, color);
            backgroundSprites[4] = data.GetSprite(Data.Resource.Icon, 294u, color);
            var backgroundCompoundSprite = new Sprite(320u, 184u);

            for (int row = 0; row < 23; ++row) // 23 rows with 8 pixels each = 184 pixels
            {
                for (int column = 0; column < 8; ++column) // 8 columns with 40 pixels each = 320 pixels
                {
                    backgroundCompoundSprite.Add(column * 40, row * 8, backgroundSprites[row % 5]);
                }
            }

            // index is now 318 inside the icons
            AddSprite(Layer.Gui, index++, backgroundCompoundSprite);

            // notification box background
            // we add a compound background of sprites 314 with a bigger size
            backgroundCompoundSprite = new Sprite(128u, 144u);
            sprite = data.GetSprite(Data.Resource.Icon, 314u, color);

            // 9 rows, 8 columns with 16x16 pixels = 128x144
            for (int row = 0; row < 9; ++row)
            {
                for (int column = 0; column < 8; ++column)
                {
                    backgroundCompoundSprite.Add(column * 16, row * 16, sprite);
                }
            }

            // index is now 319 inside the icons
            AddSprite(Layer.Gui, index++, backgroundCompoundSprite);

            // popup backgrounds
            var popupBackgrounds = Enum.GetValues(typeof(PopupBox.BackgroundPattern));

            foreach (PopupBox.BackgroundPattern popupBackground in popupBackgrounds)
            {
                if (popupBackground >= PopupBox.BackgroundPattern.OverallComparison && popupBackground <= PopupBox.BackgroundPattern.Shield)
                    continue; // these are compound backgrounds that are handled internal

                backgroundCompoundSprite = new Sprite(128u, 144u);
                sprite = data.GetSprite(Data.Resource.Icon, (uint)popupBackground, color);

                // 9 rows, 8 columns with 16x16 pixels = 128x144
                for (int row = 0; row < 9; ++row)
                {
                    for (int column = 0; column < 8; ++column)
                    {
                        backgroundCompoundSprite.Add(column * 16, row * 16, sprite);
                    }
                }

                // index is now (320 + popup box background pattern index) inside the icons
                AddSprite(Layer.Gui, index + (uint)popupBackground, backgroundCompoundSprite);
            }

            // we create a compound icon for game type load
            var loadIcon = new Sprite(32u, 32u);
            loadIcon.Add(data.GetSprite(Data.Resource.Icon, 262u, color));
            loadIcon.Add(14, 5, data.GetSprite(Data.Resource.Icon, 93u, color));

            AddSprite(Layer.Gui, guiResourceOffsets[Data.Resource.Icon] + 500u, loadIcon);

            // Add additional colored player sprites for multiplayer games
            var youBaseSprite = data.GetSprite(Data.Resource.Icon,
                PlayerFace.You.GetGraphicIndex(), color);
            var friendBaseSprite = data.GetSprite(Data.Resource.Icon,
                PlayerFace.Friend.GetGraphicIndex(), color);
            Sprite youMask = null, friendMask = null;
            PixelColor[] youColors =
            {
                new PixelColor { Red = 167, Green = 39, Blue = 39, Alpha = 255 },
                new PixelColor { Red = 167, Green = 69, Blue = 192, Alpha = 255 },
                new PixelColor { Red = 201, Green = 183, Blue = 59, Alpha = 255 },
            };
            for (i = 0; i < 3; ++i)
            {
                // Add 3 main player sprites with colors red, magenta and yellow
                var paintedSprite = data.GetSprite(Data.Resource.Icon, 600u + i, color);
                if (paintedSprite == null)
                {
                    youMask ??= Sprite.CreateFromStream(Assembly.GetExecutingAssembly()
                        .GetManifestResourceStream("Wimpeltal.assets.youmask.png"));
                    paintedSprite = youBaseSprite.GetMaskFilled(youColors[i], youMask);
                }
                AddSprite(Layer.Gui, guiResourceOffsets[Data.Resource.Icon] + 600u + i, paintedSprite);
            }
            PixelColor[] friendColors =
            {
                new PixelColor { Red = 23, Green = 124, Blue = 157, Alpha = 255 },
                youColors[1],
                youColors[2]
            };
            for (i = 0; i < 3; ++i)
            {
                // Add 3 friend player sprites with colors blue, magenta and yellow
                var paintedSprite = data.GetSprite(Data.Resource.Icon, 603u + i, color);
                if (paintedSprite == null)
                {
                    friendMask ??= Sprite.CreateFromStream(Assembly.GetExecutingAssembly()
                        .GetManifestResourceStream("Wimpeltal.assets.friendmask.png"));
                    paintedSprite = friendBaseSprite.GetMaskFilled(friendColors[i], friendMask);
                }
                AddSprite(Layer.Gui, guiResourceOffsets[Data.Resource.Icon] + 603u + i, paintedSprite);
            }

            #endregion


            #region UI Font

            // add new UI font
            guiResourceOffsets.Add(Data.Resource.UIText, guiResourceOffsets[Data.Resource.Icon] + 1000u);
            var uiFont = data.GetUiFont();
#if !WIMPELTAL_BROWSER
            ExtendUiFont(uiFont);
#endif
            AddSprite(Layer.GuiFont, guiResourceOffsets[Data.Resource.UIText], uiFont);

            #endregion


            #region Speed buttons

            uint speedButtonIndex = guiResourceOffsets[Data.Resource.UIText] + 10u;
            guiResourceOffsets.Add(Data.Resource.SpeedButtons, speedButtonIndex);

            var speedButtons = data.GetSpeedButtons();
            AddSprite(Layer.Gui, speedButtonIndex, speedButtons);

            #endregion

        }

#if !WIMPELTAL_BROWSER
        // Both desktop fonts draw capitals. Compose accents from the existing letter
        // shapes, reserving two rows above the legacy glyph or below it for a cedilla.
        static Sprite CreateLegacyLetter(char glyph, DataSource data, PixelColor color)
        {
            var result = new Sprite(8, 8);
            int letter = BaseLetter(glyph);
            if (letter >= 0)
            {
                var source = data.GetSprite(Data.Resource.Font, (uint)(letter - 'A'), color).GetData();
                ReadOnlySpan<int> rows = letter switch
                {
                    'A' => [0, 1, 2, 4, 5, 7],
                    'O' or 'U' => [0, 1, 3, 4, 5, 7],
                    _ => [0, 1, 3, 4, 5, 6]
                };
                for (int y = 0; y < rows.Length; y++)
                    Array.Copy(source, rows[y] * 32, result.GetData(), (y + (glyph is 'Ç' or 'Ş' or 'Ą' or 'Ę' ? 0 : 2)) * 32, 32);
            }
            DrawMark(result, glyph, 0, 0, color);
            return result;
        }

        static int BaseLetter(char glyph) => glyph switch
        {
            'À' or 'Á' or 'Â' or 'Ã' or 'Å' or 'Ą' => 'A',
            'È' or 'É' or 'Ê' or 'Ë' or 'Ę' => 'E',
            'Ì' or 'Í' or 'Î' or 'Ï' or 'İ' => 'I',
            'Ò' or 'Ó' or 'Ô' or 'Õ' => 'O',
            'Ù' or 'Ú' or 'Û' => 'U',
            'Ñ' or 'Ń' => 'N',
            'Ź' or 'Ż' => 'Z',
            'Ś' or 'Ş' => 'S',
            'Ł' => 'L',
            'Ğ' => 'G',
            'Ç' or 'Ć' => 'C',
            _ => -1
        };

        internal static void ExtendUiFont(Sprite sheet)
        {
            var pixels = sheet.GetData();
            var white = new PixelColor { Red = 255, Green = 255, Blue = 255, Alpha = 255 };
            foreach (char glyph in TextRenderer.ExtraGlyphs)
            {
                if (glyph < 128) continue; // punctuation already in the sheet
                int letter = BaseLetter(glyph);
                foreach (char ch in new[] { glyph, glyph == 'İ' ? 'ı' : char.ToLowerInvariant(glyph) })
                {
                    int cell = TextRenderer.FontCell(ch);
                    int left = cell % 16 * 16, top = cell / 16 * 16;
                    if (letter >= 0)
                    {
                        // Visible ink occupies rows 2..13. Leave four rows for the mark.
                        for (int y = 0; y < 12; y++)
                            Array.Copy(pixels, ((letter / 16 * 16 + 2 + y) * 256 + letter % 16 * 16) * 4,
                                pixels, ((top + (glyph is 'Ç' or 'Ş' or 'Ą' or 'Ę' ? 0 : 4) + y) * 256 + left) * 4, 64);
                    }
                    DrawMark(sheet, glyph, left, top, white);
                }
            }
        }

        static void DrawMark(Sprite target, char glyph, int left, int top, PixelColor color)
        {
            ReadOnlySpan<byte> rows = glyph switch
            {
                'À' or 'È' or 'Ì' or 'Ò' or 'Ù' => [0x30, 0x18],
                'Á' or 'É' or 'Í' or 'Ó' or 'Ú' or 'Ć' or 'Ń' or 'Ś' or 'Ź' => [0x0c, 0x18],
                'Â' or 'Ê' or 'Î' or 'Ô' or 'Û' => [0x18, 0x24],
                'Ë' or 'Ï' => [0x66, 0],
                'Ñ' or 'Ã' or 'Õ' => [0x32, 0x4c],
                'Å' => [0x3c, 0x24],
                'Ż' or 'İ' => [0x18, 0],
                'Ğ' => [0x24, 0x18],
                'Ł' => [0,0,0,0x0c,0x30,0x40],
                'Ç' or 'Ş' or 'Ą' or 'Ę' => [0, 0, 0, 0, 0, 0, 0x0c, 0x18],
                '¿' => [0x18, 0, 0x18, 0x30, 0x66, 0x66, 0x3c],
                '!' => [0x18, 0x18, 0x18, 0x18, 0x18, 0, 0x18],
                '\'' => [0x18, 0x18, 0x30],
                ',' => [0, 0, 0, 0, 0, 0x18, 0x18, 0x30],
                _ => throw new ArgumentOutOfRangeException(nameof(glyph))
            };
            int scale = target.Width == 8 ? 1 : 2;
            var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, PixelColor>(target.GetData().AsSpan());
            for (int y = 0; y < rows.Length * scale; y++)
                for (int x = 0; x < 8 * scale; x++)
                    if ((rows[y / scale] & (128 >> (x / scale))) != 0)
                        pixels[(top + y) * (int)target.Width + left + x] = color;
        }
#endif

        static Sprite CreateParenthesis(bool opening, PixelColor color)
        {
            var pixels = new PixelColor[8 * 8];
            int[] columns = [5, 4, 3, 3, 4, 5];
            for (int row = 0; row < columns.Length; ++row)
            {
                int x = opening ? columns[row] : 7 - columns[row];
                pixels[(row + 1) * 8 + x] = color;
            }
            return Sprite.CreateFromPixels(8, 8, pixels);
        }

        static Sprite CreateSlash(PixelColor color)
        {
            var pixels = new PixelColor[8 * 8];

            // Match the diagonal stroke of the original percent glyph.
            for (int row = 1; row <= 6; ++row)
            {
                int column = 7 - row;
                pixels[row * 8 + column] = color;
                pixels[row * 8 + column + 1] = color;
            }

            return Sprite.CreateFromPixels(8, 8, pixels);
        }

        void AddGuiElements(Data.Resource resourceType, uint num, ref uint index, DataSource data, PixelColor color)
        {
            guiResourceOffsets.Add(resourceType, index);

            for (uint i = 0; i < num; ++i)
            {
                // Preserve all subsequent icon numbers without loading the obsolete stock portraits.
                bool retired = resourceType == Data.Resource.Icon && i is >= 0x22 and <= 0x3b &&
                    Resource.Goods.IsRetired((Resource.Type)(i - 0x22));
                var sprite = retired ? null : data.GetSprite(resourceType, i, color);

                if (sprite != null)
                    AddSprite(Layer.Gui, index, sprite);
                else
                    AddSprite(Layer.Gui, index, new Sprite(1, 1)); // placeholder for missing sprite

                ++index;
            }
        }
    }
}
