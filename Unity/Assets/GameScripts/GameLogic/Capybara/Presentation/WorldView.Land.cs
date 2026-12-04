using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    internal sealed partial class WorldView
    {
        [Serializable]
        private sealed class LandSceneryCatalog
        {
            public LandScenery[] maps = Array.Empty<LandScenery>();
        }

        [Serializable]
        private sealed class LandScenery
        {
            public int id = 0;
            public float playerY = 0, skyY = 0, skyPivot = 0, farY = 0, middleY = 0;
            public float groundY = 0, secondGroundY = 0, cloudY = 0, cloudPivot = .5f;
            public int[] secondGround = Array.Empty<int>();
            public float ridgeY = 0, roadsideY = 0, foregroundY = 0;
            public bool snowDecorations = false;
        }

        private const float MapTileUnits = 10.8f;
        private static LandSceneryCatalog landCatalog;
        private LandScenery landScenery;
        private readonly RawImage[] secondGround;
        private readonly RawImage snowCloud, snowRidge, snowRoadside, snowForeground;

        private static LandScenery FindLandScenery(ChapterMap chapterMap, bool camp)
        {
            if (landCatalog == null)
            {
                var data = GameAssets.Load<TextAsset>("Config/LandScenery");
                landCatalog = data != null ? JsonUtility.FromJson<LandSceneryCatalog>(data.text) : new LandSceneryCatalog();
            }

            return !camp && chapterMap?.hasArt == true && landCatalog.maps != null
                ? Array.Find(landCatalog.maps, profile => profile.id == chapterMap.id)
                : null;
        }

        internal static async Task PrepareAssetsAsync(Adventure game, Action<string> report = null)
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
                AddTiles(FindLandScenery(chapterMap, camp)?.secondGround);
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

            await GameAssets.PrepareAddressesAsync(addresses, report);

            void AddTiles(int[] ids)
            {
                if (ids == null) return;
                foreach (int id in ids)
                    addresses.Add($"Map/{id}");
            }
        }

        private bool campSceneryReady;
        private ChapterMap readyCampMap;

        internal bool NeedsCampScenery(Adventure adventure) =>
            GameAssets.StreamsAssets && adventure?.Phase == Phase.Camp &&
            (!campSceneryReady || readyCampMap != adventure.Map);

        internal async Task PrepareCampSceneryAsync(Adventure adventure)
        {
            await PrepareAssetsAsync(adventure);
            readyCampMap = adventure.Map;
            campSceneryReady = true;
        }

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

        private void SetLandScenery()
        {
            landScenery = FindLandScenery(map, campView);
            foreach (var tile in secondGround) tile.enabled = false;

            bool snow = landScenery?.snowDecorations == true;
            snowCloud.enabled = snow && snowCloud.texture != null;
            snowRidge.enabled = snow && snowRidge.texture != null;
            snowRoadside.enabled = snow && snowRoadside.texture != null;
            snowForeground.enabled = snow && snowForeground.texture != null;
        }

        private void LayoutLandScenery(float height, float width)
        {
            if (height <= 0 || width <= 0) return;

            // The terrain sprites use 100 pixels per unit with separate pivots per layer.
            var profile = landScenery;
            float scale = ChapterWorldScale(new Vector2(width, height));
            float origin = TrailFootY * height - profile.playerY * scale;
            float skyHeight = TextureHeight(map.sky) * scale;
            float skyBottom = origin + profile.skyY * scale - profile.skyPivot * skyHeight;
            sky.rectTransform.anchorMin = new Vector2(0, skyBottom / height);
            sky.rectTransform.anchorMax = new Vector2(1, Mathf.Max(1, (skyBottom + skyHeight) / height));

            float position = travel * width;
            float sceneryWidth = Mathf.Max(width, MapTileUnits * scale);
            float farPosition = position * Mathf.Abs(map.farSpeed) * .5f;
            float farHeight = TextureHeight(map.far) * scale;
            ScrollLayer(far, map.far, farPosition, origin + profile.farY * scale + farHeight * .5f, sceneryWidth, farHeight);
            ScrollLayer(middle, map.middle, position, origin + profile.middleY * scale, sceneryWidth, TextureHeight(map.middle) * scale);

            const float groundWidthRatio = 906f / 1080f;
            float groundWidth = sceneryWidth * groundWidthRatio;
            float groundHeight = TextureHeight(map.ground) * scale;
            ScrollLayer(ground, map.ground, position, origin + profile.groundY * scale + groundHeight * .5f, groundWidth, groundHeight);
            float upperHeight = TextureHeight(profile.secondGround) * scale;
            ScrollLayer(secondGround, profile.secondGround, position,
                origin + profile.secondGroundY * scale + upperHeight * .5f, groundWidth, upperHeight);

            if (profile.snowDecorations)
            {
                LayoutSnowStrip(snowCloud, width, height, scale, origin + profile.cloudY * scale,
                    MapTileUnits * 1.6f, position * .12f + time * Mathf.Abs(map.cloudSpeed) * scale);
                LayoutSnowStrip(snowRidge, width, height, scale, origin + profile.ridgeY * scale,
                    MapTileUnits * 1.8f, farPosition);
                LayoutSnowStrip(snowRoadside, width, height, scale, origin + profile.roadsideY * scale,
                    MapTileUnits * 1.65f, position);
                LayoutSnowStrip(snowForeground, width, height, scale, origin + profile.foregroundY * scale,
                    MapTileUnits * 1.45f, position * 1.08f);
            }
            else
                LayoutCloudTiles(width, false, origin + profile.cloudY * scale - height, 1 - profile.cloudPivot);
        }

        private float TextureHeight(int[] ids) =>
            ids is { Length: > 0 } && MapTexture(ids[0]) is Texture2D texture ? texture.height / 100f : 0;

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
