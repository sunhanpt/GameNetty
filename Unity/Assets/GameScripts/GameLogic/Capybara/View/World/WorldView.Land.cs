using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Luban;
using UnityEngine;
using UnityEngine.UI;
using LandScenery = CapybaraConfig.LandScenery;

namespace CapybaraRebuild
{
    internal sealed partial class WorldView
    {
        /// <summary>地图平铺块对应的逻辑尺寸。</summary>
        private const float MapTileUnits = 10.8f;
        /// <summary>陆地地图的景物配置集合。</summary>
        private static LandScenery[] landProfiles;
        /// <summary>当前选中的陆地景物配置。</summary>
        private LandScenery landScenery;
        /// <summary>用于平铺或衔接的第二地面层。</summary>
        private readonly RawImage[] secondGround;
        /// <summary>雪地地图使用的云、山脊、路边与前景层。</summary>
        private readonly RawImage snowCloud, snowRidge, snowRoadside, snowForeground;

        /// <summary>查询陆地地图关联的景物配置。</summary>
        /// <param name="chapterMap">章节使用的地图配置。</param>
        /// <param name="camp">当前营地摘要或场景状态。</param>
        private static LandScenery FindLandScenery(ChapterMap chapterMap, bool camp)
        {
            if (landProfiles == null)
            {
                var data = GameAssets.Load<TextAsset>(GameAssets.LandProfilesAddress);
                landProfiles = data != null
                    ? new CapybaraConfig.LandProfiles(new ByteBuf(data.bytes)).Data.Maps
                    : Array.Empty<LandScenery>();
            }

            return !camp && chapterMap?.hasArt == true
                ? Array.Find(landProfiles, profile => profile.Id == chapterMap.id)
                : null;
        }

        /// <summary>等待场景所需美术资源就绪。</summary>
        /// <param name="game">当前使用的冒险逻辑实例。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        internal static Task PrepareAssetsAsync(Adventure game, Action<string> report = null) =>
            GameAssets.PrepareAddressesAsync(WorldAddresses(game), report);

        /// <summary>收集当前世界场景引用的资源地址。</summary>
        /// <param name="game">当前使用的冒险逻辑实例。</param>
        internal static List<string> WorldAddresses(Adventure game)
        {
            var addresses = new List<string>();
            ChapterMap chapterMap = game?.Map;
            bool camp = game == null || game.Phase == Phase.Camp;
            int landscapeId = ResolveLandscapeId(chapterMap);

            if (chapterMap?.hasArt != false)
            {
                AddTiles(chapterMap?.sky);
                AddTiles(chapterMap?.far);
                AddTiles(chapterMap?.middle is { Length: > 0 } ? chapterMap.middle : TownMiddle);
                AddTiles(chapterMap?.ground ?? (!camp && (chapterMap == null || landscapeId == WindyTownMap) ? TownGround : null));
                AddTiles(FindLandScenery(chapterMap, camp)?.SecondGround);
                if (chapterMap != null)
                {
                    addresses.Add($"Map/cloud-{landscapeId}");
                    addresses.Add($"Map/cloud-{landscapeId}-2");
                }
                if (landscapeId == DaytimeSeaMap)
                    addresses.Add("Map/1003");
            }

            int artMapId = game?.ActiveChallenge?.artMapId ?? 0;
            if (artMapId != 0)
            {
                string stem = GetArenaLayout(artMapId).Stem;
                addresses.Add($"Map/{stem}_back");
                addresses.Add($"Map/{stem}_front");
                if (artMapId is 10011 or 10012)
                    addresses.Add("Map/tower_map1_light");
            }

            if (game?.Phase == Phase.Battle)
            {
                for (int i = 0; i < game.Run.enemies.Count; i++)
                    addresses.AddRange(ActorAnimationGraphic.EnemyAssetAddresses(game.EnemyModel(game.Run.enemies[i], i)));
            }
            else if (!camp && (game.HasJourneyChoice || game.HasWheel) && game.Run.eventKind != 12 &&
                game.CurrentJourneyModel() is JourneyModel model)
            {
                addresses.AddRange(ActorAnimationGraphic.EnemyAssetAddresses(model.sourceModelId));
                addresses.Add("Art/JourneyPropsAtlas");
                addresses.Add("Reference/" + model.art);
                addresses.Add("Art/" + model.art);
            }

            return addresses;

            // 将平铺图层使用的美术资源加入准备列表。
            void AddTiles(int[] ids)
            {
                if (ids == null) return;
                foreach (int id in ids)
                    addresses.Add($"Map/{id}");
            }
        }

