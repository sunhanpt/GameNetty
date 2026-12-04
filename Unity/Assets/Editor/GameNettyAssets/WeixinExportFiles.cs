using System.IO;
using UnityEngine;
using WeChatWASM;

namespace GameNetty.Editor
{
    public sealed class WeixinExportFiles : LifeCycleBase
    {
        public override void exportDone()
        {
            const string fileName = "check-update.js";
            string plugins = Path.Combine(WXConvertCore.config.ProjectConf.DST, WXConvertCore.miniGameDir, "plugins");
            string destination = Path.Combine(plugins, fileName);
            if (File.Exists(destination))
                return;

            // The converter removes this file when update prompts are disabled, but DevTools may still compile it.
            string source = Path.Combine(UnityUtil.GetWxSDKRootPath(), "Runtime", "wechat-default", "plugins", fileName);
            Directory.CreateDirectory(plugins);
            File.Copy(source, destination);
            Debug.Log($"[GameNetty] 微信小游戏导出已补齐 plugins/{fileName}。");
        }
    }
}
