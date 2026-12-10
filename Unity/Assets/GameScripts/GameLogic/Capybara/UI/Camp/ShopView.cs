using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    /// <summary>营地商店的长期分类标识，顺序对应设计稿中的五个页签。</summary>
    internal enum ShopCategory { Equipment, Gems, Value, Gifts, Recharge }

    /// <summary>商店 Prefab 的视图，持有钱包、分类和商品列表，将点击意图交给营地表现层。</summary>
    public sealed partial class ShopView : MonoBehaviour
    {
        /// <summary>商店内容滚动区，条目由当前商品分类填充。</summary>
        [SerializeField] private ScrollRect goods;
        /// <summary>共享钱包和页签布局的 Prefab 实例。</summary>
        [SerializeField] private RectTransform currencies, tabs;
        /// <summary>随视口调整九宫格边框的背景。</summary>
        [SerializeField] private Image border;
        /// <summary>分类名按 ShopCategory 顺序显示。</summary>
        private static readonly string[] Labels = { "装备商店", "宝石商店", "超值精选", "礼包商城", "充值" };
        /// <summary>本次绑定添加的监听，重新绑定或销毁时逐个移除。</summary>
        private readonly List<(Button button, UnityAction action)> listeners = new();
        /// <summary>已绑定的分类选择意图。</summary>
        private Action<ShopCategory> select;
        /// <summary>供表现层登记滚动位置和填充动态商品的列表。</summary>
        internal ScrollRect Goods => goods;

        /// <summary>返回分类标题，动态商品栏与固定页签共用同一份文字。</summary>
        /// <param name="category">商店业务分类。</param>
        internal static string CategoryLabel(ShopCategory category) => Labels[(int)category];

        /// <summary>按当前分类和解锁状态绑定钱包与页签，每次绑定替换旧回调。</summary>
        /// <param name="category">选中的业务分类。</param>
        /// <param name="hasGems">是否显示宝石商店页签。</param>
        /// <param name="scale">设计宽度与当前视口宽度之比。</param>
        /// <param name="profile">点击体力时打开玩家资料。</param>
        /// <param name="onSelect">点击分类或货币快捷入口时触发。</param>
        internal void Bind(ShopCategory category, bool hasGems, float scale, Action profile, Action<ShopCategory> onSelect)
        {
            Unbind();
            select = onSelect;
            border.pixelsPerUnitMultiplier = scale;
            BindCurrency("Stamina", scale, profile);
            BindCurrency("Gems", scale, () => select(ShopCategory.Recharge));
            BindCurrency("Gold", scale, () => select(ShopCategory.Equipment));
            var layout = tabs.Find(hasGems ? "Tabs 5" : "Tabs 4");
            foreach (Transform child in tabs) child.gameObject.SetActive(child == layout);
            int slot = 0;
            for (int i = 0; i < Labels.Length; i++)
            {
                var tab = (ShopCategory)i;
                if (!hasGems && tab == ShopCategory.Gems) continue;
                var pair = layout.GetChild(slot++);
                bool selected = tab == category;
                var active = pair.Find(selected ? "Selected" : "Idle");
                pair.Find(selected ? "Idle" : "Selected").gameObject.SetActive(false);
                active.gameObject.SetActive(true);
                active.GetComponent<Image>().pixelsPerUnitMultiplier = scale;
                active.Find("Label").GetComponent<Text>().text = Labels[i];
                Listen(active.GetComponent<Button>(), () => select(tab));
            }
        }

        /// <summary>更新钱包的体力文字、宝石数和金币数。</summary>
        /// <param name="stamina">含上限的体力文字。</param>
        /// <param name="gems">宝石余额。</param>
        /// <param name="gold">金币余额。</param>
        internal void SetBalances(string stamina, int gems, int gold)
        {
            currencies.Find("Stamina/Value").GetComponent<Text>().text = stamina;
            currencies.Find("Gems/Value").GetComponent<Text>().text = gems.ToString();
            currencies.Find("Gold/Value").GetComponent<Text>().text = gold.ToString();
        }

        /// <summary>将共享货币控件的底板和图标绑定到同一意图。</summary>
        /// <param name="key">钱包中的 Prefab 节点名。</param>
        /// <param name="scale">视口缩放比。</param>
        /// <param name="action">点击时触发的业务入口。</param>
        private void BindCurrency(string key, float scale, Action action)
        {
            var row = currencies.Find(key);
            var plate = row.Find("Plate");
            plate.GetComponent<Image>().pixelsPerUnitMultiplier = scale;
            Listen(plate.GetComponent<Button>(), () => action());
            Listen(row.Find("Currency icon").GetComponent<Button>(), () => action());
        }

        /// <summary>记录本次绑定创建的监听。</summary>
        /// <param name="button">当前实例提供的按钮。</param>
        /// <param name="action">解绑时移除的同一监听。</param>
        private void Listen(Button button, UnityAction action)
        {
            button.onClick.AddListener(action);
            listeners.Add((button, action));
        }

        /// <summary>释放本视图的监听和外部业务引用。</summary>
        internal void Unbind()
        {
            ReleaseBindings();
            // 帧末销毁之前立即停用，避免旧商品在同一帧继续接收指针事件。
            if (goods == null || goods.content == null) return;
            foreach (Transform row in goods.content)
            {
                if (!row.gameObject.activeSelf) continue;
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
        }

        /// <summary>解除监听并释放业务引用，父节点销毁时由 Unity 统一回收子节点。</summary>
        private void ReleaseBindings()
        {
            foreach (var entry in listeners)
                if (entry.button != null) entry.button.onClick.RemoveListener(entry.action);
            listeners.Clear();
            select = null;
            changePack = null;
            preview = null;
            showRates = null;
            purchase = null;
            game = null;
            widgets = null;
        }

        /// <summary>页面退场时解除绑定。</summary>
        private void OnDestroy() => ReleaseBindings();
    }
}
