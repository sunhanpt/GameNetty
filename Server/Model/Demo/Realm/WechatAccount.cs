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
    public static class WechatAccount
    {
        private const string Prefix = "wechat:";
        private const string RetryMessage = "微信登录凭证校验失败，请重新点击微信登录。";

        [StaticField]
        private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(8)
        };

        public static bool IsReserved(string account) => account.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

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

        [EnableClass]
        private sealed class CodeExchangeResult
        {
            [JsonPropertyName("errcode")]
            public int Error { get; set; }

            [JsonPropertyName("openid")]
            public string OpenId { get; set; }
        }
    }
}
