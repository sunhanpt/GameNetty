using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        public int StaminaLimit => CampBalance.StaminaLimit;
        public bool CampShopUnlocked => Profile.highest > 1 || Profile.bestDay >= CampBalance.ShopUnlockDay;
        public bool CampTalentUnlocked => Profile.highest > 1 || Profile.bestDay >= CampBalance.TalentUnlockDay;
        public bool CampChestsUnlocked => Profile.chestTabUnlocked || Profile.highest > CampBalance.ChestUnlockChapter || Profile.cleared.Contains(CampBalance.ChestUnlockChapter);
        public bool DamageStatisticsUnlocked => Profile.damageStatisticsUnlocked;
        public bool HasCampChests => Profile.inventory.Any(item => IsCampChest(item.id) && item.count > 0);
        public bool IsCampChest(int id) => Array.IndexOf(CampBalance.ChestItemIds, id) >= 0;

        public IEnumerable<Chapter> Available => data.chapters.WhereKey(id => id <= Profile.highest);
        internal Chapter CampChapter
        {
            get
            {
                if (Profile.campChapter <= Profile.highest && data.chapters.ById(Profile.campChapter) is Chapter selected)
                    return selected;
                return data.chapters.ById(data.chapters.Keys.Last(id => id <= Profile.highest));
            }
        }
        internal bool CanStartChapter(Chapter chapter) => Run == null && chapter != null &&
            chapter.id <= Profile.highest && Profile.stamina >= chapter.stamina;

        internal bool SelectCampChapter(int chapterId)
        {
            if (Run != null || chapterId > Profile.highest || !data.chapters.ContainsKey(chapterId)) return false;
            if (Profile.campChapter == chapterId) return true;
            Profile.campChapter = chapterId;
            Commit();
            return true;
        }

        public int ActivityLimit => CampBalance.ActivityLimit;
        public int ActivityPoints => Profile.activityDate == DayKey ? Profile.activityPoints : 0;
        public IEnumerable<ActivityReward> ActivityRewards => data.activity;
        public bool ActivityClaimed(ActivityReward reward) => Profile.activityDate == DayKey && Profile.activityClaimed.Contains(reward.id);
        public bool CanClaimActivity(ActivityReward reward) => Run == null && ActivityPoints >= reward.threshold && !ActivityClaimed(reward);
        public bool ClaimActivity(int id)
        {
            var reward = ActivityRewards.FirstOrDefault(x => x.id == id);
            if (reward == null || !CanClaimActivity(reward)) return false;
            Profile.activityClaimed.Add(id);
            foreach (var prize in reward.prizes) ApplyProfileReward(prize);
            Commit();
            return true;
        }

        private void ApplyProfileReward(Reward reward)
        {
            if (reward.id == 1) Profile.gold += reward.count;
            else if (reward.id == 9) Profile.stamina = Math.Min(StaminaLimit, Profile.stamina + reward.count);
            else AddReward(Profile.inventory, reward);
        }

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

        private string DayKey => localDate().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        public TowerChest NextTowerChest => data.towerChests.FirstOrDefault(chest => chest.tower > Profile.claimedRewardTowerId);
        public bool CanClaimTowerChest => Run == null && NextTowerChest is TowerChest chest &&
            (Progress(1, 0)?.wins ?? 0) >= chest.floors;
        public bool ClaimTowerChest(int tower)
        {
            if (!CanClaimTowerChest || NextTowerChest.tower != tower) return false;
            ApplyProfileReward(NextTowerChest.reward);
            Profile.claimedRewardTowerId = tower;
            Commit();
            return true;
        }

        public IEnumerable<Relic> Relics => data.relics.OrderBy(x => x.kind).ThenBy(x => x.id);
        public bool IsEquipped(Relic relic) => (relic.kind == 1 ? Profile.mountId : Profile.artifactId) == relic.id;
        public bool Owns(Relic relic) => Profile.ownedRelics.Contains(relic.token);
        public int ItemCount(int id) => Profile.inventory.FirstOrDefault(r => r.id == id)?.count ?? 0;
        public bool CanEquip(Relic relic) => Run == null && !IsEquipped(relic) && (Owns(relic) || ItemCount(relic.token) > 0);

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

        public int RelicPrice(Relic relic) => relic.kind == 1 ? CampBalance.MountPrice : CampBalance.ArtifactPrice;
        public bool CanBuyRelic(Relic relic) => Run == null && Profile.cleared.Contains(CampBalance.CompanionUnlockChapter) && !Owns(relic) &&
            ItemCount(relic.token) == 0 && Profile.gold >= RelicPrice(relic);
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

        public bool UpgradeGear()
        {
            if (Run != null || Profile.gearLevel >= data.gear.Length || Profile.gold < GearPrice) return false;
            Profile.gold -= GearPrice;
            AddLegacyEquipment(data.gear[Profile.gearLevel].id);
            Profile.gearLevel++;
            Commit();
            return true;
        }

        public IReadOnlyList<Pet> Pets => data.pets;
        public Pet ActivePet => data.pets.ById(Profile.petId);
        public int PetRecruitPrice => CampBalance.PetRecruitPrice;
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

        public bool CanEquipPet(int id) => Run == null && Profile.cleared.Contains(CampBalance.CompanionUnlockChapter) &&
            Profile.petId != id && data.pets.ContainsKey(id) && (Profile.petId != 0 || Profile.gold >= PetRecruitPrice);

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

        public int ForgeMaterialId => CampBalance.ForgeMaterialId;
        public int ForgeMaterialCost => CampBalance.ForgeMaterialCost;
        public int ForgeMaxLevel => CampBalance.ForgeMaxLevel;
        public int ForgePrice => CampBalance.ForgeBasePrice * (Profile.forgeLevel + 1);
        public int ForgeMaterialCount => ItemCount(ForgeMaterialId);
        public bool CanForge => Run == null && Profile.wornEquipment.Any(id => id > 0) && Profile.forgeLevel < ForgeMaxLevel &&
            Profile.gold >= ForgePrice && ForgeMaterialCount >= ForgeMaterialCost;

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

        public int GearPrice => CampBalance.GearBasePrice * (Profile.gearLevel + 1);
        public bool CanUpgradeGear => Profile.gearLevel < data.gear.Length;
        public string NextGear => CanUpgradeGear ? data.gear[Profile.gearLevel].name : "";

        public void RestAtCamp()
        {
            if (Run != null || Profile.stamina >= StaminaLimit) return;
            Profile.stamina = StaminaLimit;
            Commit();
        }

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

        public string ItemName(int id) => data.items.ById(id)?.name ?? "道具 " + id;

        private static void AddReward(List<Reward> inventory, Reward reward)
        {
            var existing = inventory.FirstOrDefault(item => item.id == reward.id);
            if (existing != null) existing.count += reward.count;
            else inventory.Add(new Reward { id = reward.id, count = reward.count });
        }
    }
}
