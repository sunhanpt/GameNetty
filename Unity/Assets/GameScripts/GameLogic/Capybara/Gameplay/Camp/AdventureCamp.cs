using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        /// <summary>营地体力上限。</summary>
        public int StaminaLimit => CampBalance.StaminaLimit;
        /// <summary>当前进度是否开放营地商店。</summary>
        public bool CampShopUnlocked => Profile.highest > 1 || Profile.bestDay >= CampBalance.ShopUnlockDay;
        /// <summary>当前进度是否开放天赋培养。</summary>
        public bool CampTalentUnlocked => Profile.highest > 1 || Profile.bestDay >= CampBalance.TalentUnlockDay;
        /// <summary>宝箱入口是否已解锁。</summary>
        public bool CampChestsUnlocked => Profile.chestTabUnlocked || Profile.highest > CampBalance.ChestUnlockChapter || Profile.cleared.Contains(CampBalance.ChestUnlockChapter);
        /// <summary>是否显示伤害统计入口。</summary>
        public bool DamageStatisticsUnlocked => Profile.damageStatisticsUnlocked;
        /// <summary>营地是否有可用宝箱配置。</summary>
        public bool HasCampChests => Profile.inventory.Any(item => IsCampChest(item.id) && item.count > 0);
        /// <summary>判断指定的宝箱是否属于营地商店。</summary>
        /// <param name="id">目标条目的标识。</param>
        public bool IsCampChest(int id) => Array.IndexOf(CampBalance.ChestItemIds, id) >= 0;

        /// <summary>当前进度可选的章节。</summary>
        public IEnumerable<Chapter> Available => data.chapters.WhereKey(id => id <= Profile.highest);
        /// <summary>营地当前展示的章节。</summary>
        internal Chapter CampChapter
        {
            get
            {
                if (Profile.campChapter <= Profile.highest && data.chapters.ById(Profile.campChapter) is Chapter selected)
                    return selected;
                return data.chapters.ById(data.chapters.Keys.Last(id => id <= Profile.highest));
            }
        }
        /// <summary>检查当前进度与体力是否允许开始指定章节。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        internal bool CanStartChapter(Chapter chapter) => Run == null && chapter != null &&
            chapter.id <= Profile.highest && Profile.stamina >= chapter.stamina;

        /// <summary>切换营地当前选中的章节。</summary>
        /// <param name="chapterId">章节配置标识。</param>
        internal bool SelectCampChapter(int chapterId)
        {
            if (Run != null || chapterId > Profile.highest || !data.chapters.ContainsKey(chapterId)) return false;
            if (Profile.campChapter == chapterId) return true;
            Profile.campChapter = chapterId;
            Commit();
            return true;
        }

        /// <summary>当日活跃度上限。</summary>
        public int ActivityLimit => CampBalance.ActivityLimit;
        /// <summary>当前游戏日有效的活跃点数。</summary>
        public int ActivityPoints => Profile.activityDate == DayKey ? Profile.activityPoints : 0;
        /// <summary>活跃奖励的配置列表。</summary>
        public IEnumerable<ActivityReward> ActivityRewards => data.activity;
        /// <summary>检查该档活跃奖励是否已领取。</summary>
        /// <param name="reward">当前处理的奖励。</param>
        public bool ActivityClaimed(ActivityReward reward) => Profile.activityDate == DayKey && Profile.activityClaimed.Contains(reward.id);
        /// <summary>检查活跃点数与领取记录。</summary>
        /// <param name="reward">当前处理的奖励。</param>
        public bool CanClaimActivity(ActivityReward reward) => Run == null && ActivityPoints >= reward.threshold && !ActivityClaimed(reward);
        /// <summary>发放本档活跃奖励并登记领取记录。</summary>
        /// <param name="id">目标条目的标识。</param>
        public bool ClaimActivity(int id)
        {
            var reward = ActivityRewards.FirstOrDefault(x => x.id == id);
            if (reward == null || !CanClaimActivity(reward)) return false;
            Profile.activityClaimed.Add(id);
            foreach (var prize in reward.prizes) ApplyProfileReward(prize);
            Commit();
            return true;
        }

        /// <summary>把奖励计入玩家的长期资产。</summary>
        /// <param name="reward">当前处理的奖励。</param>
        private void ApplyProfileReward(Reward reward)
        {
            if (reward.id == 1) Profile.gold += reward.count;
            else if (reward.id == 9) Profile.stamina = Math.Min(StaminaLimit, Profile.stamina + reward.count);
            else AddReward(Profile.inventory, reward);
        }

        /// <summary>累计当日活跃点数。</summary>
        /// <param name="points">用于绘制的坐标点集合。</param>
        private void AddActivity(int points)
        {
            string day = DayKey;
            if (Profile.activityDate != day)
            {
                Profile.activityDate = day;
                Profile.activityPoints = 0;
                Profile.activityClaimed.Clear();
            }
            Profile.activityPoints = Math.Min(ActivityLimit, Profile.activityPoints + points);
        }

        /// <summary>判断每日状态是否需要重置的日期键。</summary>
        private string DayKey => localDate().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>下一个尚未领取的爬塔宝箱。</summary>
        public TowerChest NextTowerChest => data.towerChests.FirstOrDefault(chest => chest.tower > Profile.claimedRewardTowerId);
        /// <summary>玩家是否达到下个爬塔宝箱的领取条件。</summary>
        public bool CanClaimTowerChest => Run == null && NextTowerChest is TowerChest chest &&
            (Progress(1, 0)?.wins ?? 0) >= chest.floors;
        /// <summary>领取已达成条件的爬塔宝箱。</summary>
        /// <param name="tower">爬塔线路或奖励节点。</param>
        public bool ClaimTowerChest(int tower)
        {
            if (!CanClaimTowerChest || NextTowerChest.tower != tower) return false;
            ApplyProfileReward(NextTowerChest.reward);
            Profile.claimedRewardTowerId = tower;
            Commit();
            return true;
        }

        /// <summary>营地可展示的藏品目录。</summary>
        public IEnumerable<Relic> Relics => data.relics.OrderBy(x => x.kind).ThenBy(x => x.id);
        /// <summary>判断藏品是否已装备。</summary>
        /// <param name="relic">当前操作的藏品。</param>
        public bool IsEquipped(Relic relic) => (relic.kind == 1 ? Profile.mountId : Profile.artifactId) == relic.id;
        /// <summary>检查玩家是否持有指定藏品。</summary>
        /// <param name="relic">当前操作的藏品。</param>
        public bool Owns(Relic relic) => Profile.ownedRelics.Contains(relic.token);
        /// <summary>查询背包中指定道具的数量。</summary>
        /// <param name="id">目标条目的标识。</param>
        public int ItemCount(int id) => Profile.inventory.FirstOrDefault(r => r.id == id)?.count ?? 0;
        /// <summary>检查藏品能否放入当前装备槽。</summary>
        /// <param name="relic">当前操作的藏品。</param>
        public bool CanEquip(Relic relic) => Run == null && !IsEquipped(relic) && (Owns(relic) || ItemCount(relic.token) > 0);

        /// <summary>更新已装备的坐骑或神器。</summary>
        /// <param name="kind">决定本次处理分支的类别。</param>
        /// <param name="id">目标条目的标识。</param>
        public bool EquipRelic(int kind, int id)
        {
            var relic = Relics.FirstOrDefault(x => x.kind == kind && x.id == id);
            if (relic == null || !CanEquip(relic)) return false;
            if (!Owns(relic))
            {
                var item = Profile.inventory.First(r => r.id == relic.token);
                item.count--;
                if (item.count == 0) Profile.inventory.Remove(item);
                Profile.ownedRelics.Add(relic.token);
            }
            if (kind == 1) Profile.mountId = id;
            else Profile.artifactId = id;
            Commit();
            return true;
        }

        /// <summary>查询购买该藏品所需的价格。</summary>
        /// <param name="relic">当前操作的藏品。</param>
        public int RelicPrice(Relic relic) => relic.kind == 1 ? CampBalance.MountPrice : CampBalance.ArtifactPrice;
        /// <summary>检查藏品的持有状态与购买条件。</summary>
        /// <param name="relic">当前操作的藏品。</param>
        public bool CanBuyRelic(Relic relic) => Run == null && Profile.cleared.Contains(CampBalance.CompanionUnlockChapter) && !Owns(relic) &&
            ItemCount(relic.token) == 0 && Profile.gold >= RelicPrice(relic);
        /// <summary>扣除购买费用并把藏品加入收藏。</summary>
        /// <param name="kind">决定本次处理分支的类别。</param>
        /// <param name="id">目标条目的标识。</param>
        public bool BuyRelic(int kind, int id)
        {
            var relic = Relics.FirstOrDefault(x => x.kind == kind && x.id == id);
            if (relic == null || !CanBuyRelic(relic)) return false;
            Profile.gold -= RelicPrice(relic);
            Profile.ownedRelics.Add(relic.token);
            if (kind == 1) Profile.mountId = id;
            else Profile.artifactId = id;
            Commit();
            return true;
        }

        /// <summary>消耗升级费用并提升装备等级。</summary>
        public bool UpgradeGear()
        {
            if (Run != null || Profile.gearLevel >= data.gear.Length || Profile.gold < GearPrice) return false;
            Profile.gold -= GearPrice;
            AddLegacyEquipment(data.gear[Profile.gearLevel].id);
            Profile.gearLevel++;
            Commit();
            return true;
        }

        /// <summary>可招募或出战的宠物目录。</summary>
        public IReadOnlyList<Pet> Pets => data.pets;
        /// <summary>当前出战的宠物配置。</summary>
        public Pet ActivePet => data.pets.ById(Profile.petId);
        /// <summary>招募宠物所需的价格。</summary>
        public int PetRecruitPrice => CampBalance.PetRecruitPrice;
        /// <summary>当前宠物的伤害值。</summary>
        public int PetDamage
        {
            get
            {
                var pet = ActivePet;
                if (pet == null || !members.TryGetValue(pet.memberId, out var member)) return 0;
                var attributes = new Attributes();
                attributes.Add(member.attributes);
                return Math.Max(0, attributes.Stat("Attack"));
            }
        }

        /// <summary>检查当前宠物的出战条件。</summary>
        /// <param name="id">目标条目的标识。</param>
        public bool CanEquipPet(int id) => Run == null && Profile.cleared.Contains(CampBalance.CompanionUnlockChapter) &&
            Profile.petId != id && data.pets.ContainsKey(id) && (Profile.petId != 0 || Profile.gold >= PetRecruitPrice);

        /// <summary>设置出战宠物并处理对应消耗。</summary>
        /// <param name="id">目标条目的标识。</param>
        public bool EquipPet(int id)
        {
            if (!CanEquipPet(id)) return false;
            if (Profile.petId == 0)
            {
                Profile.gold -= PetRecruitPrice;
            }
            Profile.petId = id;
            Commit();
            return true;
        }

        /// <summary>锻造消耗的材料标识。</summary>
        public int ForgeMaterialId => CampBalance.ForgeMaterialId;
        /// <summary>一次锻造消耗的材料数量。</summary>
        public int ForgeMaterialCost => CampBalance.ForgeMaterialCost;
        /// <summary>允许达到的最高锻造等级。</summary>
        public int ForgeMaxLevel => CampBalance.ForgeMaxLevel;
        /// <summary>当前等级锻造一次所需的金币。</summary>
        public int ForgePrice => CampBalance.ForgeBasePrice * (Profile.forgeLevel + 1);
        /// <summary>背包中剩余的锻造材料。</summary>
        public int ForgeMaterialCount => ItemCount(ForgeMaterialId);
        /// <summary>当前资源与等级是否满足锻造条件。</summary>
        public bool CanForge => Run == null && Profile.wornEquipment.Any(id => id > 0) && Profile.forgeLevel < ForgeMaxLevel &&
            Profile.gold >= ForgePrice && ForgeMaterialCount >= ForgeMaterialCost;

        /// <summary>支付锻造消耗并推进锻造等级。</summary>
        public bool Forge()
        {
            if (!CanForge) return false;
            var stone = Profile.inventory.First(r => r.id == ForgeMaterialId);
            stone.count -= ForgeMaterialCost;
            if (stone.count == 0) Profile.inventory.Remove(stone);
            Profile.gold -= ForgePrice;
            Profile.forgeLevel++;
            Commit();
            return true;
        }

        /// <summary>下一次装备升级的金币价格。</summary>
        public int GearPrice => CampBalance.GearBasePrice * (Profile.gearLevel + 1);
        /// <summary>当前进度是否允许升级装备。</summary>
        public bool CanUpgradeGear => Profile.gearLevel < data.gear.Length;
        /// <summary>下一级装备的显示名称。</summary>
        public string NextGear => CanUpgradeGear ? data.gear[Profile.gearLevel].name : "";

        /// <summary>在营地将未满的体力恢复至上限并提交变更。</summary>
        public void RestAtCamp()
        {
            if (Run != null || Profile.stamina >= StaminaLimit) return;
            Profile.stamina = StaminaLimit;
            Commit();
        }

        /// <summary>汇总当前玩家的战斗属性。</summary>
        public Attributes Player()
        {
            var result = new Attributes();
            if (members.TryGetValue(1, out var hero)) result.Add(hero.attributes);
            if (data.campCatalog == null)
                foreach (var item in data.gear.Take(Profile.gearLevel)) result.Add(item.attributes);
            else
                foreach (int id in Profile.wornEquipment)
                    if (Equipment(id) is EquipmentItem worn) result.Add(worn.attributes);
            if (Profile.forgeLevel > 0) result.Add($"Attack={CampBalance.ForgeAttackPerLevel * Profile.forgeLevel}|HPMax={CampBalance.ForgeHpPerLevel * Profile.forgeLevel}");
            AddTalentBonuses(result);
            foreach (var relic in Relics.Where(IsEquipped)) result.Add(relic.attributes);
            if (Run == null) return result;
            foreach (var bonus in Run.eventAttributes) result.Add(bonus);
            foreach (var id in Run.skills)
            {
                var skill = skills.GetById(id);
                result.Add(skill.attributes);
                result.Add(skill.skillAttributes);
            }
            return result;
        }

        /// <summary>将道具标识解析为界面可显示的名称。</summary>
        /// <param name="id">目标条目的标识。</param>
        public string ItemName(int id) => data.items.ById(id)?.name ?? "道具 " + id;

        /// <summary>将同种道具的数量合并到奖励列表。</summary>
        /// <param name="inventory">本次读写的背包内容。</param>
        /// <param name="reward">当前处理的奖励。</param>
        private static void AddReward(List<Reward> inventory, Reward reward)
        {
            var existing = inventory.FirstOrDefault(item => item.id == reward.id);
            if (existing != null) existing.count += reward.count;
            else inventory.Add(new Reward { id = reward.id, count = reward.count });
        }
    }
}
