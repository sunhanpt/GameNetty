using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static CapybaraRebuild.GameAssets;

namespace CapybaraRebuild
{
    public sealed partial class AdventureScreen
    {

        /// <summary>营地界面美术资源的地址前缀。</summary>
        private const string CampArtPath="Reference/CampMenu/";
        /// <summary>营地页签的排列顺序。</summary>
        private static readonly (string label,string icon)[] CampTabs=
        {
            ("商店","tab_icon_shop"),
            ("装备","tab_icon_equip"),
            ("冒险","tab_icon_battle"),
            ("天赋","tab_icon_talent"),
            ("宝箱","tab_icon_chest")
        };

        /// <summary>当前选中的营地页面。</summary>
        private CampPage campPage=CampPage.Adventure;
        /// <summary>当前营地导航容器。</summary>
        private RectTransform campMenu;
        /// <summary>营地入口解锁提示。</summary>
        private RectTransform campUnlockNotice;
        /// <summary>更多功能、奖励与玩家资料面板的显示状态。</summary>
        private bool campMore, campRewards, campProfile;

        /// <summary>更新营地顶部玩家资料与资源余额。</summary>
        /// <param name="camp">当前营地摘要或场景状态。</param>
        private void DrawPlayerHud(bool camp)
        {
            var header=InstantiateUi("Widgets/PlayerHud",overlay);
            float sliceScale=OutputWidth/portrait.sizeDelta.x;
            UiChild(header,"bg_frame").GetComponent<Image>().pixelsPerUnitMultiplier=sliceScale;
            UiChild(header,"info_bg").GetComponent<Image>().pixelsPerUnitMultiplier=sliceScale;
            UiChild(header,"name_bg").GetComponent<Image>().pixelsPerUnitMultiplier=sliceScale;
            var avatar=UiChild(header,"Avatar").GetComponent<Image>();
            if(camp) BindButton(avatar,OpenCampProfile);
            else
            {
                avatar.GetComponent<Button>().enabled=false;
                avatar.raycastTarget=false;
            }
            UiChild(header,"Name").GetComponent<Text>().text=displayName;
            UiChild(header,"Rank").GetComponent<Text>().text=campOverview?.Rank ?? game.HudRank;
            UiChild(header,"Power").GetComponent<Text>().text=(campOverview?.Power ?? game.HudPower).ToString();
            var currencies=UiChild(header,"CampCurrencies");
            BindCampCurrency(UiChild(currencies,"Stamina"),$"{game.Profile.stamina}/{game.StaminaLimit}",camp?OpenCampProfile:null);
            BindCampCurrency(UiChild(currencies,"Gems"),(campOverview?.Gems ?? game.ItemCount(2)).ToString(),camp?OpenCampShop:null);
            BindCampCurrency(UiChild(currencies,"Gold"),game.Profile.gold.ToString(),camp?OpenCampShop:null);
        }

        /// <summary>打开玩家档案面板。</summary>
        private void OpenCampProfile() => OpenWithAssets(
            () => PrepareAddressesAsync(new[] { "UI/Views/PlayerProfile" }),
            () => { campProfile=true; Refresh(); });

        /// <summary>将玩家资料绑定到档案面板。</summary>
        private void DrawCampProfile()
        {
            var panel=Modal("PlayerProfile");
            var stats=game.Player();
            var name=MountText(panel, "CampMenu/DrawCampProfile/冒险家");
            name.supportRichText=false;
            name.text=displayName;
            MountText(panel, "CampMenu/DrawCampProfile/Text", value: $"生命 {stats.Stat("HPMax")}   攻击 {stats.Stat("Attack")}   防御 {stats.Stat("Defence")}");
            MountButton(panel, "CampMenu/DrawCampProfile/休整", action: ()=>{campProfile=false;Change(JourneyAction.Rest);}, enabled: game.Profile.stamina < game.StaminaLimit);
            MountButton(panel, "CampMenu/DrawCampProfile/关闭", action: ()=>{campProfile=false;Refresh();}, enabled: true);
            UiChild(panel,"Back to login").GetComponent<Button>().onClick.AddListener(LeaveAdventure);
        }

