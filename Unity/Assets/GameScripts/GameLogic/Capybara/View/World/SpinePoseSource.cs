using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Spine;
using UnityEngine;

namespace CapybaraRebuild
{
    /// <summary>解析并缓存骨骼数据，为表现层采样动画网格。</summary>
    internal sealed class SpinePoseSource
    {
        /// <summary>跨实例共享的已解析骨骼数据。</summary>
        private static readonly Dictionary<string,(SkeletonData data,Vector2 size)> DataCache=
            new Dictionary<string,(SkeletonData,Vector2)>(StringComparer.Ordinal);
        /// <summary>按名称查询的骨骼动画。</summary>
        private readonly Dictionary<string,Spine.Animation> clips;
        /// <summary>当前实例用于姿态采样的骨架。</summary>
        private readonly Skeleton skeleton;
        /// <summary>处理武器挂点的姿态绑定。</summary>
        private readonly SpineHeroSword sword;
        /// <summary>裁剪骨骼附件网格的工具。</summary>
        private readonly SkeletonClipping clipper=new SkeletonClipping();
        /// <summary>身体与武器两张图集页的像素宽高，用于将附件 UV 换算到拼接后的纹理坐标。</summary>
        private readonly Vector2 bodyPage, weaponPage;

        /// <summary>创建骨骼姿态采样所需的运行时状态。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="initialSkin">初始使用的皮肤。</param>
        /// <param name="effectClip">特效使用的动画片段。</param>
        /// <param name="loopClip">循环阶段使用的动画片段。</param>
        /// <param name="attackClip">攻击时选用的动画片段。</param>
        internal SpinePoseSource(string name,string path,string initialSkin=null,string effectClip=null,
            string loopClip=null,string attackClip=null)
        {
            bool hero=name=="Hero";
            var data=Load(path,"Skeleton","AtlasData",out bodyPage);
            skeleton=new Skeleton(data);
            if(hero)
            {
                var skin=new Skin("body-and-hands");
                skin.AddSkin(data.FindSkin("Body"));
                skin.AddSkin(data.FindSkin("Hand"));
                skeleton.SetSkin(skin);
                var weapon=Load(path,"WeaponSkeleton","WeaponAtlas",out weaponPage);
                sword=new SpineHeroSword((RegionAttachment)weapon.FindSkin("LiuLangChangJian").Attachments.Single().Attachment);
            }
            else if(!string.IsNullOrEmpty(initialSkin))
                skeleton.SetSkin(data.FindSkin(initialSkin)??throw new InvalidDataException($"Missing Spine skin {initialSkin}: {path}"));

            // 查询指定名称的骨骼动画。
            Spine.Animation Find(string clip) => data.FindAnimation(clip) ??
                data.Animations.FirstOrDefault(a=>string.Equals(a.Name,clip,StringComparison.OrdinalIgnoreCase));
            if(effectClip!=null)
            {
                var effect=Find(effectClip)??throw new InvalidDataException($"Missing Spine effect {effectClip}: {path}");
                clips=new Dictionary<string,Spine.Animation>{{"effect",effect}};
                if(loopClip!=null)
                    clips["loop"]=Find(loopClip)??throw new InvalidDataException($"Missing Spine loop {loopClip}: {path}");
                return;
            }
            var idle=Find("Idle");
            clips=new Dictionary<string,Spine.Animation>
            {
                ["idle"]=idle,["walk"]=Find("Run")??Find("Move")??idle,
                ["attack"]=Find(attackClip??(hero?"Battle/Attack_Sword":"Attack")),
                ["hurt"]=Find("Hit"),["down"]=Find("Death")
            };
            if(hero)
            {
                clips["cast"]=Find("Battle/Skill_Sword")??clips["attack"];
                if(Find("Run_to_Idle") is Spine.Animation dash) clips["dash"]=dash;
                if(Find("Battle/Cast_Loop") is Spine.Animation sailApproach && sailApproach.Duration>0)
                    clips["sailApproach"]=sailApproach;
            }
            if(clips.Values.Any(clip=>clip==null || clip.Duration<=0))
                throw new InvalidDataException($"Missing or empty Spine battle clip: {path}");
        }

