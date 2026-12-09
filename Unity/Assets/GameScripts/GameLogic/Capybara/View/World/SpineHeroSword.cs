using System;
using Spine;

namespace CapybaraRebuild
{
    /// <summary>根据角色的手部和背部挂点摆放武器。</summary>
    internal sealed class SpineHeroSword
    {
        /// <summary>角色背部和手部的武器挂点。</summary>
        private readonly RegionAttachment back, hand;

        /// <summary>根据角色骨骼创建武器挂点绑定。</summary>
        /// <param name="sword">角色的武器挂点绑定。</param>
        internal SpineHeroSword(RegionAttachment sword)
        {
            back=Place(sword,-35,0,-160);
            hand=Place(sword,80,0,0,80);
        }

        /// <summary>根据当前动作设置武器姿态。</summary>
        /// <param name="clip">需要查询或采样的动画片段。</param>
        /// <param name="time">当前动作的采样时间。</param>
        /// <param name="duration">本次动作或效果的持续时间。</param>
        internal (string slot,RegionAttachment attachment) Pose(string clip,float time,float duration) =>
            (clip=="attack" || clip=="cast") && time>=.055f && time<duration-.085f ? ("Jian2",hand) : ("Jian",back);

        // The weapon atlas is attached to the player rig's back and hand sockets.
        // These local offsets align its hilt to those sockets in the reference poses.
        /// <summary>将武器定位到指定骨骼挂点。</summary>
        /// <param name="source">本次变换或动作的来源。</param>
        /// <param name="angle">布局或运动使用的角度。</param>
        /// <param name="x">横向位置或偏移。</param>
        /// <param name="y">纵向位置或偏移。</param>
        /// <param name="grip">武器握持位置。</param>
        private static RegionAttachment Place(RegionAttachment source,float angle,float x,float y,float grip=0)
        {
            var copy=(RegionAttachment)source.Copy();
            float radians=angle*(MathF.PI/180);
            float sin=MathF.Sin(radians), cos=MathF.Cos(radians);
            copy.X=source.X*cos-(source.Y+grip)*sin+x;
            copy.Y=source.X*sin+(source.Y+grip)*cos+y;
            copy.Rotation=source.Rotation+angle;
            copy.UpdateOffset();
            return copy;
        }
    }
}
