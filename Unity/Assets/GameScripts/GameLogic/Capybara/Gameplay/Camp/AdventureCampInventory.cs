using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CapybaraRebuild
{
    // The tab position is also the bit index in the camp overview protocol.
    /// <summary>营地导航当前展示的功能页面。</summary>
    public enum CampPage { Shop = 0, Equipment = 1, Adventure = 2, Talent = 3, Chests = 4 }

    public sealed partial class Adventure
    {
        /// <summary>营地当前选择的章节标识。</summary>
        public int CampChapterId => CampChapter.id;
        /// <summary>营地所选章节的历史最佳进度。</summary>
        public int CampBestStage => ChapterBestStage(CampChapter);
        /// <summary>主界面显示的角色阶位。</summary>
        public string HudRank => CurrentTalent?.name ?? TalentStages.LastOrDefault()?.name ?? "学徒-1阶";
        /// <summary>主界面根据角色属性换算的战力。</summary>
        public long HudPower
        {
            get
            {
                var stats = Player();
                return stats.Stat("HPMax") / 10L + 5L * (stats.Stat("Attack") + (long)stats.Stat("Defence"));
            }
        }

        /// <summary>判断营地页签是否受进度限制。</summary>
        /// <param name="page">当前展示的页面。</param>
        public bool CampTabLocked(CampPage page) => page switch
        {
            CampPage.Shop => !CampShopUnlocked,
            CampPage.Talent => !CampTalentUnlocked,
            CampPage.Chests => !CampChestsUnlocked,
            _ => false
        };

        /// <summary>计算营地页签的提醒状态。</summary>
        /// <param name="page">当前展示的页面。</param>
        public bool CampTabBadge(CampPage page) => page switch
        {
            CampPage.Shop => CampStock?.chests.Any(chest => ChestOffer(chest).currency == 0) == true,
            CampPage.Equipment => CanForge || BackpackEquipment.Any(),
            CampPage.Talent => CanTrainTalent,
            CampPage.Chests => HasCampChests,
            _ => false
        };
        /// <summary>将装备类型换算成穿戴槽位。</summary>
        /// <param name="id">目标条目的标识。</param>
        private int GearSlot(int id)
        {
            int slot = 1;
            foreach (int gearId in data.gear.Keys)
            {
                if (gearId == id) return slot;
                slot++;
            }
            return 0;
        }

        /// <summary>按标识查找营地装备的配置。</summary>
        private Dictionary<int,EquipmentItem> equipmentCatalog;
        /// <summary>各穿戴槽允许的装备类型。</summary>
        private static readonly int[] EquipmentSlotTypes={1,2,3,3,4,4};
        /// <summary>当前营地商店的商品与宝箱目录。</summary>
        internal CampCatalog CampStock=>data.campCatalog;
        /// <summary>宝石商店是否已解锁。</summary>
        internal bool CampGemShopUnlocked
        {
            get
            {
                var gate=CampStock?.gemShopUnlock;
                return gate!=null && (Profile.highest>gate.chapter || Profile.cleared.Contains(gate.chapter) ||
                    Profile.chapterProgress.Any(row=>row.chapter==gate.chapter && row.stage>=gate.stage));
            }
        }
        /// <summary>按标识查找装备定义。</summary>
        /// <param name="id">目标条目的标识。</param>
        internal EquipmentItem Equipment(int id)=>equipmentCatalog.TryGetValue(id,out var item)?item:null;

        /// <summary>为角色补齐穿戴槽位与初始装备。</summary>
        private void InitializeEquipment()
        {
            equipmentCatalog=(data.campCatalog?.equipment??Array.Empty<EquipmentItem>()).ToDictionary(item=>item.id);
            Profile.equipmentChestProgress??=new List<EquipmentChestProgress>();
            if(Profile.wornEquipment==null || Profile.wornEquipment.Length==0)
            {
                Profile.wornEquipment=new int[EquipmentSlotTypes.Length];
                foreach(var gear in data.gear.Take(Profile.gearLevel)) AddLegacyEquipment(gear.id);
            }
            else if(Profile.wornEquipment.Length!=EquipmentSlotTypes.Length)
            {
                var old=Profile.wornEquipment;
                Array.Resize(ref old,EquipmentSlotTypes.Length);
                Profile.wornEquipment=old;
            }
        }

        /// <summary>将旧存档的装备数据并入当前背包。</summary>
        /// <param name="id">目标条目的标识。</param>
        private void AddLegacyEquipment(int id)
        {
            int type=Equipment(id)?.type??GearSlot(id);
            int slot=Array.IndexOf(EquipmentSlotTypes,type);
            if(slot<0) return;
            if(ItemCount(id)==0) AddReward(Profile.inventory,new Reward{id=id,count=1});
            if(Profile.wornEquipment[slot]==0) Profile.wornEquipment[slot]=id;
        }

        /// <summary>查询可用于换装的库存数量。</summary>
        /// <param name="id">目标条目的标识。</param>
        internal int BackpackCount(int id)=>Math.Max(0,ItemCount(id)-Profile.wornEquipment.Count(worn=>worn==id));
        /// <summary>背包中可用于展示与换装的装备。</summary>
        internal IEnumerable<EquipmentItem> BackpackEquipment=>Profile.inventory.Where(row=>BackpackCount(row.id)>0)
            .Select(row=>Equipment(row.id)).Where(item=>item!=null);

        /// <summary>在背包和穿戴槽位之间转移装备。</summary>
        /// <param name="slot">装备、角色或界面元素的槽位。</param>
        /// <param name="id">目标条目的标识。</param>
        internal bool ChangeEquipment(int slot,int id)
        {
            if(Run!=null || slot<0 || slot>=Profile.wornEquipment.Length || Profile.wornEquipment[slot]==id) return false;
            if(id!=0 && (Equipment(id)?.type!=EquipmentSlotTypes[slot] || BackpackCount(id)==0)) return false;
            Profile.wornEquipment[slot]=id;
            Commit();
            return true;
        }

        /// <summary>检查装备类型是否适配指定槽位。</summary>
        /// <param name="slot">装备、角色或界面元素的槽位。</param>
        /// <param name="item">当前处理的物品或配置条目。</param>
        internal static bool FitsEquipmentSlot(int slot,EquipmentItem item)=>EquipmentSlotTypes[slot]==item.type;

        /// <summary>计算本次开箱的价格与次数。</summary>
        /// <param name="chest">当前宝箱的配置或进度。</param>
        internal (int currency,int cost,int draws) ChestOffer(EquipmentChest chest)
        {
            var progress=ChestDraws(chest);
            int remaining=chest.limitTimes-(progress?.draws??0);
            if(remaining<=0) return (chest.priceId,chest.singlePrice,0);
            if(chest.freeTimes>0 && (progress?.freeDay!=Today || progress.freeUses<chest.freeTimes)) return (0,0,1);
            int keys=ItemCount(chest.priceId);
            if(chest.tenPrice>0 && keys>=chest.tenPrice && remaining>=10) return (chest.priceId,chest.tenPrice,10);
            if(keys<chest.singlePrice && chest.singlePriceOrigin>0) return (2,chest.singlePriceOrigin,1);
            if(chest.quickDraw>0 && keys>=chest.singlePrice)
            {
                int draws=Math.Min(Math.Min(keys/chest.singlePrice,9),remaining);
                return (chest.priceId,draws*chest.singlePrice,draws);
            }
            return (chest.priceId,chest.singlePrice,1);
        }

        /// <summary>用于每日次数重置的游戏日期。</summary>
        private string Today=>localDate().ToString("yyyyMMdd",CultureInfo.InvariantCulture);
        /// <summary>查询该宝箱累计抽取次数。</summary>
        /// <param name="chest">当前宝箱的配置或进度。</param>
        private EquipmentChestProgress ChestDraws(EquipmentChest chest)=>Profile.equipmentChestProgress.FirstOrDefault(row=>row.id==chest.id);

        /// <summary>按当前档案重算货币、价格和抽取次数，与客户端确认的报价一致后才扣费并生成奖励。</summary>
        /// <param name="chest">当前宝箱的配置或进度。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        /// <param name="expected">用于校验的预期值。</param>
        internal Reward[] OpenEquipmentChest(EquipmentChest chest,int seed,(int currency,int cost,int draws) expected)
        {
            var actual=ChestOffer(chest);
            if(Run!=null || !CampShopUnlocked || actual!=expected || actual.draws==0 ||
               (actual.cost>0 && ItemCount(actual.currency)<actual.cost)) return Array.Empty<Reward>();

            var progress=ChestDraws(chest)??new EquipmentChestProgress{id=chest.id};
            var random=new Random(seed);
            var rewards=new List<Reward>();
            for(int draw=0;draw<actual.draws;draw++)
            {
                int index=progress.draws+draw;
                int pool=index<chest.first.Length?chest.first[index]:WeightedReward(chest.rates,random,false)?.id??0;
                var choices=CampStock.pools.FirstOrDefault(row=>row.id==pool)?.rewards;
                var item=choices==null?null:WeightedReward(choices,random,true);
                if(item==null) return Array.Empty<Reward>();
                AddReward(rewards,item);
            }
            if(chest.gold>0) AddReward(rewards,new Reward{id=1,count=chest.gold*actual.draws});
            if(actual.cost>0)
            {
                var currency=Profile.inventory.First(row=>row.id==actual.currency);
                currency.count-=actual.cost;
                if(currency.count==0) Profile.inventory.Remove(currency);
            }
            if(actual.currency==0)
            {
                if(progress.freeDay!=Today) progress.freeUses=0;
                progress.freeDay=Today;
                progress.freeUses++;
            }
            if(!Profile.equipmentChestProgress.Contains(progress)) Profile.equipmentChestProgress.Add(progress);
            progress.draws+=actual.draws;
            foreach(var reward in rewards)
            {
                if(reward.id==1) Profile.gold+=reward.count;
                else AddReward(Profile.inventory,reward);
            }
            Commit();
            return rewards.ToArray();
        }

        /// <summary>按配置权重从奖池中选取奖励。</summary>
        /// <param name="values">参与计算的一组值。</param>
        /// <param name="random">本次结算共用的随机源。</param>
        /// <param name="pool">本次随机抽取的候选池。</param>
        private static Reward WeightedReward(Reward[] values,Random random,bool pool)
        {
            int total=values.Sum(value=>pool?value.rate:value.count);
            if(total<=0) return null;
            int roll=random.Next(total);
            foreach(var value in values)
            {
                roll-=pool?value.rate:value.count;
                if(roll<0) return value;
            }
            return null;
        }
    }
}