        /// <summary>营地景物是否已准备就绪。</summary>
        private bool campSceneryReady;
        /// <summary>已经完成景物准备的营地地图。</summary>
        private ChapterMap readyCampMap;

        /// <summary>进入营地后释放当前场景不再需要的资源。</summary>
        /// <param name="game">当前使用的冒险逻辑实例。</param>
        internal void TrimForCamp(Adventure game)
        {
            var keep = new HashSet<string>(WorldAddresses(game), StringComparer.Ordinal);
            var retired = new HashSet<Texture>();
            foreach (int id in mapTextures.Keys.Where(id => !keep.Contains("Map/" + id)).ToArray())
            {
                retired.Add(mapTextures[id]);
                mapTextures.Remove(id);
            }
            foreach (string key in textures.Keys.Where(key =>
                         key.StartsWith("CombatEffects/", StringComparison.Ordinal) ||
                         (key.StartsWith("Map/", StringComparison.Ordinal) && !keep.Contains(key))).ToArray())
            {
                retired.Add(textures[key]);
                textures.Remove(key);
            }
            // Hidden terrain layers can still reference the previous chapter's texture.
            if (retired.Count != 0)
                foreach (var image in root.GetComponentsInChildren<RawImage>(true))
                    if (image.texture != null && retired.Contains(image.texture)) image.texture = null;
            GameAssets.ReleaseWorldAssetsExcept(keep);
        }

        /// <summary>检查营地地图的景物是否仍需准备。</summary>
        /// <param name="adventure">承载本局状态与规则的冒险实例。</param>
        internal bool NeedsCampScenery(Adventure adventure) =>
            GameAssets.StreamsAssets && adventure?.Phase == Phase.Camp &&
            (!campSceneryReady || readyCampMap != adventure.Map);

        /// <summary>异步准备并应用营地景物。</summary>
        /// <param name="adventure">承载本局状态与规则的冒险实例。</param>
        internal async Task PrepareCampSceneryAsync(Adventure adventure)
        {
            await PrepareAssetsAsync(adventure);
            readyCampMap = adventure.Map;
            campSceneryReady = true;
        }

        /// <summary>在营地景物就绪前显示占位背景。</summary>
        private void ShowCampSceneryPlaceholder()
        {
            map = null;
            landScenery = null;
            ConfigureOfflineScenery(null);
            backdrop.color = AdventureScreen.Tint(0x87B97D);
            sky.enabled = seaForeground.enabled = snowCloud.enabled = snowRidge.enabled = snowRoadside.enabled = snowForeground.enabled = false;
            foreach (var layer in new[] { clouds, far, middle, ground, secondGround })
                foreach (var tile in layer) tile.enabled = false;
        }

        /// <summary>应用指定陆地地图的美术配置。</summary>
        private void SetLandScenery()
        {
            landScenery = FindLandScenery(map, campView);
            foreach (var tile in secondGround) tile.enabled = false;

            bool snow = landScenery?.SnowDecorations == true;
            snowCloud.enabled = snow && snowCloud.texture != null;
            snowRidge.enabled = snow && snowRidge.texture != null;
            snowRoadside.enabled = snow && snowRoadside.texture != null;
            snowForeground.enabled = snow && snowForeground.texture != null;
        }

