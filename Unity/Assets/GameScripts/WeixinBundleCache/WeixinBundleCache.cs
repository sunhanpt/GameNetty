#if !UNITY_EDITOR && (MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Scripting;
using WeChatWASM;
using YooAsset;

namespace GameNetty.Assets
{
    public static class WeixinBundleCache
    {
        public static FileSystemParameters CreateParameters(IRemoteServices remote)
        {
            var parameters = new FileSystemParameters(typeof(WeixinBundleFileSystem).AssemblyQualifiedName, null);
            parameters.AddParameter(FileSystemParametersDefine.REMOTE_SERVICES, remote);
            return parameters;
        }
    }

    [Preserve]
    internal sealed class WeixinBundleFileSystem : DefaultWebRemoteFileSystem
    {
        private readonly Dictionary<string, AsyncOperationBase> transfers = new();

        public override bool NeedDownload(PackageBundle bundle) =>
            !IsCached(RemoteServices.GetRemoteMainURL(bundle.FileName));

        internal static bool IsCached(string url) => !string.IsNullOrEmpty(WX.GetCachePath(url));

        public override FSDownloadFileOperation DownloadFileAsync(PackageBundle bundle, DownloadFileOptions options)
        {
            string url = RemoteServices.GetRemoteMainURL(bundle.FileName);
            transfers.TryGetValue(bundle.FileName, out var previous);
            var download = new CacheDownload(bundle, url, previous, options.FailedTryAgain);
            Track(bundle.FileName, download);
            return download;
        }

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

        private void Track(string file, AsyncOperationBase operation)
        {
            transfers[file] = operation;
            operation.Completed += finished =>
            {
                if (transfers.TryGetValue(file, out var current) && current == finished)
                    transfers.Remove(file);
            };
        }

        private sealed class LoadAfterTransfer : FSLoadBundleOperation
        {
            private readonly AsyncOperationBase previous;
            private readonly FSLoadBundleOperation load;

            internal LoadAfterTransfer(AsyncOperationBase previous, FSLoadBundleOperation load)
            {
                this.previous = previous;
                this.load = load;
            }

            internal override void InternalStart() => AddChildOperation(load);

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

        private sealed class CacheDownload : FSDownloadFileOperation
        {
            private readonly string url;
            private readonly AsyncOperationBase previous;
            private int retries;
            private float retryAt;
            private UnityWebRequest request;

            internal CacheDownload(PackageBundle bundle, string url, AsyncOperationBase previous, int retries) : base(bundle)
            {
                this.url = url;
                this.previous = previous;
                this.retries = retries;
            }

            internal override void InternalStart() { }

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

            private void Complete()
            {
                Progress = DownloadProgress = 1;
                DownloadedBytes = Bundle.FileSize;
                Status = EOperationStatus.Succeed;
            }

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
