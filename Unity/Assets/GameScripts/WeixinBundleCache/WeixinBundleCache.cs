#if !UNITY_EDITOR && (MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Scripting;
using WeChatWASM;
using YooAsset;

namespace GameNetty.Assets
{
    /// <summary>创建接入微信文件缓存的 YooAsset 文件系统参数。</summary>
    public static class WeixinBundleCache
    {
        /// <summary>为 YooAsset 创建使用微信缓存的文件系统参数。</summary>
        /// <param name="remote">提供主备资源 URL 的服务。</param>
        public static FileSystemParameters CreateParameters(IRemoteServices remote)
        {
            var parameters = new FileSystemParameters(typeof(WeixinBundleFileSystem).AssemblyQualifiedName, null);
            parameters.AddParameter(FileSystemParametersDefine.REMOTE_SERVICES, remote);
            return parameters;
        }
    }

    /// <summary>协调同一 Bundle 的预下载、缓存检查与前台加载。</summary>
    [Preserve]
    internal sealed class WeixinBundleFileSystem : DefaultWebRemoteFileSystem
    {
        /// <summary>按文件名记录最近的传输或加载操作，避免预下载与前台加载同时写入同一缓存。</summary>
        private readonly Dictionary<string, AsyncOperationBase> transfers = new();

        /// <summary>检查微信本地缓存中是否缺少此 Bundle。</summary>
        /// <param name="bundle">YooAsset 清单中的资源包条目。</param>
        public override bool NeedDownload(PackageBundle bundle) =>
            !IsCached(RemoteServices.GetRemoteMainURL(bundle.FileName));

        /// <summary>按实际下载 URL 查询微信缓存路径。</summary>
        /// <param name="url">微信文件缓存使用的完整下载地址。</param>
        internal static bool IsCached(string url) => !string.IsNullOrEmpty(WX.GetCachePath(url));

        /// <summary>将预下载加入该 Bundle 的传输队列。</summary>
        /// <param name="bundle">YooAsset 清单中的资源包条目。</param>
        /// <param name="options">本次下载的重试等选项。</param>
        public override FSDownloadFileOperation DownloadFileAsync(PackageBundle bundle, DownloadFileOptions options)
        {
            string url = RemoteServices.GetRemoteMainURL(bundle.FileName);
            transfers.TryGetValue(bundle.FileName, out var previous);
            var download = new CacheDownload(bundle, url, previous, options.FailedTryAgain);
            Track(bundle.FileName, download);
            return download;
        }

        /// <summary>等待同文件的在途传输，再由 YooAsset 加载 Bundle。</summary>
        /// <param name="bundle">YooAsset 清单中的资源包条目。</param>
        public override FSLoadBundleOperation LoadBundleFile(PackageBundle bundle)
        {
            // Both paths use the SDK cache under the original bundle URL. Join a transfer
            // already in progress before letting YooAsset open and deserialize the bundle.
            var load = base.LoadBundleFile(bundle);
            if (transfers.TryGetValue(bundle.FileName, out var previous) && !previous.IsDone)
                load = new LoadAfterTransfer(previous, load);
            Track(bundle.FileName, load);
            return load;
        }

        /// <summary>记录该文件当前的操作，供后续请求复用或等待。</summary>
        /// <param name="file">参与传输协调的 Bundle 文件名。</param>
        /// <param name="operation">需要跟踪或等待的异步操作。</param>
        private void Track(string file, AsyncOperationBase operation)
        {
            transfers[file] = operation;
            operation.Completed += finished =>
            {
                if (transfers.TryGetValue(file, out var current) && current == finished)
                    transfers.Remove(file);
            };
        }

        /// <summary>等待已有缓存操作结束后启动 YooAsset 的加载操作。</summary>
        private sealed class LoadAfterTransfer : FSLoadBundleOperation
        {
            /// <summary>同文件上一次操作，当前操作等待其结束。</summary>
            private readonly AsyncOperationBase previous;
            /// <summary>前置传输完成后交给 YooAsset 执行的加载操作。</summary>
            private readonly FSLoadBundleOperation load;

