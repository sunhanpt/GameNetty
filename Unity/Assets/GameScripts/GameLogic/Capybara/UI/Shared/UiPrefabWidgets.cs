using System;
using UnityEngine;
using UnityEngine.UI;
using static CapybaraRebuild.AdventureScreen;

namespace CapybaraRebuild
{
    /// <summary>从共享 Parts 模板绑定动态列表中的图片与按钮，复用本场景的精灵加载和缩放规则。</summary>
    internal sealed class UiPrefabWidgets
    {
        /// <summary>当前场景的竖屏视口，布局变化后实时读取宽度。</summary>
        private readonly RectTransform portrait;
        /// <summary>沿用场景已有的精灵缓存，参数依次为图像、地址、九宫格和保留宽高比。</summary>
        private readonly Action<Image,string,bool,bool> setSprite;

        /// <summary>绑定场景资源入口和设计视口。</summary>
        /// <param name="viewport">预制场景中的竖屏视口。</param>
        /// <param name="setSprite">将指定资源绑定到图片的回调。</param>
        internal UiPrefabWidgets(RectTransform viewport, Action<Image,string,bool,bool> setSprite)
        {
            portrait = viewport;
            this.setSprite = setSprite;
        }

        /// <summary>挂载使用 Sprite 的图片部件。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="sprite">要绑定的精灵图像。</param>
        /// <param name="sliced">是否按九宫格方式拉伸图像。</param>
        /// <param name="viewportScale">从设计尺寸换算到视口的比例。</param>
        /// <param name="color">显示时采用的颜色。</param>
        internal Image MountSprite(RectTransform parent,string path,string sprite=null,bool sliced=false,bool viewportScale=false,Color? color=null)
        {
            var image=MountPart(parent,path).GetComponent<Image>();
            if(color.HasValue) image.color=color.Value;
            if(sprite!=null) setSprite(image,sprite,sliced,false);
            if(viewportScale) image.pixelsPerUnitMultiplier=OutputWidth/portrait.sizeDelta.x;
            return image;
        }

        /// <summary>挂载按钮并绑定文字与交互。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="enabled">是否启用该项功能或显示。</param>
        /// <param name="label">显示标签或文字控件。</param>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="viewportScale">从设计尺寸换算到视口的比例。</param>
        /// <param name="color">显示时采用的颜色。</param>
        /// <param name="labelColor">标签文字的颜色。</param>
        internal Button MountButton(RectTransform parent,string path,Action action,bool enabled=true,string label=null,string name=null,
            bool viewportScale=false,Color? color=null,Color? labelColor=null)
        {
            var node=MountPart(parent,path,name);
            var button=node.GetComponent<Button>();
            button.interactable=enabled;
            button.onClick.AddListener(()=>action());
            if(viewportScale) node.GetComponent<Image>().pixelsPerUnitMultiplier=OutputWidth/portrait.sizeDelta.x;
            if(color.HasValue) node.GetComponent<Image>().color=color.Value;
            if(label!=null || labelColor.HasValue)
            {
                var caption=UiChild(node,"Label").GetComponent<Text>();
                if(label!=null) caption.text=FormatUiText(label);
                if(labelColor.HasValue) caption.color=labelColor.Value;
            }
            return button;
        }
    }
}