        /// <summary>刷新顶部栏对应货币的数值和操作。</summary>
        /// <param name="currency">支付使用的货币或道具标识。</param>
        /// <param name="value">当前操作需要读取或应用的值。</param>
        /// <param name="action">本次要处理的动作。</param>
        private void BindCampCurrency(RectTransform currency,string value,System.Action action)
        {
            var plate=UiChild(currency,"Plate");
            plate.GetComponent<Image>().pixelsPerUnitMultiplier=OutputWidth/portrait.sizeDelta.x;
            UiChild(currency,"Value").GetComponent<Text>().text=value;
            var icon=UiChild(currency,"Currency icon");
            if(action!=null)
            {
                plate.GetComponent<Button>().onClick.AddListener(()=>action());
                icon.GetComponent<Button>().onClick.AddListener(()=>action());
                return;
            }
            plate.GetComponent<Button>().enabled=false;
            icon.GetComponent<Button>().enabled=false;
            plate.GetComponent<Image>().raycastTarget=false;
            icon.GetComponent<Image>().raycastTarget=false;
            UiChild(currency,"Plus").gameObject.SetActive(false);
        }

        /// <summary>切换到营地商店。</summary>
        private void OpenCampShop()=>SelectCampPage(CampPage.Shop,CampLockMessage(CampPage.Shop));

        /// <summary>更新营地主页的冒险入口。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        private void DrawCampAdventure(Chapter chapter)
        {
            MountText(overlay, "CampMenu/DrawCampAdventure/CampLabel", value: $"{chapter.id}.{chapter.name}");
            MountText(overlay, "CampMenu/DrawCampAdventure/CampLabel 2", value: $"最高生存天数:<color=#ffec43>{campOverview?.BestStage ?? game.ChapterBestStage(chapter)}</color>天");

            var menu=MountSprite(overlay, "CampMenu/DrawCampAdventure/menu", sprite: "Reference/CampMenu/" + (campMore?"uimain_icon_more":"uimain_icon_more2"));
            menu.name="Main shortcuts";
            BindButton(menu,()=>{campMore=!campMore;Refresh();});
            if(campMore)
            {
                var shortcuts=InstantiateUi("Widgets/CampShortcuts",overlay);
                BindCampShortcut(UiChild(shortcuts,"Open chapter picker"),false);
                BindCampShortcut(UiChild(shortcuts,"Open challenge picker"),true);
            }

            bool cleared=campOverview?.Cleared ?? game.Profile.cleared.Contains(chapter.id);
            var reward=MountPart(overlay, "CampMenu/DrawCampAdventure/reward");
            reward.name="Chapter rewards";
            BindButton(reward.GetComponent<Image>(),()=>OpenWithAssets(UiGroup.CampDetails,
                ()=>{campRewards=true;campMore=false;Refresh();}));
            MountSprite(reward, "CampMenu/DrawCampAdventure/img_hangup_bg", viewportScale: true);
            MountSprite(reward, "CampMenu/DrawCampAdventure/uimain_chapter_box");
            MountText(overlay, "CampMenu/DrawCampAdventure/CampLabel 3", value: cleared?"已通关":"通关章节");

            var start=MountSprite(overlay, "CampMenu/DrawCampAdventure/uimain_btn_fight", viewportScale: true);
            start.name="Start adventure";
            if(HasPendingJourney)
            {
                BindButton(start,ResumeJourney);
                MountText(start.rectTransform, "CampMenu/DrawCampAdventure/开始", value: resumePhase==Phase.Result?"查看结算":"继续冒险");
                return;
            }
            BindButton(start,()=>Change(JourneyAction.Start,chapter.id),game.CanStartChapter(chapter));
            MountText(start.rectTransform, "CampMenu/DrawCampAdventure/开始");
            MountSprite(overlay, "CampMenu/DrawCampAdventure/icon_energy");
            MountText(overlay, "CampMenu/DrawCampAdventure/CampLabel 4", value: $"x{chapter.stamina}");
        }

