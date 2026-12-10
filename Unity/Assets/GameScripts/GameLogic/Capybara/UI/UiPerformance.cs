using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace CapybaraRebuild
{
    /// <summary>在编辑器和开发包记录营地界面的打开时延、同步绑定分配和 Unity 内存，用于微信设备对比。</summary>
    public static class UiPerformance
    {
        /// <summary>每个视图在本进程成功打开的次数；序号 1 表示首次成功打开。</summary>
        private static readonly Dictionary<AdventureViewId, int> Counts = new();
        /// <summary>采样起点，仅在开发包记录高精度计时和内存基线。</summary>
        internal readonly struct Sample
        {
            /// <summary>请求开始的 Stopwatch 时钟刻度。</summary>
            internal readonly long Tick;
            /// <summary>开始时当前线程累计托管分配，平台不支持时为 -1。</summary>
            internal readonly long Bytes;
            /// <summary>开始时 Unity 已分配总内存，单位字节。</summary>
            internal readonly long Memory;

            /// <summary>记录打开请求或同步绑定的起点。</summary>
            /// <param name="tick">单调时钟的刻度。</param>
            /// <param name="bytes">当前线程的累计分配字节数，无法读取时为 -1。</param>
            /// <param name="memory">Unity 已分配内存的字节数。</param>
            internal Sample(long tick, long bytes, long memory) { Tick = tick; Bytes = bytes; Memory = memory; }
        }

        /// <summary>返回当前线程累计分配字节数。运行时未提供有效计数时报告不可用。</summary>
        private static long Allocated()
        {
            try { long value = GC.GetAllocatedBytesForCurrentThread(); return value > 0 ? value : -1; }
            catch (NotSupportedException) { return -1; }
            catch (NotImplementedException) { return -1; }
        }

        /// <summary>记录采样起点；发布包不读取性能计数器。</summary>
        internal static Sample Begin()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return new Sample(Stopwatch.GetTimestamp(), Allocated(), Profiler.GetTotalAllocatedMemoryLong());
#else
            return default;
#endif
        }

        /// <summary>记录成功开窗。准备含异步等待，绑定分配只统计同步绑定区间。</summary>
        /// <param name="id">被打开的视图标识。</param>
        /// <param name="request">用户发起打开请求时的起点。</param>
        /// <param name="bind">绑定前一刻的起点。</param>
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        internal static void Opened(AdventureViewId id, Sample request, Sample bind)
        {
            long end = Stopwatch.GetTimestamp();
            long allocated = Allocated();
            Counts.TryGetValue(id, out int count);
            Counts[id] = ++count;
            long micros = (end - request.Tick) * 1000000 / Stopwatch.Frequency;
            long bindingMicros = (end - bind.Tick) * 1000000 / Stopwatch.Frequency;
            long gc = bind.Bytes < 0 || allocated < bind.Bytes ? -1 : allocated - bind.Bytes;
            Debug.Log($"[UiPerf] view={id} open={count} totalUs={micros} bindUs={bindingMicros} bindGcBytes={gc} beforeBytes={request.Memory} afterBytes={Profiler.GetTotalAllocatedMemoryLong()}");
        }

        /// <summary>记录离开营地或卸载冒险场景后的内存；Unity 总分配与托管堆使用量单位均为字节。</summary>
        /// <param name="point">业务采样位置。</param>
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Memory(string point) =>
            Debug.Log($"[UiPerf] point={point} unityBytes={Profiler.GetTotalAllocatedMemoryLong()} managedBytes={Profiler.GetMonoUsedSizeLong()}");
    }
}
