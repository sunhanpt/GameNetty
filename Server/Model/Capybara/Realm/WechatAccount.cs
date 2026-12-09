using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace ET.Server
{
    /// <summary>在服务端把微信临时凭证解析为可用于游戏登录的账号。</summary>
    public static class WechatAccount
    {
        /// <summary>微信身份转换为游戏账号时使用的保留前缀。</summary>
        private const string Prefix = "wechat:";
        /// <summary>微信身份校验暂时失败时返回的提示。</summary>
        private const string RetryMessage = "微信登录凭证校验失败，请重新点击微信登录。";

        /// <summary>供服务端复用的微信接口 HTTP 客户端。</summary>
        [StaticField]
        private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(8)
        };

        /// <summary>检查账号是否属于微信登录保留命名空间。</summary>
        /// <param name="account">用于登录的游戏账号。</param>
        public static bool IsReserved(string account) => account.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>验证临时凭证并解析游戏使用的微信身份。</summary>
        /// <param name="code">wx.login 取得的一次性凭证，用于服务端换取 OpenID。</param>
        public static async Task<(string Account, string Message)> VerifyAsync(string code)
        {
            if (string.IsNullOrWhiteSpace(code) || code.Length > 256)
                return (null, RetryMessage);

            string appId = Environment.GetEnvironmentVariable("ET_WECHAT_APP_ID")?.Trim();
            string secret = Environment.GetEnvironmentVariable("ET_WECHAT_APP_SECRET")?.Trim();
            if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(secret))
                return (null, "服务器尚未配置微信登录，请联系管理员。");

            return await ExchangeAsync(Client, appId, secret, code);
        }

        /// <summary>调用微信接口用临时凭证换取用户标识。</summary>
        /// <param name="client">执行当前请求的客户端。</param>
        /// <param name="appId">当前小游戏的微信 AppID。</param>
        /// <param name="secret">服务端调用微信身份接口使用的密钥。</param>
        /// <param name="code">wx.login 取得的一次性凭证，用于服务端换取 OpenID。</param>
        private static async Task<(string Account, string Message)> ExchangeAsync(HttpClient client, string appId, string secret, string code)
        {
            try
            {
                string url = "https://api.weixin.qq.com/sns/jscode2session?grant_type=authorization_code" +
                    $"&appid={Uri.EscapeDataString(appId)}&secret={Uri.EscapeDataString(secret)}&js_code={Uri.EscapeDataString(code)}";
                using HttpResponseMessage response = await client.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    Log.Warning($"WeChat code exchange returned HTTP {(int)response.StatusCode}.");
                    return (null, RetryMessage);
                }

                var result = JsonSerializer.Deserialize<CodeExchangeResult>(await response.Content.ReadAsStringAsync());
                if (result == null || result.Error != 0 || string.IsNullOrWhiteSpace(result.OpenId))
                {
                    Log.Warning($"WeChat code exchange rejected the login (errcode={result?.Error}).");
                    return (null, RetryMessage);
                }

                byte[] identity = Encoding.UTF8.GetBytes(appId + "\n" + result.OpenId);
                return (Prefix + Convert.ToHexString(SHA256.HashData(identity)), null);
            }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or IOException)
            {
                Log.Warning($"WeChat code exchange failed ({error.GetType().Name}).");
                return (null, RetryMessage);
            }
        }

        /// <summary>对应微信临时凭证换取身份接口的返回字段。</summary>
        [EnableClass]
        private sealed class CodeExchangeResult
        {
            /// <summary>微信接口返回的 errcode。</summary>
            [JsonPropertyName("errcode")]
            public int Error { get; set; }

            /// <summary>微信返回的当前小游戏用户标识。</summary>
            [JsonPropertyName("openid")]
            public string OpenId { get; set; }
        }
    }
}
