using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static CapybaraRebuild.AdventureScreen;

namespace CapybaraRebuild
{
    public sealed partial class ShopView
    {
        /// <summary>当前绑定的只读模型和共享控件工厂，重绑时一起更换。</summary>
        private Adventure game;
        /// <summary>从 Parts Prefab 实例化动态商品控件的场景工具。</summary>
        private UiPrefabWidgets widgets;
        /// <summary>当前分类与该分类下选中的章节礼包索引，-1 表示最新礼包。</summary>
        private ShopCategory shopCategory;
        /// <summary>当前绘制的礼包索引。</summary>
        private int chapterPackIndex;
        /// <summary>切换礼包、打开商品说明和奖池说明的界面意图。</summary>
        private Action<int> changePack;
        /// <summary>展示商品说明的意图。</summary>
        private Action<string> preview;
        /// <summary>展示指定宝箱奖池的意图。</summary>
        private Action<string,EquipmentChest> showRates;
        /// <summary>提交当前宝箱报价的意图，由会话执行命令。</summary>
        private Action<EquipmentChest,(int currency,int cost,int draws)> purchase;

        /// <summary>用当前快照重绑商品列表，先停用旧行避免帧末销毁前重复接收点击。</summary>
        /// <param name="model">当前已提交的营地读取模型。</param>
        /// <param name="factory">场景提供的共享部件绑定工具。</param>
        /// <param name="category">当前展示的商品分类。</param>
        /// <param name="packIndex">礼包索引，-1 取最后一个已解锁礼包。</param>
        /// <param name="onPack">翻页时传入目标索引。</param>
        /// <param name="onPreview">点击商品时显示预览。</param>
        /// <param name="onRates">点击问号时显示宝箱奖池。</param>
        /// <param name="onPurchase">确认开箱时传递本次报价。</param>
        internal void RenderCatalog(Adventure model, UiPrefabWidgets factory, ShopCategory category, int packIndex,
            Action<int> onPack, Action<string> onPreview, Action<string,EquipmentChest> onRates,
            Action<EquipmentChest,(int currency,int cost,int draws)> onPurchase)
        {
            game = model;
            widgets = factory;
            shopCategory = category;
            chapterPackIndex = packIndex;
            changePack = onPack;
            preview = onPreview;
            showRates = onRates;
            purchase = onPurchase;
            var list = Goods.content;
            if(shopCategory==ShopCategory.Equipment) DrawShopChests(list);
            else
            {
                string banner=shopCategory==ShopCategory.Recharge?"banner_diamond":"banner_daily_gift";
                var heading=PageRow(list,356);
                widgets.MountSprite(heading, "CampPages/DrawEquipmentShop/PageArt", sprite: "Reference/CampPages/" + (banner));
                MountText(heading, "CampPages/DrawEquipmentShop/Title", value: ShopView.CategoryLabel(shopCategory));
                DrawShopCatalog(list);
            }

        }

        /// <summary>展示当前商店页的宝箱列表。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        private void DrawShopChests(RectTransform list)
        {
            DrawShopChapterPacks(list);
            var title=PageRow(list,96);
            widgets.MountSprite(title, "CampPages/DrawShopChests/img_title_bg", viewportScale: true);
            MountText(title, "CampPages/DrawShopChests/装备补给箱");
            var row=PageRow(list,718);
            var cards=InstantiateUi("Widgets/ShopSupplyChests",row);
            var chests=game.CampStock.chests;
            while(cards.childCount<chests.Length)
            {
                var last=(RectTransform)cards.GetChild(cards.childCount-1);
                var previous=(RectTransform)cards.GetChild(cards.childCount-2);
                var extra=Instantiate(last,cards,false);
                extra.name=last.name;
                extra.anchorMin+=last.anchorMin-previous.anchorMin;
                extra.anchorMax+=last.anchorMax-previous.anchorMax;
            }
            for(int i=0;i<cards.childCount;i++)
            {
                var card=(RectTransform)cards.GetChild(i);
                card.gameObject.SetActive(i<chests.Length);
                if(i<chests.Length) DrawShopChest(card,chests[i],i==0);
            }
        }