        /// <summary>绑定营地快捷入口的图像、提示和点击行为。</summary>
        /// <param name="button">需要绑定的按钮控件。</param>
        /// <param name="challenges">可供查询的挑战关卡。</param>
        private void BindCampShortcut(RectTransform button,bool challenges)
        {
            button.GetComponent<Image>().pixelsPerUnitMultiplier=OutputWidth/portrait.sizeDelta.x;
            button.GetComponent<Button>().onClick.AddListener(()=>OpenWithAssets(
                async () =>
                {
                    await PrepareUiAsync(UiGroup.CampDetails);
                    if (challenges)
                        await PrepareChallengeConfigAsync(ShowAssetStatus);
                    else
                        await PrepareAddressesAsync(new[] { "UI/Parts/CampPages", "UI/Parts/CampDialogs", "UI/Widgets/RoundedPanel" });
                }, ()=>
            {
                campMore=false;
                campPicker=true;
                campChallenges=challenges;
                previewChapterId=game.CampChapter.id;
                chapterPickerDetail=ChapterPickerDetail.None;
                Refresh();
            }));
        }

        /// <summary>显示章节进度可获得的奖励。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        private void DrawCampChapterRewards(Chapter chapter)
        {
            var page=LoadView("ChapterRewards",overlay);
            page.GetComponent<Image>().raycastTarget=true;
            MountSprite(page, "CampMenu/DrawCampChapterRewards/backCommonImg", viewportScale: true);
            MountSprite(page, "CampMenu/DrawCampChapterRewards/title_yellow", viewportScale: true);
            MountText(page, "CampMenu/DrawCampChapterRewards/通关章节");
            MountSprite(page, "CampMenu/DrawCampChapterRewards/chapter_flag");
            MountText(page, "CampMenu/DrawCampChapterRewards/CampLabel", value: $"{chapter.id}.{chapter.name}");
            MountText(page, "CampMenu/DrawCampChapterRewards/CampLabel 2", value: $"最高生存天数 {game.ChapterBestStage(chapter)}/{chapter.totalStage}");
            MountSprite(page, "CampMenu/DrawCampChapterRewards/chapter_reward_bg", viewportScale: true);
            var rewards=MountList(page, "CampMenu/DrawCampChapterRewards/rewards");
            foreach(int stage in chapter.rewardStage)
            {
                var items=game.ChapterRewards(chapter,stage);
                var summary=string.Join("  ",items.Select(item=>$"{game.ItemName(item.id)} ×{item.count}"));
                if(summary.Length>0)
                    LabelRow(rewards,(stage==chapter.totalStage?"通关奖励":$"第 {stage} 天")+"\n"+summary);
            }
            MountSprite(page, "CampMenu/DrawCampChapterRewards/bottom_bg_frame", viewportScale: true);
            var back=MountSprite(page, "CampMenu/DrawCampChapterRewards/btn_gray", viewportScale: true);
            back.name="Close chapter rewards";
            BindButton(back,()=>{campRewards=false;Refresh();});
            MountSprite(page, "CampMenu/DrawCampChapterRewards/btn_back");
        }

        /// <summary>随可用区域调整营地菜单布局。</summary>
        private void ResizeCampMenu()
        {
            if(campMenu==null) return;
            var menuSize=UiTemplate("Widgets/CampNavigation").sizeDelta;
            menuSize.y*=portrait.sizeDelta.x/OutputWidth;
            campMenu.sizeDelta=menuSize;
        }

        /// <summary>更新底部页签与当前选中项。</summary>
        private void DrawCampMenu()
        {
            campMenu=InstantiateUi("Widgets/CampNavigation",overlay);
            ResizeCampMenu();

            var chat=UiChild(campMenu,"Chat");
            chat.gameObject.SetActive(campPage==CampPage.Adventure);
            UiChild(chat,"Background").GetComponent<Image>().pixelsPerUnitMultiplier=OutputWidth/portrait.sizeDelta.x;

            var bar=UiChild(campMenu,"Selections/"+campPage);
            bar.gameObject.SetActive(true);
            for(int i=0;i<CampTabs.Length;i++)
            {
                var page=(CampPage)i;
                var (label,icon)=CampTabs[i];
                bool selected=page==campPage;
                string lockMessage=CampLockMessage(page);
                var tab=InstantiateUi(selected?"Widgets/CampTabActive":"Widgets/CampTab",UiChild(bar,page.ToString()));
                tab.name=label;
                var background=UiChild(tab,"Background");
                background.GetComponent<Image>().pixelsPerUnitMultiplier=OutputWidth/portrait.sizeDelta.x;
                background.GetComponent<Button>().onClick.AddListener(()=>SelectCampPage(page,lockMessage));

                var iconImage=UiChild(tab,"Icon").GetComponent<Image>();
                iconImage.gameObject.SetActive(lockMessage==null);
                SetUiSprite(iconImage,CampArtPath+icon);
                UiChild(tab,"Lock").gameObject.SetActive(lockMessage!=null);
                UiChild(tab,"Badge").gameObject.SetActive(lockMessage==null && CampBadgeVisible(page));
                if(selected)
                {
                    UiChild(tab,"Label").GetComponent<Text>().text=label;
                    UiChild(tab,"Left arrow").gameObject.SetActive(page!=CampPage.Shop);
                    UiChild(tab,"Right arrow").gameObject.SetActive(page!=CampPage.Chests);
                }
            }
        }

