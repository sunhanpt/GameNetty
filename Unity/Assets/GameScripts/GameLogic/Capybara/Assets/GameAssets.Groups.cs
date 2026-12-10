using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using YooAsset;

namespace CapybaraRebuild
{
    public static partial class GameAssets
    {
        /// <summary>界面预制体和关联资源使用的预加载分组。</summary>
        public enum UiGroup { Camp, CampDetails, CampGear, Talent, Journey, Skills, Wheel, Result, Developer }

        /// <summary>根据资源地址判定所属界面组。编辑器分包和运行时预加载共用此规则，避免打开一个页面时拉入其他页面的美术。</summary>
        /// <param name="address">YooAsset 清单中的逻辑资源地址。</param>
        public static UiGroup GetUiGroup(string address)
        {
            string name = address.Substring(address.LastIndexOf('/') + 1);
            if (name.StartsWith("Talent", StringComparison.Ordinal) || name is "CampTalent" or "InputShield")
                return UiGroup.Talent;
            if (name.StartsWith("Shop", StringComparison.Ordinal) ||
                name.StartsWith("Equipment", StringComparison.Ordinal) || name.StartsWith("ChestReward", StringComparison.Ordinal))
                return UiGroup.CampGear;
            if (name.StartsWith("Wheel", StringComparison.Ordinal) || name.StartsWith("Fortune", StringComparison.Ordinal))
                return UiGroup.Wheel;
            if (name.StartsWith("LearnedSkill", StringComparison.Ordinal) || name.StartsWith("Skill", StringComparison.Ordinal))
                return UiGroup.Skills;
            if (name.StartsWith("AdventureReward", StringComparison.Ordinal))
                return UiGroup.Result;
            return name switch
            {
                "UiHost" or "Camp" or "CampMenu" or "PlayerHud" or "CampCurrencies" or "CampNavigation" or "CampShortcuts" or "CampTab" or
                "CampTabActive" or "CampUnlockNotice" or "World" or "WorldView" or "SeaRaft" or "Art" or "Rect" or
                "Panel" or "ListAction" or "ListLabel" or "ListRow" or "LoadError" or "SaveError" or "SaveRecovery" => UiGroup.Camp,
                "ChapterPicker" or "ChallengePicker" or "ChapterMilestones" or "ChapterSweep" or "ChapterStart" or
                "ChapterRewards" or "PlayerProfile" or "ChestInventory" => UiGroup.CampDetails,
                "CampDialogs" or "CampItems" or "CampPages" or "ChestRates" or "GearUtility" or
                "MountCatalog" or "MountCatalogRow" or "PurchasePreview" => UiGroup.CampGear,
                "AngelChoice" or "DemonChoice" or "ChestChoice" => UiGroup.Skills,
                "AdventureResult" or "AdventureVictoryAnimation" or "ChallengeResult" or "ResultReturn" or
                "DamageResultEntry" or "Victory" => UiGroup.Result,
                "GmPicker" => UiGroup.Developer,
                _ => UiGroup.Journey
            };
        }

        /// <summary>登录前准备配置索引，从中取得客户端参与登录校验的配置版本。</summary>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        public static Task PrepareCatalogAsync(Action<string> report = null) =>
            Retryable(ref catalogPreparation, () => PrepareConfigAsync(report, AdventureConfigIndex.IndexFile));

        /// <summary>准备进入冒险所需的配置资源。</summary>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        internal static Task PrepareAdventureConfigAsync(Action<string> report = null) =>
            Retryable(ref adventureConfigPreparation, () => PrepareConfigAsync(report,
                AdventureConfigIndex.GameplayFile, OfflineStopsFile, EventModelsFile));

        /// <summary>进入或恢复挑战前准备挑战正文，普通营地流程可以跳过这项加载。</summary>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        internal static Task PrepareChallengeConfigAsync(Action<string> report = null) =>
            Retryable(ref challengeConfigPreparation, () => PrepareConfigAsync(report, AdventureConfigIndex.ChallengesFile));

        /// <summary>按给定配置集合准备加载所需的文件。</summary>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        /// <param name="names">需要按名称处理的条目集合。</param>
        private static async Task PrepareConfigAsync(Action<string> report, params string[] names)
        {
            await EnsureInitializedAsync();
            var locations = names.Select(name => AdventureConfigRoot + name).ToArray();
            foreach (string location in locations)
            {
                if (!package.CheckLocationValid(location))
                    throw new InvalidOperationException($"YooAsset 清单缺少配置资源 {location}，请检查当前平台的资源版本。");
            }

            await PrepareLocationsAsync(locations, report);
        }