        /// <summary>查询指定动画片段的播放时长。</summary>
        /// <param name="clip">需要查询或采样的动画片段。</param>
        internal float Duration(string clip) => clips[clip].Duration;
        /// <summary>检查骨骼中是否具有指定名称的动画。</summary>
        /// <param name="clip">需要查询或采样的动画片段。</param>
        internal bool HasClip(string clip) => clips.ContainsKey(clip);

        /// <summary>计算骨骼显示区域。</summary>
        /// <param name="clip">需要查询或采样的动画片段。</param>
        /// <param name="time">当前动作的采样时间。</param>
        internal (float center,float ground,float width,float height) Bounds(string clip="idle",float time=0)
        {
            Apply(clip,time);
            float[] buffer=null;
            skeleton.GetBounds(out float x,out float y,out float width,out float height,ref buffer);
            return (x+width*.5f,y,width,height);
        }

        /// <summary>失效指定骨骼资源的缓存。</summary>
        /// <param name="address">YooAsset 清单中的逻辑资源地址。</param>
        internal static void ForgetSkeleton(string address) => DataCache.Remove(address);

        /// <summary>加载骨骼或其图集页供姿态采样使用。</summary>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="skeleton">目录内的骨骼资源名，与 path 一起构成缓存键。</param>
        /// <param name="atlas">该骨骼对应的图集描述资源名。</param>
        /// <param name="size">输出图集页的像素宽高；命中缓存时与骨骼数据一同返回。</param>
        private static SkeletonData Load(string path,string skeleton,string atlas,out Vector2 size)
        {
            string key=path+skeleton;
            if(DataCache.TryGetValue(key,out var cached))
            {
                size=cached.size;
                return cached.data;
            }
            var text=GameAssets.Load<TextAsset>(path+atlas);
            var binary=GameAssets.Load<TextAsset>(key);
            if(text==null || binary==null) throw new InvalidDataException($"Missing Spine assets: {path}");
            using var reader=new StringReader(text.text);
            using var stream=new MemoryStream(binary.bytes,false);
            var sourceAtlas=new Atlas(reader,"",new AtlasPages());
            var page=sourceAtlas.Pages.Single();
            size=new Vector2(page.width,page.height);
            SkeletonData data;
            if(path=="SpineActors/EventBox/")
            {
                using var json=new StreamReader(stream);
                data=new SkeletonJson(new AtlasAttachmentLoader(sourceAtlas)).ReadSkeletonData(json);
                if(data.Version!="4.0.63") throw new InvalidDataException($"Unexpected Spine version {data.Version}");
            }
            else data=Parse(sourceAtlas,stream);
            DataCache.Add(key,(data,size));
            return data;
        }