            /// <summary>保存前置传输与随后要执行的加载操作。</summary>
            /// <param name="previous">本次操作依赖的前置状态或任务。</param>
            /// <param name="load">读取内容或执行加载的操作。</param>
            internal LoadAfterTransfer(AsyncOperationBase previous, FSLoadBundleOperation load)
            {
                this.previous = previous;
                this.load = load;
            }

            /// <summary>将后续加载注册为子操作，使其纳入 YooAsset 操作管理。</summary>
            internal override void InternalStart() => AddChildOperation(load);

            /// <summary>在 YooAsset 更新循环中推进等待或下载状态。</summary>
            internal override void InternalUpdate()
            {
                if (!previous.IsDone) return;
                load.StartOperation();
                load.UpdateOperation();
                Progress = load.Progress;
                DownloadedBytes = load.DownloadedBytes;
                DownloadProgress = load.DownloadProgress;
                if (!load.IsDone) return;
                Result = load.Result;
                Error = load.Error;
                Status = load.Status;
            }
        }

        /// <summary>将 Bundle 下载到微信文件缓存并管理重试。</summary>
        private sealed class CacheDownload : FSDownloadFileOperation
        {
            /// <summary>微信缓存使用的原始下载地址。</summary>
            private readonly string url;
            /// <summary>同文件上一次操作，当前操作等待其结束。</summary>
            private readonly AsyncOperationBase previous;
            /// <summary>本次下载还允许的重试次数。</summary>
            private int retries;
            /// <summary>允许发起下一次下载尝试的时刻。</summary>
            private float retryAt;
            /// <summary>当前在途的网络请求。</summary>
            private UnityWebRequest request;

            /// <summary>初始化下载地址、同文件的前置操作及重试预算。</summary>
            /// <param name="bundle">YooAsset 清单中的资源包条目。</param>
            /// <param name="url">微信文件缓存使用的完整下载地址。</param>
            /// <param name="previous">本次操作依赖的前置状态或任务。</param>
            /// <param name="retries">首次失败后允许的额外尝试次数。</param>
            internal CacheDownload(PackageBundle bundle, string url, AsyncOperationBase previous, int retries) : base(bundle)
            {
                this.url = url;
                this.previous = previous;
                this.retries = retries;
            }

            /// <summary>初始化阶段留空，等更新循环确认前置操作结束后才创建网络请求。</summary>
            internal override void InternalStart() { }

            /// <summary>在 YooAsset 更新循环中推进等待或下载状态。</summary>
            internal override void InternalUpdate()
            {
                if (previous != null && !previous.IsDone) return;
                if (request == null)
                {
                    if (Time.realtimeSinceStartup < retryAt) return;
                    if (IsCached(url)) { Complete(); return; }
                    request = UnityWebRequest.Get(url);
                    // Weixin SDK cache-only request, as used by YooAsset's Mini Game sample.
                    request.SetRequestHeader("wechatminigame-preload", "1");
                    request.timeout = 30;
                    request.SendWebRequest();
                }
                Progress = DownloadProgress = request.downloadProgress;
                DownloadedBytes = (long)request.downloadedBytes;
                if (!request.isDone) return;
                string error = request.result == UnityWebRequest.Result.Success ? null : request.error;
                request.Dispose();
                request = null;
                if (IsCached(url)) { Complete(); return; }
                if (retries-- > 0) { retryAt = Time.realtimeSinceStartup + 1; return; }
                Error = $"{url}: {error ?? "Weixin did not retain the bundle in its file cache"}";
                Status = EOperationStatus.Failed;
            }

            /// <summary>仅在确认缓存命中后将进度置满并返回下载成功。</summary>
            private void Complete()
            {
                Progress = DownloadProgress = 1;
                DownloadedBytes = Bundle.FileSize;
                Status = EOperationStatus.Succeed;
            }

            /// <summary>终止该文件操作的在途请求。</summary>
            internal override void InternalAbort()
            {
                request?.Abort();
                request?.Dispose();
                request = null;
            }
        }
    }
}
#endif
