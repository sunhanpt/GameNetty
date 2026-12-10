using System;
using UnityEngine;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    /// <summary>装备详情预制体的视图，显示属性与强化条件，点击时转交穿戴、卸下、强化和返回意图。</summary>
    public sealed class EquipmentDetailsView : MonoBehaviour
    {
        /// <summary>标题、属性说明和强化材料数量。</summary>
        [SerializeField] private Text title, stats, materials;
        /// <summary>标题背景、装备品质框和物品图标。</summary>
        [SerializeField] private Image banner, frame, icon;
        /// <summary>返回、穿戴、卸下和强化按钮。</summary>
        [SerializeField] private Button close, equip, remove, forge;
        /// <summary>穿戴和强化按钮上的动态文字。</summary>
        [SerializeField] private Text equipLabel, forgeLabel;
        /// <summary>返回、穿脱和强化意图，每次绑定覆盖旧值。</summary>
        private Action back, change, upgrade;
        /// <summary>品质资源缺失时恢复 Prefab 自带的底图和颜色。</summary>
        private Sprite defaultFrame;
        /// <summary>Prefab 中品质底图的初始颜色。</summary>
        private Color defaultFrameColor;

        /// <summary>实例只注册一次监听，点击时读取最近一次绑定的意图。</summary>
        private void Awake()
        {
            defaultFrame = frame.sprite;
            defaultFrameColor = frame.color;
            close.onClick.AddListener(() => back?.Invoke());
            equip.onClick.AddListener(() => change?.Invoke());
            remove.onClick.AddListener(() => change?.Invoke());
            forge.onClick.AddListener(() => upgrade?.Invoke());
        }

        /// <summary>根据选中装备和当前角色资源更新全部控件。</summary>
        /// <param name="itemName">配置中的名称。</param>
        /// <param name="attributes">生命、攻击与防御说明。</param>
        /// <param name="quality">装备品质框资源。</param>
        /// <param name="picture">装备图标资源。</param>
        /// <param name="equipped">是否为已穿戴装备。</param>
        /// <param name="actionLabel">穿戴或替换的按钮文字。</param>
        /// <param name="cost">强化金币消耗。</param>
        /// <param name="material">强化石库存与需求说明。</param>
        /// <param name="canForge">当前资源与规则是否允许强化。</param>
        /// <param name="scale">设计宽度与视口宽度之比。</param>
        /// <param name="onBack">关闭当前详情。</param>
        /// <param name="onChange">按当前槽位穿戴或卸下。</param>
        /// <param name="onForge">提交强化命令。</param>
        internal void Bind(string itemName, string attributes, Sprite quality, Sprite picture, bool equipped,
            string actionLabel, int cost, string material, bool canForge, float scale,
            Action onBack, Action onChange, Action onForge)
        {
            back = onBack;
            change = onChange;
            upgrade = onForge;
            title.text = itemName;
            stats.text = attributes;
            frame.sprite = quality != null ? quality : defaultFrame;
            frame.color = quality != null ? Color.white : defaultFrameColor;
            icon.sprite = picture;
            icon.gameObject.SetActive(picture != null);
            if (picture != null) icon.color = Color.white;
            equip.gameObject.SetActive(!equipped);
            equipLabel.text = actionLabel;
            remove.gameObject.SetActive(equipped);
            forge.gameObject.SetActive(equipped);
            forge.interactable = canForge;
            forgeLabel.text = $"强化   {cost} 金币";
            materials.gameObject.SetActive(equipped);
            materials.text = material;
            banner.pixelsPerUnitMultiplier = scale;
            close.image.pixelsPerUnitMultiplier = scale;
            equip.image.pixelsPerUnitMultiplier = scale;
            remove.image.pixelsPerUnitMultiplier = scale;
            forge.image.pixelsPerUnitMultiplier = scale;
        }

        /// <summary>释放业务引用，已被撤销的视图不会再提交命令。</summary>
        internal void Unbind() { back = change = upgrade = null; }

        /// <summary>窗口回收时结束绑定。</summary>
        private void OnDestroy() => Unbind();
    }
}