        /// <summary>解析骨骼资源并构造可共享的数据。</summary>
        /// <param name="atlas">显示资源所在的图集。</param>
        /// <param name="stream">传递二进制内容的流。</param>
        private static SkeletonData Parse(Atlas atlas,Stream stream)
        {
            var data=new SkeletonBinary(new AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
            if(data.Version!="4.0.63") throw new InvalidDataException($"Unexpected Spine version {data.Version}");
            return data;
        }

        /// <summary>供 Spine 解析图集页的空纹理加载器。姿态采样只需图集元数据，显示纹理由外层管理。</summary>
        private sealed class AtlasPages : TextureLoader
        {
            /// <summary>接收 Spine 的页面加载通知，纹理继续由角色显示层持有。</summary>
            /// <param name="page">正在解析的图集页元数据。</param>
            /// <param name="path">图集中记录的纹理路径。</param>
            public void Load(AtlasPage page,string path) {}
            /// <summary>接收 Spine 的卸载通知；此加载器没有创建需要释放的纹理。</summary>
            /// <param name="obj">Spine 传回的页面渲染对象。</param>
            public void Unload(object obj) {}
        }

        /// <summary>将指定动画应用到当前骨架。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="time">当前动作的采样时间。</param>
        private void Apply(string name,float time)
        {
            skeleton.SetToSetupPose();
            clips[name].Apply(skeleton,-1,time,false,null,1,MixBlend.Setup,MixDirection.In);
            skeleton.UpdateWorldTransform();
        }

        /// <summary>采样指定时刻并更新骨骼网格。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="time">当前动作的采样时间。</param>
        /// <param name="premultiply">是否按预乘透明度处理颜色。</param>
        internal ActorAnimationGraphic.Frame Evaluate(string name,float time,bool premultiply=false)
        {
            Apply(name,time);
            var vertices=new List<UIVertex>();
            var indices=new List<int>();
            var weaponPose=sword?.Pose(name,time,Duration(name))??default;
            float sheetWidth=bodyPage.x+weaponPage.x;
            float sheetHeight=Math.Max(bodyPage.y,weaponPage.y);
            foreach(var slot in skeleton.DrawOrder)
            {
                if(!slot.Bone.Active) { clipper.ClipEnd(slot); continue; }
                bool weapon=slot.Data.Name==weaponPose.slot;
                var attachment=weapon?weaponPose.attachment:slot.Attachment;
                if(name=="dash" && (slot.Data.Name.Contains("FX_Smoke_B") ||
                    attachment?.Name.Contains("FX_Smoke_B")==true))
                {
                    clipper.ClipEnd(slot);
                    continue;
                }
                if(attachment is ClippingAttachment clipping) { clipper.ClipStart(slot,clipping); continue; }

                if(slot.A>0)
                {
                    if(attachment is RegionAttachment region)
                    {
                        var xy=new float[8];
                        region.ComputeWorldVertices(slot.Bone,xy,0,2);
                        Append(xy,region.UVs,new[]{0,1,2,2,3,0},
                            new Color(slot.R*region.R,slot.G*region.G,slot.B*region.B,slot.A*region.A),weapon,
                            slot.Data.BlendMode);
                    }
                    else if(attachment is MeshAttachment mesh)
                    {
                        var xy=new float[mesh.WorldVerticesLength];
                        mesh.ComputeWorldVertices(slot,0,xy.Length,xy,0,2);
                        Append(xy,mesh.UVs,mesh.Triangles,
                            new Color(slot.R*mesh.R,slot.G*mesh.G,slot.B*mesh.B,slot.A*mesh.A),false,
                            slot.Data.BlendMode);
                    }
                }
                clipper.ClipEnd(slot);
            }
            clipper.ClipEnd();
            return new ActorAnimationGraphic.Frame(vertices.ToArray(),indices.ToArray());

            // 追加骨骼附件的顶点与三角形。
            // xy 为顶点平面坐标。
            // uv 为顶点对应的纹理坐标。
            // triangles 为网格三角形的顶点索引。
            // tint 为叠加到图像或顶点的颜色。
            // isWeapon 为此附件是否使用武器图集。
            // blend 为混合方式或插值权重。
            void Append(float[] xy,float[] uv,int[] triangles,Color tint,bool isWeapon,BlendMode blend)
            {
                if(tint.a<=0) return;
                if(premultiply)
                {
                    tint.r*=tint.a;
                    tint.g*=tint.a;
                    tint.b*=tint.a;
                    if(blend==BlendMode.Additive) tint.a=0;
                }
                if(clipper.IsClipping)
                {
                    clipper.ClipTriangles(xy,xy.Length,triangles,triangles.Length,uv);
                    xy=clipper.ClippedVertices.ToArray();
                    uv=clipper.ClippedUVs.ToArray();
                    triangles=clipper.ClippedTriangles.ToArray();
                }
                var page=isWeapon?weaponPage:bodyPage;
                float pageX=isWeapon?bodyPage.x:0;
                int first=vertices.Count;
                for(int i=0;i<xy.Length;i+=2)
                {
                    var v=UIVertex.simpleVert;
                    v.position=new Vector3(xy[i],xy[i+1],0);
                    v.uv0=new Vector2((pageX+uv[i]*page.x)/sheetWidth,1-uv[i+1]*page.y/sheetHeight);
                    v.color=tint;
                    vertices.Add(v);
                }
                foreach(int index in triangles) indices.Add(first+index);
            }
        }
    }
}