        /// <summary>展示按章节解锁的礼包。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        private void DrawShopChapterPacks(RectTransform list)
        {
            var packs=game.CampStock.chapterPacks.Where(pack=>pack.chapter<=game.Profile.highest).ToArray();
            if(packs.Length==0) return;
            if(chapterPackIndex<0) chapterPackIndex=packs.Length-1;
            chapterPackIndex=Mathf.Clamp(chapterPackIndex,0,packs.Length-1);
            var pack=packs[chapterPackIndex];
            var heading=PageRow(list,89);
            widgets.MountSprite(heading, "CampPages/DrawShopChapterPacks/img_title_bg", viewportScale: true);
            MountText(heading, "CampPages/DrawShopChapterPacks/章节礼包");
            var row=PageRow(list,378);
            string tint=pack.type switch { 1=>"green",2=>"blue",3=>"purple",4=>"gold",_=>"red" };
            var card=widgets.MountSprite(row, "CampPages/DrawShopChapterPacks/card", sprite: "Reference/CampPages/" + ("chatpter_pack_banner_"+tint)).rectTransform;
            MountText(card, "CampPages/DrawShopChapterPacks/Title", value: $"第 {pack.chapter} 章礼包");
            for(int i=0;i<pack.rewards.Length;i++)
            {
                var reward=pack.rewards[i];
                var slot=InstantiateUi("Widgets/ShopChapterReward",card);
                float offset=(i-(pack.rewards.Length-1)*.5f)*.156f;
                slot.anchorMin+=Vector2.right*offset;
                slot.anchorMax+=Vector2.right*offset;
                if(reward.id==1 || reward.id==2) widgets.MountSprite(slot, "CampPages/DrawShopChapterPacks/CampArt", sprite: "Reference/CampMenu/" + (reward.id==1?"icon_coin":"icon_diamond"));
                else if(reward.id==24 || reward.id==62) widgets.MountSprite(slot, "CampPages/DrawShopChapterPacks/PageArt", sprite: "Reference/CampPages/" + (reward.id==24?"icon_item_equip_qianghuashi":"icon_key_diamond"));
                else MountText(slot, "CampPages/DrawShopChapterPacks/Title 2", value: game.ItemName(reward.id));
                MountText(slot, "CampPages/DrawShopChapterPacks/Title 3", value: "×"+reward.count);
            }
            if(chapterPackIndex>0) widgets.MountButton(card, "CampPages/DrawShopChapterPacks/btn_blue", action: ()=>changePack?.Invoke(chapterPackIndex - 1), enabled: true, viewportScale: true);
            if(chapterPackIndex+1<packs.Length) widgets.MountButton(card, "CampPages/DrawShopChapterPacks/btn_blue 2", action: ()=>changePack?.Invoke(chapterPackIndex + 1), enabled: true, viewportScale: true);
            var goods=string.Join("   ",pack.rewards.Select(item=>$"{game.ItemName(item.id)} ×{item.count}"));
            widgets.MountButton(card, "CampPages/DrawShopChapterPacks/btn_yellow", action: ()=>preview?.Invoke(goods), enabled: true, viewportScale: true);
        }