        /// <summary>根据视口和行进位置排列陆地景物。</summary>
        /// <param name="height">目标区域的高度。</param>
        /// <param name="width">目标区域的宽度。</param>
        private void LayoutLandScenery(float height, float width)
        {
            if (height <= 0 || width <= 0) return;

            // The terrain sprites use 100 pixels per unit with separate pivots per layer.
            var profile = landScenery;
            float scale = ChapterWorldScale(new Vector2(width, height));
            float origin = TrailFootY * height - profile.PlayerY * scale;
            float skyHeight = TextureHeight(map.sky) * scale;
            float skyBottom = origin + profile.SkyY * scale - profile.SkyPivot * skyHeight;
            sky.rectTransform.anchorMin = new Vector2(0, skyBottom / height);
            sky.rectTransform.anchorMax = new Vector2(1, Mathf.Max(1, (skyBottom + skyHeight) / height));

            float position = travel * width;
            float sceneryWidth = Mathf.Max(width, MapTileUnits * scale);
            float farPosition = position * Mathf.Abs(map.farSpeed) * .5f;
            float farHeight = TextureHeight(map.far) * scale;
            ScrollLayer(far, map.far, farPosition, origin + profile.FarY * scale + farHeight * .5f, sceneryWidth, farHeight);
            ScrollLayer(middle, map.middle, position, origin + profile.MiddleY * scale, sceneryWidth, TextureHeight(map.middle) * scale);

            const float groundWidthRatio = 906f / 1080f;
            float groundWidth = sceneryWidth * groundWidthRatio;
            float groundHeight = TextureHeight(map.ground) * scale;
            ScrollLayer(ground, map.ground, position, origin + profile.GroundY * scale + groundHeight * .5f, groundWidth, groundHeight);
            float upperHeight = TextureHeight(profile.SecondGround) * scale;
            ScrollLayer(secondGround, profile.SecondGround, position,
                origin + profile.SecondGroundY * scale + upperHeight * .5f, groundWidth, upperHeight);

            if (profile.SnowDecorations == true)
            {
                LayoutSnowStrip(snowCloud, width, height, scale, origin + profile.CloudY * scale,
                    MapTileUnits * 1.6f, position * .12f + time * Mathf.Abs(map.cloudSpeed) * scale);
                LayoutSnowStrip(snowRidge, width, height, scale, origin + (profile.RidgeY ?? 0f) * scale,
                    MapTileUnits * 1.8f, farPosition);
                LayoutSnowStrip(snowRoadside, width, height, scale, origin + (profile.RoadsideY ?? 0f) * scale,
                    MapTileUnits * 1.65f, position);
                LayoutSnowStrip(snowForeground, width, height, scale, origin + (profile.ForegroundY ?? 0f) * scale,
                    MapTileUnits * 1.45f, position * 1.08f);
            }
            else
                LayoutCloudTiles(width, false, origin + profile.CloudY * scale - height, 1 - profile.CloudPivot);
        }

        /// <summary>按纹理宽高比推算显示高度。</summary>
        /// <param name="ids">需要处理的配置或资源标识集合。</param>
        private float TextureHeight(int[] ids) =>
            ids is { Length: > 0 } && MapTexture(ids[0]) is Texture2D texture ? texture.height / 100f : 0;

        /// <summary>布局可横向滚动的雪景图层。</summary>
        /// <param name="layer">承载此次绘制的图层。</param>
        /// <param name="width">目标区域的宽度。</param>
        /// <param name="height">目标区域的高度。</param>
        /// <param name="scale">相对于基准大小的缩放。</param>
        /// <param name="baseline">计算变化前的基准。</param>
        /// <param name="repeatUnits">平铺重复使用的逻辑单位。</param>
        /// <param name="position">目标在本坐标系或序列中的位置。</param>
        private static void LayoutSnowStrip(RawImage layer, float width, float height, float scale,
            float baseline, float repeatUnits, float position)
        {
            if (!layer.enabled) return;
            float repeatWidth = repeatUnits * scale;
            float stripHeight = layer.texture.height * repeatWidth / layer.texture.width;
            var rect = layer.rectTransform;
            rect.sizeDelta = new Vector2(width, stripHeight);
            rect.anchoredPosition = new Vector2(0, baseline + stripHeight - height);
            layer.uvRect = new Rect(Mathf.Repeat(position / repeatWidth, 1), 0, width / repeatWidth, 1);
        }
    }
}
