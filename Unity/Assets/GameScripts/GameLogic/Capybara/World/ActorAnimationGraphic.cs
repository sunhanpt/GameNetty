using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    /// <summary>将角色动画的当前帧绘制为 Unity UI 网格。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ActorAnimationGraphic : MaskableGraphic
    {
        /// <summary>界面特效绘制时的缩放倍率。</summary>
        [SerializeField] private float uiEffectScale=1;
        /// <summary>供预制体或调用方调整的特效缩放。</summary>
        internal float UiEffectScale => uiEffectScale;

        /// <summary>指定敌方骨架使用的皮肤和攻击动画。</summary>
        [Serializable]
        private sealed class EnemyRigSettings
        {
            /// <summary>敌方模型使用的皮肤与攻击动作。</summary>
            public string skin=null, attack=null;
        }

        /// <summary>保存一帧动画提交给 UI 的顶点和三角形。</summary>
        internal sealed class Frame
        {
            /// <summary>单帧动画的网格顶点。</summary>
            public readonly UIVertex[] vertices;
            /// <summary>对应单帧顶点的三角形索引。</summary>
            public readonly int[] indices;

            /// <summary>保存单帧角色网格的顶点与索引。</summary>
            /// <param name="vertices">构成网格的顶点缓冲。</param>
            /// <param name="indices">构成网格的索引缓冲。</param>
            public Frame(UIVertex[] vertices,int[] indices)
            {
                this.vertices=vertices;
                this.indices=indices;
            }
        }

        /// <summary>保存一个动画片段的播放时间及采样帧。</summary>
        private sealed class Clip
        {
            /// <summary>动画片段时长和动作提示时间。</summary>
            public float duration, cue;
            /// <summary>片段按播放顺序排列的帧数据。</summary>
            public Frame[] frames;
        }

        /// <summary>可供多个动画图形复用的角色片段、图集与布局数据。</summary>
        private sealed class Rig
        {
            /// <summary>模型的水平中心、地面基准及显示范围。</summary>
            public float center, ground, width, height;
            /// <summary>角色动画使用的图集。</summary>
            public Texture2D atlas;
            /// <summary>按名字查找的动画片段。</summary>
            public readonly Dictionary<string,Clip> clips=new Dictionary<string,Clip>(StringComparer.Ordinal);
        }

        /// <summary>已解析的角色动画数据缓存。</summary>
        private static readonly Dictionary<string,Rig> Cache=new Dictionary<string,Rig>(StringComparer.Ordinal);
        /// <summary>当前图形绑定的角色数据。</summary>
        private Rig rig;
        /// <summary>当前绘制的动画帧。</summary>
        private Frame frame;
        /// <summary>当前采样的动画片段。</summary>
        private string currentClip;
        /// <summary>是否水平翻转画面。</summary>
        private bool mirror;
        /// <summary>将模型坐标映射到界面的比例。</summary>
        private float layoutScale;
        /// <summary>绘制当前特效使用的材质。</summary>
        private Material effectMaterial;
        /// <summary>当前使用的实时骨骼姿态源。</summary>
        private SpinePoseSource live;
        /// <summary>当前动作的采样时间。</summary>
        private float currentTime=-1;

        /// <summary>提供给 UI 渲染器的主纹理。</summary>
        public override Texture mainTexture => rig?.atlas ?? base.mainTexture;

        /// <summary>原始模型的宽高比。</summary>
        internal float SourceAspect => rig.width/rig.height;

        /// <summary>根据敌人模型标识定位骨骼资源。</summary>
        /// <param name="modelId">模型配置标识。</param>
        private static string EnemyRigPath(int modelId) => $"EnemyRigs/{modelId}/";

        /// <summary>枚举角色动画使用的资源地址。</summary>
        /// <param name="model">当前展示使用的模型。</param>
        internal static IEnumerable<string> ActorAssetAddresses(string model)
        {
            string path = $"SpineActors/{model}/";
            yield return path + "RigAtlas";
            yield return path + "Rig";
            yield return path + "AtlasData";
            yield return path + "Skeleton";
        }

        /// <summary>枚举指定敌方模型需要加载的美术资源。</summary>
        /// <param name="modelId">模型配置标识。</param>
        internal static IEnumerable<string> EnemyAssetAddresses(int modelId)
        {
            if (modelId == 220081)
            {
                foreach (string address in ActorAssetAddresses("Mage")) yield return address;
                yield break;
            }
            if (modelId <= 0)
                yield break;

            string path = EnemyRigPath(modelId);
            yield return path + "RigAtlas";
            yield return path + "RigSettings";
            yield return path + "AtlasData";
            yield return path + "Skeleton";
        }

        /// <summary>根据敌人模型准备动画图形。</summary>
        /// <param name="modelId">模型配置标识。</param>
        internal bool LoadEnemy(int modelId)
        {
            // Keep the original mage's sampled cast cue and fallback rig.
            if(modelId==220081) return Load("Mage");
            if(modelId<=0) return false;
            string path=EnemyRigPath(modelId);
            var atlas=GameAssets.Load<Texture2D>(path+"RigAtlas");
            if(atlas==null) return false;
            try
            {
                var settingsAsset=GameAssets.Load<TextAsset>(path+"RigSettings");
                var settings=settingsAsset!=null?JsonUtility.FromJson<EnemyRigSettings>(settingsAsset.text):null;
                live=new SpinePoseSource("Enemy",path,settings?.skin??(modelId==230031?"Hei":null),
                    attackClip:settings?.attack);
                var bounds=live.Bounds();
                if(!(bounds.width>0) || !(bounds.height>0))
                    throw new InvalidDataException("The original idle pose has no visible geometry.");
                rig=new Rig{center=bounds.center,ground=bounds.ground,width=bounds.width,height=bounds.height,atlas=atlas};
                mirror=true;
                raycastTarget=false;
                SetPose("idle",0,true);
                SetMaterialDirty();
                return true;
            }
            catch(InvalidDataException e)
            {
                Debug.LogWarning($"Unable to load enemy model {modelId}: {e.Message}");
            }
            return false;
        }

        /// <summary>加载角色动画的显示数据。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        internal bool Load(string name)
        {
            if(name!="Hero" && name!="Mage") return false;
            mirror=name=="Mage";
            string path="SpineActors/"+name+"/";
            if(!Cache.TryGetValue(name,out rig))
            {
                var data=GameAssets.Load<TextAsset>(path+"Rig");
                var atlas=GameAssets.Load<Texture2D>(path+"RigAtlas");
                if(data==null || atlas==null) return false;
                try
                {
                    rig=Read(data.bytes,atlas);
                    Cache.Add(name,rig);
                }
                catch(InvalidDataException e)
                {
                    Debug.LogWarning($"Unable to load actor animation {name}: {e.Message}");
                    return false;
                }
            }
            live=new SpinePoseSource(name,path);
            raycastTarget=false;
            SetPose("idle",0,true);
            SetMaterialDirty();
            return true;
        }

        /// <summary>加载场景中播放的特效。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        internal bool LoadEffect(string name)
        {
            string path="SpineActors/"+name+"/";
            var atlas=GameAssets.Load<Texture2D>(path+"RigAtlas");
            if(atlas==null) return false;
            try
            {
                live=new SpinePoseSource(name,path,effectClip:name);
                var bounds=live.Bounds("effect",live.Duration("effect")*.375f);
                if(bounds.width<=0 || bounds.height<=0) return false;
                rig=new Rig{center=bounds.center,ground=bounds.ground,width=bounds.width,height=bounds.height,atlas=atlas};
                raycastTarget=false;
                SetPose("effect",0,false);
                SetMaterialDirty();
                return true;
            }
            catch(InvalidDataException exception)
            {
                Debug.LogWarning($"Unable to load Spine effect {name}: {exception.Message}");
            }
            return false;
        }

        /// <summary>加载界面上播放的特效。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="opening">是否使用开场流程。</param>
        /// <param name="loop">动画是否循环播放。</param>
        /// <param name="scale">相对于基准大小的缩放。</param>
        /// <param name="skin">需要选择的骨骼皮肤。</param>
        internal bool LoadUiEffect(string name,string opening,string loop,float scale,string skin=null)
        {
            string path="SpineActors/"+name+"/";
            var atlas=GameAssets.Load<Texture2D>(path+"RigAtlas");
            var shader=GameAssets.Load<Shader>("Reference/AdventureVictory/SpinePremultiplied");
            if(atlas==null || shader==null) return false;
            try
            {
                live=new SpinePoseSource(name,path,skin,effectClip:opening,loopClip:loop);
                layoutScale=scale;
                rig=new Rig{atlas=atlas};
                effectMaterial=new Material(shader);
                material=effectMaterial;
                raycastTarget=false;
                SetPose("effect",0,false);
                SetMaterialDirty();
                return true;
            }
            catch(InvalidDataException exception)
            {
                Debug.LogWarning($"Unable to load Spine UI effect {name}: {exception.Message}");
            }
            return false;
        }

        /// <summary>释放此图形实例持有的动画资源。</summary>
        protected override void OnDestroy()
        {
            if(effectMaterial!=null) Destroy(effectMaterial);
            base.OnDestroy();
        }

        /// <summary>检查骨骼中是否具有指定名称的动画。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        internal bool HasClip(string name) => live.HasClip(name);

        /// <summary>查询指定动画片段的播放时长。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        internal float Duration(string name) => live.Duration(name);

        /// <summary>获取动画内与动作同步的提示时刻。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        internal float Cue(string name) => rig.clips.TryGetValue(name,out var clip)?clip.cue:-1;

        /// <summary>更新图形使用的动作与采样时间。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="time">当前动作的采样时间。</param>
        /// <param name="loop">动画是否循环播放。</param>
        internal void SetPose(string name,float time,bool loop)
        {
            float duration=Duration(name);
            float phase=loop?Mathf.Repeat(time,duration):Mathf.Min(time,duration);
            if(currentClip==name && Mathf.Approximately(currentTime,phase)) return;
            currentTime=phase;
            frame=live.Evaluate(name,phase,layoutScale>0);
            currentClip=name;
            SetVerticesDirty();
        }

        /// <summary>将当前姿态的顶点和三角形提交给 UI 网格。</summary>
        /// <param name="mesh">承载绘制结果的网格。</param>
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if(frame==null) return;
            var rect=rectTransform.rect;
            bool authoredPosition=layoutScale>0;
            float scale=authoredPosition?layoutScale:rect.width/rig.width;
            float originX=authoredPosition?rect.center.x:rect.center.x-rig.center*scale*(mirror?-1:1);
            float originY=authoredPosition?rect.center.y:rect.yMin-rig.ground*scale;
            foreach(var vertex in frame.vertices)
            {
                var v=vertex;
                v.position=new Vector3(originX+v.position.x*scale*(mirror?-1:1),originY+v.position.y*scale,0);
                v.color=(Color)v.color*color;
                mesh.AddVert(v);
            }
            for(int i=0;i<frame.indices.Length;i+=3)
                mesh.AddTriangle(frame.indices[i],frame.indices[i+1],frame.indices[i+2]);
        }

        /// <summary>读取角色动画的显示数据。</summary>
        /// <param name="bytes">输入的二进制内容。</param>
        /// <param name="atlas">显示资源所在的图集。</param>
        private static Rig Read(byte[] bytes,Texture2D atlas)
        {
            try
            {
                using var reader=new BinaryReader(new MemoryStream(bytes,false));
                if(reader.ReadUInt32()!=0x31475243) throw new InvalidDataException("Wrong CRG1 format.");
                var rig=new Rig{center=reader.ReadSingle(),ground=reader.ReadSingle(),width=reader.ReadSingle(),
                    height=reader.ReadSingle(),atlas=atlas};
                int clipCount=reader.ReadByte();
                if(clipCount!=5 || rig.width<=0 || rig.height<=0) throw new InvalidDataException("Invalid dimensions or clip count.");
                for(int j=0;j<clipCount;j++)
                {
                    int length=reader.ReadByte();
                    string name=Encoding.ASCII.GetString(reader.ReadBytes(length));
                    float duration=reader.ReadSingle();
                    float cue=reader.ReadSingle();
                    int samples=reader.ReadUInt16();
                    if(samples<2 || samples>1000 || !(duration>0))
                        throw new InvalidDataException($"Invalid clip {name}.");
                    var frames=new Frame[samples];
                    for(int i=0;i<samples;i++)
                    {
                        var vertices=new UIVertex[reader.ReadUInt16()];
                        var indices=new int[reader.ReadUInt16()];
                        if(indices.Length%3!=0) throw new InvalidDataException("Incomplete triangle.");
                        for(int k=0;k<vertices.Length;k++)
                        {
                            var v=UIVertex.simpleVert;
                            v.position=new Vector3(reader.ReadSingle(),reader.ReadSingle(),0);
                            v.uv0=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                            v.color=new Color32(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
                            vertices[k]=v;
                        }
                        for(int k=0;k<indices.Length;k++)
                        {
                            indices[k]=reader.ReadUInt16();
                            if(indices[k]>=vertices.Length) throw new InvalidDataException("Index exceeds frame vertex count.");
                        }
                        frames[i]=new Frame(vertices,indices);
                    }
                    rig.clips.Add(name,new Clip{duration=duration,cue=cue,frames=frames});
                }
                if(reader.BaseStream.Position!=bytes.Length) throw new InvalidDataException("Unexpected trailing animation data.");
                return rig;
            }
            catch(EndOfStreamException e)
            {
                throw new InvalidDataException("Truncated actor animation.",e);
            }
        }
    }
}
