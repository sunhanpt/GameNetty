using System.IO;
using UnityEngine;
using WeChatWASM;

namespace GameNetty.Editor
{
    /// <summary>在微信转换器导出完毕时补齐开发者工具需要的脚本路径。</summary>
    public sealed class WeixinExportFiles : LifeCycleBase
    {
        /// <summary>在微信导出完成回调中检查项目所需的脚本文件。</summary>
        public override void exportDone()
        {
            var config = WXConvertCore.config;
            string output = Path.Combine(config.ProjectConf.DST, WXConvertCore.miniGameDir);
            string template = Path.Combine(UnityUtil.GetWxSDKRootPath(), "Runtime", "wechat-default");
            RestoreUpdateScript(template, output);

            if (!config.SDKOptions.UseFriendRelation)
                KeepOpenDataScriptPaths(template, output);
        }

        /// <summary>补齐微信更新检查脚本。</summary>
        /// <param name="template">实例化时使用的界面模板。</param>
        /// <param name="output">本次输出的目标。</param>
        private static void RestoreUpdateScript(string template, string output)
        {
            const string fileName = "check-update.js";
            string plugins = Path.Combine(output, "plugins");
            string destination = Path.Combine(plugins, fileName);
            if (File.Exists(destination))
                return;

            // The converter removes this file when update prompts are disabled, but DevTools may still compile it.
            string source = Path.Combine(template, "plugins", fileName);
            Directory.CreateDirectory(plugins);
            File.Copy(source, destination);
            Debug.Log($"[GameNetty] 微信小游戏导出已补齐 plugins/{fileName}。");
        }

        /// <summary>处理关闭开放数据域时开发者工具仍会访问的脚本路径。</summary>
        /// <param name="template">实例化时使用的界面模板。</param>
        /// <param name="output">本次输出的目标。</param>
        private static void KeepOpenDataScriptPaths(string template, string output)
        {
            string source = Path.Combine(template, "open-data");
            if (!Directory.Exists(source))
                return;

            // DevTools can retain the file list from a prior export after the SDK disables open data.
            int restored = 0;
            foreach (string script in Directory.EnumerateFiles(source, "*.js", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(output, "open-data", Path.GetRelativePath(source, script));
                if (File.Exists(destination))
                    continue;

                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.WriteAllText(destination, "// Open data is disabled in this export.\n");
                restored++;
            }

            if (restored > 0)
                Debug.Log($"[GameNetty] 微信小游戏导出已补齐 {restored} 个关闭开放数据域后的脚本路径。");
        }
    }
}