        /// <summary>准备一组界面资源并复用相同分组的加载任务。</summary>
        /// <param name="group">当前条目的分组。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        internal static Task PrepareUiAsync(UiGroup group, Action<string> report = null)
        {
            UiPreparations.TryGetValue(group, out Task task);
            UiPreparations[group] = Retryable(ref task, () => PrepareAddressesAsync(UiLocations(group), report));
            return task;
        }

        /// <summary>按清单标签枚举资源地址。</summary>
        /// <param name="tags">需要匹配的清单标签集合。</param>
        private static IEnumerable<string> TaggedAddresses(params string[] tags)
        {
            // The manifest is ready when PrepareAddressesAsync starts enumerating.
            foreach (var info in package.GetAssetInfos(tags))
                yield return info.Address;
        }

        /// <summary>收集指定界面组的资源地址。</summary>
        /// <param name="group">当前条目的分组。</param>
        private static IEnumerable<string> UiLocations(UiGroup group)
        {
            var locations = TaggedAddresses("ui")
                .Where(address => address.StartsWith("UI/", StringComparison.Ordinal) && GetUiGroup(address) == group);

            // 从给定标签的资源中筛选匹配目录前缀的地址。
            IEnumerable<string> InDirectory(string tag, string directory) => TaggedAddresses(tag)
                .Where(address => address.StartsWith(directory, StringComparison.Ordinal));

            var additional = group switch
            {
                UiGroup.Camp => InDirectory("actor", "SpineActors/Hero/").Concat(InDirectory("ui", "Reference/CampMenu/"))
                    .Concat(new[] { "Reference/Magic", "Reference/Town-sky-1", LandProfilesAddress,
                        "Reference/Hero", "Art/Hero", "Art/Pet", "Art/SeaCurrent", "Art/SeaDusk", "Art/SeaNight" }),
                UiGroup.CampGear => InDirectory("ui", "Reference/CampPages/"),
                UiGroup.Talent => InDirectory("ui", "Reference/CampTalent/"),
                UiGroup.Journey => InDirectory("audio", "Audio/").Concat(new[] { "Art/Camp", "Art/Chest", "Art/Spark", "Reference/Pill" }),
                UiGroup.Skills => InDirectory("ui", "Reference/SkillUI/Chrome/"),
                UiGroup.Wheel => InDirectory("ui", "Reference/FortuneWheel/"),
                UiGroup.Result => InDirectory("ui", "Reference/AdventureVictory/")
                    .Concat(InDirectory("actor", "SpineActors/JourneyVictory/")).Append("Reference/SkillUI/Chrome/LearnedBook"),
                _ => Array.Empty<string>()
            };
            return locations.Concat(additional);
        }

        /// <summary>创建营地后台下载器。高优先级覆盖当前地图和常用界面，低优先级补齐包内其余待下载资源；调用方负责启动。</summary>
        /// <param name="highPriority">true 只准备当前地图、旅程和常用界面；false 为整个包创建单并发下载器，补齐剩余资源。</param>
        /// <param name="camp">用于选择与当前营地相关的下载内容的冒险状态。</param>
        internal static ResourceDownloaderOperation CreateCampBackgroundDownload(bool highPriority, Adventure camp)
        {
            if (!highPriority)
                return package.CreateResourceDownloader(downloadingMaxNumber: 1, failedTryAgain: 2);

            var locations = WorldView.WorldAddresses(camp)
                .Concat(UiLocations(UiGroup.Journey))
                .Concat(UiLocations(UiGroup.Skills))
                .Concat(UiLocations(UiGroup.CampDetails))
                .Concat(UiLocations(UiGroup.CampGear))
                .Distinct(StringComparer.Ordinal).Where(package.CheckLocationValid).ToArray();
            return package.CreateBundleDownloader(locations, recursiveDownload: false, downloadingMaxNumber: 2, failedTryAgain: 2);
        }

        /// <summary>准备战斗展示依赖的资源。</summary>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        internal static Task PrepareBattleAsync(Action<string> report = null) =>
            Retryable(ref battlePreparation, () => PrepareAddressesAsync(BattleLocations(), report));

        /// <summary>收集当前战斗所需的资源地址。</summary>
        private static IEnumerable<string> BattleLocations() =>
            TaggedAddresses("actor", "effect").Where(address => address.StartsWith("Reference/CombatEffects/", StringComparison.Ordinal) ||
                    address.StartsWith("SpineActors/Fight/", StringComparison.Ordinal))
                .Concat(new[] { "Art/Boss", "Art/Slime", "Art/Wolf", "Art/KnifePortal", "Reference/Mage", "Reference/MageProjectile" });

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>准备调试关卡入口使用的资源。</summary>
        internal static Task PrepareGmAssetsAsync() =>
            PrepareAddressesAsync(TaggedAddresses("map", "enemy", "ui", "art", "actor", "effect", "audio"));
#endif
    }
}
