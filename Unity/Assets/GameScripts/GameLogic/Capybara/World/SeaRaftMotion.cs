using System;

namespace CapybaraRebuild
{
    /// <summary>计算木筏航行、相遇和碰撞后的运动表现。</summary>
    internal static class SeaRaftMotion
    {
        /// <summary>木筏巡航时的水平基准。</summary>
        internal const float CruiseX=.52f;
        /// <summary>计算船身接触边界使用的船宽。</summary>
        internal const float HullWidth=.46f;
        /// <summary>遇敌演出中两筏接触的时间。</summary>
        internal const float ContactTime=.64f;
        /// <summary>碰撞冲击阶段的时间参数。</summary>
        internal const float ImpactTime=.54f;
        /// <summary>木筏接敌演出的总时长。</summary>
        internal const float Duration=ContactTime+ImpactTime;
        /// <summary>敌筏入场的水平起点。</summary>
        private const float EnemyEntryX=1.27f;
        /// <summary>两筏接近时的中心基准。</summary>
        private const float Midpoint=(BattleMotion.HeroHome+BattleMotion.EnemyHome)*.5f;

        /// <summary>判断当前地图是否需要木筏演出。</summary>
        /// <param name="mapId">地图配置标识。</param>
        internal static bool IsRaftMap(int mapId) => mapId is 1001 or 1002 or 1003 or 1004 or 72010;

        /// <summary>计算筏头水波的运动参数。</summary>
        /// <param name="travel">旅途或场景累计的行进距离。</param>
        internal static (float spread,float opacity) BowWave(float travel)
        {
            const float spacing=.24f;
            float spread=travel/spacing;
            spread-=(float)Math.Floor(spread);
            return (spread,(float)Math.Sin(Math.PI*spread));
        }

        /// <summary>计算接敌过程中双方木筏的位置。</summary>
        /// <param name="elapsed">当前阶段已经过的时间。</param>
        internal static (float player,float enemy) Positions(float elapsed)
        {
            if(elapsed<ContactTime)
            {
                float progress=ApproachProgress(elapsed);
                return (CruiseX+(Midpoint-HullWidth*.5f-CruiseX)*progress,
                    EnemyEntryX+(Midpoint+HullWidth*.5f-EnemyEntryX)*progress);
            }

            float impact=elapsed-ContactTime;
            if(impact>=ImpactTime) return (BattleMotion.HeroHome,BattleMotion.EnemyHome);
            float remaining=1-impact/ImpactTime;
            float restHalfGap=(BattleMotion.EnemyHome-BattleMotion.HeroHome)*.5f;
            float halfGap=restHalfGap+(HullWidth*.5f-restHalfGap)*remaining*remaining;
            halfGap=Math.Max(HullWidth*.5f,halfGap+Recoil(elapsed)*.045f);
            return (Midpoint-halfGap,Midpoint+halfGap);
        }

        /// <summary>将时间转换为木筏接敌进度。</summary>
        /// <param name="elapsed">当前阶段已经过的时间。</param>
        internal static float ApproachProgress(float elapsed)
        {
            float t=Math.Max(0,Math.Min(1,elapsed/ContactTime));
            return t*(.7f+.3f*t);
        }

        /// <summary>计算接触后木筏的回弹量。</summary>
        /// <param name="elapsed">当前阶段已经过的时间。</param>
        internal static float Recoil(float elapsed)
        {
            float impact=elapsed-ContactTime;
            if(impact<=0 || impact>=ImpactTime) return 0;
            float remaining=1-impact/ImpactTime;
            return (float)(Math.Sin(impact*23)*Math.Exp(-impact*6))*remaining;
        }

        /// <summary>计算敌人在筏上的站位。</summary>
        /// <param name="index">目标条目在当前序列中的位置。</param>
        /// <param name="count">需要处理的条目数量。</param>
        internal static (float x,float y) EnemySeat(int index,int count)
        {
            int columns=Math.Min(count,3);
            int row=index/columns;
            int places=Math.Min(columns,count-row*columns);
            float x=BattleMotion.EnemyHome+(index%columns-(places-1)*.5f)*.16f;
            float y=count<=3?.662f:.635f+Math.Min(row,2)*.042f;
            return (x,y);
        }

        // Original sea lighting rolls a fresh palette on Next Day. Replay the roll from the run's seed.
        /// <summary>按旅程天数选择水面光照。</summary>
        /// <param name="seed">用于复现随机序列的种子。</param>
        /// <param name="day">冒险天数或游戏日期。</param>
        internal static int LightForDay(int seed,int day) => day<=1?0:new SeededRandom(seed,day,395).Next(3);
    }
}
