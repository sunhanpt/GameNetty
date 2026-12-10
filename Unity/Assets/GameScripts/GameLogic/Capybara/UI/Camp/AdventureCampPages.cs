using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    public sealed partial class AdventureScreen
    {
        /// <summary>穿戴槽的显示名称。</summary>
        private static readonly string[] SlotLabels={"武器","护甲","戒指","戒指","饰品","饰品"};
        /// <summary>与穿戴槽顺序对应的图标。</summary>
        private static readonly string[] SlotIcons={"weapon","cloth","ring","ring","accessory","accessory"};
        /// <summary>当前营地商店实例，切换主页面时随父页面释放。</summary>
        private ShopView shopView;
        /// <summary>当前商店分类。</summary>
        private ShopCategory shopCategory;
        /// <summary>当前浏览的章节礼包位置。</summary>
        private int chapterPackIndex=-1;
        /// <summary>是否按装备类型展示背包。</summary>
        private bool sortEquipmentByType;

        /// <summary>展示装备商店的分类与商品。</summary>
        private void DrawEquipmentShop()
        {
            shopView = ui.MountContent(ViewPrefab(AdventureViewId.Shop), overlay).GetComponent<ShopView>();
            BindShop();
            StartCoroutine(RestoreScroll(shopView.Goods, ui.TrackScroll(shopView.Goods)));
        }

        /// <summary>绑定分类和钱包，根据当前的权威配置填充该分类的动态商品行。</summary>
        private void BindShop()
        {
            shopView.Bind(shopCategory, game.CampGemShopUnlocked, OutputWidth / portrait.sizeDelta.x, OpenCampProfile, SwitchShop);
            shopView.SetBalances($"{game.Profile.stamina}/{game.StaminaLimit}", game.ItemCount(2), game.Profile.gold);
            shopView.RenderCatalog(game, widgets, shopCategory, chapterPackIndex, SwitchChapterPack,
                label => ShowPageDialog(() => DrawPurchasePreview(label)),
                (label, chest) => ShowPageDialog(() => DrawChestRates(label, chest)), OpenShopChest);
        }

        /// <summary>只重绑商品行，保留分类、钱包和原滚动位置。</summary>
        /// <param name="index">章节礼包数组中的索引。</param>
        private void SwitchChapterPack(int index)
        {
            float position = shopView.Goods.verticalNormalizedPosition;
            chapterPackIndex = index;
            BindShop();
            StartCoroutine(RestoreScroll(shopView.Goods, position));
        }

        /// <summary>切换当前商店分类。</summary>
        /// <param name="category">当前选择的分类。</param>
        private void SwitchShop(ShopCategory category)
        {
            if(shopCategory==category) return;
            shopCategory = category;
            ui.ClearNavigation();
            BindShop();
            StartCoroutine(RestoreScroll(shopView.Goods, 1));
        }

        /// <summary>提交指定次数的开箱操作并展示结果。</summary>
        /// <param name="chest">当前宝箱的配置或进度。</param>
        /// <param name="offer">本轮候选项的配置。</param>
        private void OpenShopChest(EquipmentChest chest,(int currency,int cost,int draws) offer)
        {
            Change(new AdventureCommand(JourneyAction.OpenShopChest,chest.id,currency:offer.currency,cost:offer.cost,draws:offer.draws),
                true,result=>{Refresh(true);ShowPageDialog(()=>DrawChestRewards(result.rewards,chest));});
        }

        /// <summary>展示宝箱奖池及其概率。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="chest">当前宝箱的配置或进度。</param>
        private void DrawChestRates(string name,EquipmentChest chest)
        {
            var panel=PageDialog(AdventureViewId.ChestRates,name);
            var list=MountList(panel, "CampPages/DrawChestRates/list");
            LabelRow(list,"常规掉落概率");
            foreach(var rate in chest.rates)
            {
                string label=rate.id switch { 1=>"普通装备",2=>"优秀装备",3=>"稀有装备",4=>"史诗装备",5=>"传说装备",_=>"强化材料" };
                LabelRow(list,$"{label}   {rate.count/100f:0.##}%");
            }
        }

        /// <summary>展示购买前的价格与奖励预览。</summary>
        /// <param name="label">显示标签或文字控件。</param>
        private void DrawPurchasePreview(string label)
        {
            var panel=PageDialog(AdventureViewId.PurchasePreview,"商品预览");
            MountText(panel, "CampPages/DrawPurchasePreview/Text", value: label);
            MountText(panel, "CampPages/DrawPurchasePreview/当前离线，无法完成购买");
        }

        /// <summary>更新已穿戴装备与背包界面。</summary>
        private void DrawEquipmentPage()
        {
            var page=ui.MountContent(ViewPrefab(AdventureViewId.Equipment), overlay);
            page.name="Original equipment layout";
            MountSprite(page, "CampPages/DrawEquipmentPage/img_bg_bottom", viewportScale: true);
            MountSprite(page, "CampPages/DrawEquipmentPage/img_bg_top");
            MountSprite(page, "CampPages/DrawEquipmentPage/box_shadow").color=new Color(1,1,1,.65f);
            var hero=MountPart(page, "CampPages/DrawEquipmentPage/Equipment hero");
            var preview=hero.GetComponent<ActorAnimationGraphic>();
            if(preview.Load("Hero")) heroPreview=preview;

            var slots=InstantiateUi("Widgets/EquipmentSlots",page);
            for(int i=0;i<SlotLabels.Length;i++)
            {
                int slot=i;
                var item=game.Equipment(game.Profile.wornEquipment[i]);
                var card=DrawGearTile(UiChild(slots,"Slot "+(i+1)),item,"equip_type_icon_"+SlotIcons[i],()=>OpenEquipmentSlot(slot));
                card.name="Equipment slot "+(i+1);
                var forgeLevel=UiChild(card,"Forge level").GetComponent<Text>();
                forgeLevel.gameObject.SetActive(item!=null && game.Profile.forgeLevel>0);
                forgeLevel.text="+"+game.Profile.forgeLevel;
            }

            var stats=game.Player();
            var attributes=InstantiateUi("Widgets/EquipmentAttributes",page);
            UiChild(attributes,"Heart/Value").GetComponent<Text>().text=stats.Stat("HPMax").ToString();
            UiChild(attributes,"Attack/Value").GetComponent<Text>().text=stats.Stat("Attack").ToString();
            UiChild(attributes,"Defence/Value").GetComponent<Text>().text=stats.Stat("Defence").ToString();

            MountSprite(page, "CampPages/DrawEquipmentPage/icon_bg_frame", viewportScale: true);
            var shortcuts=InstantiateUi("Widgets/EquipmentShortcuts",page);
            UiChild(shortcuts,"Pets/Button").GetComponent<Button>().onClick.AddListener(()=>ShowPageDialog(()=>DrawGearUtility(0)));
            UiChild(shortcuts,"Mounts/Button").GetComponent<Button>().onClick.AddListener(()=>ShowPageDialog(()=>DrawMountCatalog()));
            UiChild(shortcuts,"Artifact/Button").GetComponent<Button>().onClick.AddListener(()=>ShowPageDialog(()=>DrawGearUtility(2)));

            MountSprite(page, "CampPages/DrawEquipmentPage/equip_title_bg", viewportScale: true);
            MountText(page, "CampPages/DrawEquipmentPage/装备背包");
            var sort=MountSprite(page, "CampPages/DrawEquipmentPage/btn_blue", viewportScale: true);
            sort.name="Sort equipment";
            BindButton(sort,()=>{sortEquipmentByType=!sortEquipmentByType;Refresh();});
            MountText(sort.rectTransform, "CampPages/DrawEquipmentPage/排序");
            var materials=MountSprite(page, "CampPages/DrawEquipmentPage/btn_yellow", viewportScale: true);
            BindButton(materials,()=>ShowPageDialog(DrawCampItems));
            MountText(materials.rectTransform, "CampPages/DrawEquipmentPage/道具");

            var list=MountList(page, "CampPages/DrawEquipmentPage/list");
            DrawEquipmentInventory(list,game.BackpackEquipment.ToArray(),null);
        }

        /// <summary>绑定单个装备格的物品与点击操作。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="item">当前处理的物品或配置条目。</param>
        /// <param name="emptyIcon">内容为空时使用的替代图标。</param>
        /// <param name="clicked">点击后执行的回调。</param>
        private RectTransform DrawGearTile(RectTransform parent,EquipmentItem item,string emptyIcon,Action clicked)
        {
            var tile=InstantiateUi("Widgets/EquipmentTile",parent);
            var frame=UiChild(tile,"Frame").GetComponent<Image>();
            if(item!=null) SetUiSprite(frame,"Reference/CampPages/item_frame_"+Mathf.Clamp(item.quality,1,7));
            frame.raycastTarget=clicked!=null;
            var button=frame.GetComponent<Button>();
            button.enabled=clicked!=null;
            if(clicked!=null) button.onClick.AddListener(()=>clicked());
            var empty=UiChild(tile,"Empty icon").GetComponent<Image>();
            empty.gameObject.SetActive(item==null && emptyIcon!=null);
            if(empty.gameObject.activeSelf) SetUiSprite(empty,"Reference/CampPages/"+emptyIcon);
            var itemImage=UiChild(tile,"Item icon").GetComponent<Image>();
            itemImage.gameObject.SetActive(item!=null);
            if(item!=null) SetUiSprite(itemImage,"Reference/CampPages/"+item.icon);
            return tile;
        }

        /// <summary>按当前排序展示背包装备。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        /// <param name="items">参与选择或展示的候选集合。</param>
        /// <param name="slot">装备、角色或界面元素的槽位。</param>
        private void DrawEquipmentInventory(RectTransform list,EquipmentItem[] items,int? slot)
        {
            var ordered=(sortEquipmentByType?items.OrderBy(item=>item.type).ThenByDescending(item=>item.quality):
                items.OrderByDescending(item=>item.quality).ThenBy(item=>item.type)).ThenBy(item=>item.id).ToArray();
            int start=0;
            do
            {
                var row=InstantiateUi("Widgets/EquipmentInventoryRow",list);
                for(int index=0;index<row.childCount;index++)
                {
                    var item=start+index<ordered.Length?ordered[start+index]:null;
                    var tile=DrawGearTile((RectTransform)row.GetChild(index),item,null,
                        item==null?null:()=>OpenGearDetails(item,slot,false));
                    if(item==null) continue;
                    tile.name="Backpack equipment "+item.id;
                    int amount=game.BackpackCount(item.id);
                    var quantity=UiChild(tile,"Quantity").GetComponent<Text>();
                    quantity.gameObject.SetActive(amount>1);
                    quantity.text="×"+amount;
                }
                start+=row.childCount;
            }
            while(start<ordered.Length);
        }

        /// <summary>显示指定穿戴槽位的候选装备。</summary>
        /// <param name="slot">装备、角色或界面元素的槽位。</param>
        private void OpenEquipmentSlot(int slot)
        {
            var item=game.Equipment(game.Profile.wornEquipment[slot]);
            if(item!=null) OpenGearDetails(item,slot,true);
            else ShowPageDialog(()=>DrawSlotCandidates(slot));
        }

        /// <summary>列出与当前槽位兼容的装备。</summary>
        /// <param name="slot">装备、角色或界面元素的槽位。</param>
        private void DrawSlotCandidates(int slot)
        {
            var panel=PageDialog(AdventureViewId.EquipmentSlot,SlotLabels[slot]);
            var candidates=game.BackpackEquipment.Where(item=>Adventure.FitsEquipmentSlot(slot,item)).ToArray();
            if(candidates.Length==0)
            {
                MountText(panel, "CampPages/DrawSlotCandidates/背包中暂无可穿戴装备");
                MountButton(panel, "CampPages/DrawSlotCandidates/btn_yellow", action: OpenCampShop, enabled: true, viewportScale: true);
            }
            else DrawEquipmentInventory(MountList(panel, "CampPages/DrawSlotCandidates/List"),candidates,slot);
        }

        /// <summary>响应一次选择装备的输入。仅计量此次打开；后续快照重绘不会增加打开次数。</summary>
        /// <param name="item">选中装备的配置。</param>
        /// <param name="slot">已选穿戴槽的下标；从背包进入时可为空。</param>
        /// <param name="equipped">是否从已穿戴的槽位直接打开。</param>
        private void OpenGearDetails(EquipmentItem item, int? slot, bool equipped)
        {
            var sample = UiPerformance.Begin();
            // 保存详情绘制入口，路由恢复时从最新存档读取数值。
            void Draw() => DrawGearDetails(item, slot, equipped);
            if (equipped) ui.Navigate(Draw);
            else ui.PushRoute(Draw);
            UiPerformance.Opened(AdventureViewId.EquipmentDetails, sample, sample);
        }

        /// <summary>展示选中装备的属性与操作。</summary>
        /// <param name="item">当前处理的物品或配置条目。</param>
        /// <param name="selectedSlot">当前选中的槽位。</param>
        /// <param name="equipped">是否处于已装备状态。</param>
        private void DrawGearDetails(EquipmentItem item,int? selectedSlot,bool equipped)
        {
            var window = OpenPageDialog(AdventureViewId.EquipmentDetails, ui.PopRoute);
            var view = window.GetComponent<EquipmentDetailsView>();
            var attributes = new Attributes();
            attributes.Add(item.attributes);
            string stats = $"生命 +{attributes.Stat("HPMax")}   攻击 +{attributes.Stat("Attack")}   防御 +{attributes.Stat("Defence")}";
            int slot;
            if (selectedSlot.HasValue) slot = selectedSlot.Value;
            else
            {
                var slots = Enumerable.Range(0, SlotLabels.Length).Where(i => Adventure.FitsEquipmentSlot(i, item)).ToArray();
                slot = slots.Where(i => game.Profile.wornEquipment[i] == 0).DefaultIfEmpty(slots[0]).First();
            }
            view.Bind(item.name, stats, GameAssets.Load<Sprite>("Reference/CampPages/item_frame_" + Mathf.Clamp(item.quality, 1, 7)),
                GameAssets.Load<Sprite>("Reference/CampPages/" + item.icon), equipped, game.Profile.wornEquipment[slot] == 0 ? "穿戴" : "替换",
                game.ForgePrice, $"强化石 {game.ForgeMaterialCount}/{game.ForgeMaterialCost}", game.CanForge, OutputWidth / portrait.sizeDelta.x,
                ui.PopRoute, () => ApplyEquipment(slot, equipped ? 0 : item.id), () => Change(JourneyAction.Forge));
        }

        /// <summary>提交换装选择并刷新对应栏位。</summary>
        /// <param name="slot">装备、角色或界面元素的槽位。</param>
        /// <param name="id">目标条目的标识。</param>
        private void ApplyEquipment(int slot,int id)
        {
            Change(JourneyAction.ChangeEquipment,id,slot,onSuccess:_=>{ui.ClearNavigation();Refresh(true);});
        }

        /// <summary>显示营地持有的物品。</summary>
        private void DrawCampItems()
        {
            var panel=PageDialog(AdventureViewId.CampItems,"道具");
            var list=MountList(panel, "CampPages/DrawCampItems/list");
            foreach(var item in game.Profile.inventory.Where(item=>game.Equipment(item.id)==null).OrderBy(item=>item.id))
                LabelRow(list,$"{game.ItemName(item.id)}   ×{item.count}");
            if(list.childCount==0) LabelRow(list,"暂无道具");
        }

        /// <summary>显示装备相关的辅助操作。</summary>
        /// <param name="kind">决定本次处理分支的类别。</param>
        private void DrawGearUtility(int kind)
        {
            var panel=PageDialog(AdventureViewId.GearUtility,kind==0?"宠物":"神器");
            var list=MountList(panel, "CampPages/DrawGearUtility/list");
            if(kind==0)
            {
                foreach(var pet in game.Pets)
                {
                    bool active=game.Profile.petId==pet.id;
                    ListButton(list,pet.name+(active?" · 出战中":""),()=>Change(JourneyAction.EquipPet,pet.id,preserveScroll:true),
                        game.CanEquipPet(pet.id));
                }
                return;
            }
            foreach(var relic in game.Relics.Where(item=>item.kind==kind))
            {
                bool equip=game.CanEquip(relic), buy=game.CanBuyRelic(relic);
                string state=game.IsEquipped(relic)?"已装备":equip?"可装备":buy?$"{game.RelicPrice(relic)} 金币":"未解锁";
                ListButton(list,$"{relic.name} · {state}",()=>Change(equip?JourneyAction.EquipRelic:JourneyAction.BuyRelic,relic.id,kind,preserveScroll:true),equip||buy);
            }
        }

        /// <summary>打开营地页面内的详情弹窗。</summary>
        /// <param name="draw">在指定容器中绑定或绘制内容的委托。</param>
        private void ShowPageDialog(Action draw)
        {
            ui.Navigate(draw);
        }

        /// <summary>构建当前页面使用的弹窗内容区域。</summary>
        /// <param name="prefab">需要实例化的预制体。</param>
        /// <param name="title">页面或条目的标题。</param>
        private RectTransform PageDialog(AdventureViewId prefab,string title)
        {
            var panel=Modal(prefab, ui.PopRoute);
            MountSprite(panel, "CampPages/PageDialog/title_yellow", viewportScale: true);
            MountText(panel, "CampPages/PageDialog/Title", value: title);
            MountButton(panel, "CampPages/PageDialog/btn_blue", action: ui.PopRoute, enabled: true, viewportScale: true);
            return panel;
        }

        /// <summary>在页面内展示一行条目。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="height">目标区域的高度。</param>
        internal static RectTransform PageRow(RectTransform parent,int height)
        {
            var row=MountPart(parent, "CampPages/PageRow/Content row");
            row.GetComponent<LayoutElement>().preferredHeight=height*ReferenceWidth/(float)OutputWidth;
            return row;
        }

    }
}