        /// <summary>绑定一个可购买宝箱的价格、奖励与操作。</summary>
        /// <param name="card">本条内容对应的卡片预制体实例。</param>
        /// <param name="chest">当前宝箱的配置或进度。</param>
        /// <param name="silver">是否采用银色样式。</param>
        private void DrawShopChest(RectTransform card,EquipmentChest chest,bool silver)
        {
            string title=silver?"冒险者补给箱":"英雄补给箱";
            MountText(card, "CampPages/DrawShopChest/Title", value: title);
            widgets.MountSprite(card, "CampPages/DrawShopChest/PageArt", sprite: "Reference/CampPages/" + (silver?"tip_frame_blue":"tip_frame_purple"), sliced: true, viewportScale: true);
            MountText(card, "CampPages/DrawShopChest/Title 2", value: silver?"包含<color=#D8D7EF>普通</color>或<color=#D3F24E>优秀</color>装备":
                "包含<color=#D3F24E>优秀</color>、<color=#91EEF6>稀有</color>或<color=#D672FE>史诗</color>装备");
            widgets.MountSprite(card, "CampPages/DrawShopChest/box_shadow");
            widgets.MountSprite(card, "CampPages/DrawShopChest/PageArt 2", sprite: "Reference/CampPages/" + (silver?"box_silver":"box_gold"));
            var info=widgets.MountSprite(card, "CampPages/DrawShopChest/icon_question_mark");
            BindButton(info,()=>showRates?.Invoke(title,chest));

            var offer=game.ChestOffer(chest);
            bool available=offer.draws>0 && (offer.cost==0 || game.ItemCount(offer.currency)>=offer.cost);
            var button=widgets.MountSprite(card, "CampPages/DrawShopChest/button", sprite: "Reference/CampPages/" + (offer.currency==0?"btn_green":"btn_yellow"), sliced: true, viewportScale: true);
            button.name="Open chest "+chest.id;
            BindButton(button,()=>purchase?.Invoke(chest,offer),available);
            if(offer.currency==0) MountText(button.rectTransform, "CampPages/DrawShopChest/免费");
            else
            {
                string icon=offer.currency==2?"icon_diamond":silver?"icon_key_silver":"icon_key_gold";
                var plate=button.rectTransform;
                if(offer.currency==2) widgets.MountSprite(plate, "CampPages/DrawShopChest/CampArt", sprite: "Reference/CampMenu/" + (icon));
                else widgets.MountSprite(plate, "CampPages/DrawShopChest/PageArt 3", sprite: "Reference/CampPages/" + (icon));
                MountText(plate, "CampPages/DrawShopChest/Title 3", value: $"{offer.cost}   开启 ×{offer.draws}");
            }
        }

        /// <summary>展示当前分类的商品目录。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        private void DrawShopCatalog(RectTransform list)
        {
            if(shopCategory==ShopCategory.Recharge)
            {
                var packs=game.CampStock.diamonds;
                for(int offset=0;offset<packs.Length;offset+=3)
                {
                    var row=InstantiateUi("Widgets/ShopDiamondPacks",list);
                    for(int j=0;j<row.childCount;j++)
                    {
                        var card=(RectTransform)row.GetChild(j);
                        bool available=offset+j<packs.Length;
                        card.gameObject.SetActive(available);
                        if(!available) continue;
                        int count=packs[offset+j];
                        widgets.MountSprite(card, "CampPages/DrawShopCatalog/PageArt", sprite: "Reference/CampPages/" + ("diamond_"+(offset+j+1)));
                        MountText(card, "CampPages/DrawShopCatalog/Title", value: $"{count} 钻石");
                        widgets.MountButton(card, "CampPages/DrawShopCatalog/btn_yellow", action: ()=>preview?.Invoke($"{count} 钻石"), enabled: true, viewportScale: true);
                    }
                }
                return;
            }
            if(shopCategory==ShopCategory.Gems)
            {
                var row=PageRow(list,300);
                widgets.MountSprite(row, "CampPages/DrawShopCatalog/equip_pack_banner", viewportScale: true);
                widgets.MountSprite(row, "CampPages/DrawShopCatalog/icon_gem");
                MountText(row, "CampPages/DrawShopCatalog/宝石补给");
                widgets.MountButton(row, "CampPages/DrawShopCatalog/btn_yellow 2", action: ()=>preview?.Invoke("宝石补给"), enabled: true, viewportScale: true);
                return;
            }
            foreach(var group in game.CampStock.gifts.GroupBy(gift=>gift.type))
            {
                if((shopCategory==ShopCategory.Value)!=(group.Key>3)) continue;
                var title=PageRow(list,96);
                widgets.MountSprite(title, "CampPages/DrawShopCatalog/img_title_bg", viewportScale: true);
                string titleText=group.Key switch { 1=>"日礼包",2=>"周礼包",3=>"月礼包",_=>"超值礼包" };
                MountText(title, "CampPages/DrawShopCatalog/Title 2", value: titleText);
                foreach(var gift in group)
                {
                    var row=PageRow(list,192);
                    widgets.MountSprite(row, "CampPages/DrawShopCatalog/super_value_item_bg", viewportScale: true);
                    string goods=string.Join("   ",gift.rewards.Select(item=>$"{game.ItemName(item.id)} ×{item.count}"));
                    MountText(row, "CampPages/DrawShopCatalog/Title 3", value: goods);
                    widgets.MountButton(row, "CampPages/DrawShopCatalog/btn_yellow 3", action: ()=>preview?.Invoke(goods), enabled: true, viewportScale: true);
                }
            }
        }

    }
}