        /// <summary>获取营地入口尚未解锁时的提示。</summary>
        /// <param name="page">当前展示的页面。</param>
        private string CampLockMessage(CampPage page)
        {
            bool locked = campOverview == null ? game.CampTabLocked(page) : (campOverview.LockedTabs & (1 << (int)page)) != 0;
            if (!locked) return null;
            switch(page)
            {
                case CampPage.Shop:
                    return $"到达第 1 章第 {game.CampBalance.ShopUnlockDay} 天后解锁";
                case CampPage.Talent:
                    return $"到达第 1 章第 {game.CampBalance.TalentUnlockDay} 天后解锁";
                case CampPage.Chests:
                    return $"到达第 {game.CampBalance.ChestUnlockChapter} 章第 {game.CampBalance.ChestUnlockDay} 天后解锁";
                default:
                    return null;
            }
        }

        /// <summary>判断当前入口是否显示提醒标记。</summary>
        /// <param name="page">当前展示的页面。</param>
        private bool CampBadgeVisible(CampPage page)
        {
            return campOverview == null ? game.CampTabBadge(page) : (campOverview.BadgeTabs & (1 << (int)page)) != 0;
        }

        /// <summary>处理玩家切换营地页签的操作。</summary>
        /// <param name="page">当前展示的页面。</param>
        /// <param name="lockMessage">入口尚未解锁时显示的提示。</param>
        private void SelectCampPage(CampPage page,string lockMessage)
        {
            if(busy) return;
            if(lockMessage!=null)
            {
                if(campUnlockNotice!=null) Destroy(campUnlockNotice.gameObject);
                campUnlockNotice=LoadView("CampUnlockNotice",overlay);
                MountText(campUnlockNotice, "CampMenu/SelectCampPage/Text", value: lockMessage);
                Destroy(campUnlockNotice.gameObject,2f);
                return;
            }
            if(campPage==page) return;
            if (page == CampPage.Adventure) ShowCampPage(page);
            else
            {
                var group = page switch
                {
                    CampPage.Talent => UiGroup.Talent,
                    CampPage.Chests => UiGroup.CampDetails,
                    _ => UiGroup.CampGear
                };
                OpenWithAssets(group, () => ShowCampPage(page));
            }
        }

        /// <summary>显示指定的营地页面。</summary>
        /// <param name="page">当前展示的页面。</param>
        private void ShowCampPage(CampPage page)
        {
            campMore=false;
            campPageDialog=null;
            if(page==CampPage.Shop)
            {
                shopCategory=ShopCategory.Equipment;
                chapterPackIndex=-1;
            }
            campPage=page;
            Refresh();
        }

        /// <summary>将当前营地页签分派给对应页面绘制逻辑。</summary>
        private void DrawCampPage()
        {
            if(campPage==CampPage.Shop) { DrawEquipmentShop(); return; }
            if(campPage==CampPage.Equipment) { DrawEquipmentPage(); return; }
            if(campPage==CampPage.Talent) { DrawTalentPage(); return; }
            var panel=LoadView("ChestInventory",overlay);
            MountText(panel, "CampMenu/DrawCampPage/Title", value: CampTabs[(int)campPage].label);
            var list=MountList(panel, "CampMenu/DrawCampPage/list");
            switch(campPage)
            {
                case CampPage.Chests:
                    if(!game.HasCampChests) LabelRow(list,"暂无宝箱");
                    foreach(var item in game.Profile.inventory.Where(item=>game.IsCampChest(item.id) && item.count>0))
                        LabelRow(list,$"{game.ItemName(item.id)}   ×{item.count}");
                    break;
            }
        }
    }
}
