using System;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace ET
{
    [EntitySystemOf(typeof(RouterAddressComponent))]
    [FriendOf(typeof(RouterAddressComponent))]
    public static partial class RouterAddressComponentSystem
    {
        [EntitySystem]
        private static void Awake(this RouterAddressComponent self, string address, int port)
        {
            self.RouterManagerHost = address;
            self.RouterManagerPort = port;
            self.RouterManagerOrigin = null;
        }

        public static async ETTask Init(this RouterAddressComponent self)
        {
            if (self.RouterManagerHost.Contains("://"))
            {
                if (!TryGetHttpsOrigin(self.RouterManagerHost, out Uri origin))
                {
                    throw new InvalidDataException("GameNettyRouterHost requires an HTTPS origin with a DNS hostname.");
                }

                self.RouterManagerOrigin = origin;
                self.RouterManagerIPAddress = null;
            }
            else
            {
                self.RouterManagerIPAddress = NetworkHelper.GetHostAddress(self.RouterManagerHost);
            }
            await self.GetAllRouter();
        }

        internal static bool TryGetHttpsOrigin(string host, out Uri origin) =>
            Uri.TryCreate(host, UriKind.Absolute, out origin) &&
            origin.Scheme == Uri.UriSchemeHttps && origin.HostNameType == UriHostNameType.Dns &&
            origin.AbsolutePath == "/" && string.IsNullOrEmpty(origin.UserInfo) &&
            string.IsNullOrEmpty(origin.Query) && string.IsNullOrEmpty(origin.Fragment);

        public static string GetLoginWebSocketUrl(this RouterAddressComponent self, int port)
        {
            Uri origin = self.RouterManagerOrigin;
            return origin == null ? null : new UriBuilder(origin) { Scheme = "wss", Path = $"/ws/{port}" }.Uri.AbsoluteUri;
        }

        private static async ETTask GetAllRouter(this RouterAddressComponent self)
        {
            string origin = self.RouterManagerOrigin?.GetLeftPart(UriPartial.Authority)
                ?? $"http://{self.RouterManagerHost}:{self.RouterManagerPort}";
            string url = $"{origin}/get_router?v={RandomGenerator.RandUInt32()}";
            Log.Debug($"start get router info: {url}");
            string routerInfo = await HttpClientHelper.Get(url);
            Log.Debug($"recv router info: {routerInfo}");

            HttpGetRouterResponse
                httpGetRouterResponse = JsonHelper.ToObject<HttpGetRouterResponse>(routerInfo);
            if (httpGetRouterResponse?.Realms == null || httpGetRouterResponse.Realms.Count == 0)
            {
                throw new InvalidDataException($"RouterManager did not return any Realm addresses: {url}");
            }

            self.Info = httpGetRouterResponse;
            Log.Debug($"start get router info finish: {JsonHelper.ToJson(httpGetRouterResponse)}");

            // 打乱顺序
            RandomGenerator.BreakRank(self.Info.Routers);

            self.WaitTenMinGetAllRouter().Coroutine();
        }

        // 等10分钟再获取一次
        public static async ETTask WaitTenMinGetAllRouter(this RouterAddressComponent self)
        {
            await self.Root().GetComponent<TimerComponent>().WaitAsync(5 * 60 * 1000);
            if (self.IsDisposed)
            {
                return;
            }

            await self.GetAllRouter();
        }

        public static IPEndPoint GetAddress(this RouterAddressComponent self)
        {
            if (self.Info.Routers.Count == 0)
            {
                return null;
            }

            string address = self.Info.Routers[self.RouterIndex++ % self.Info.Routers.Count];
            Log.Info($"get router address: {self.RouterIndex - 1} {address}");
            if (address.StartsWith("127.0.0.1") || address.StartsWith("0.0.0.0"))
            {
                Log.Error($"Router 返回了内网地址 {address}。请在云服务器设置 ET_OUTER_IP=公网IP 后重建 gamenetty-server，并确认 get_router 的 Routers 是公网IP。");
            }
            string[] ss = address.Split(':');
            IPAddress ipAddress = IPAddress.Parse(ss[0]);
            if (self.RouterManagerIPAddress?.AddressFamily == AddressFamily.InterNetworkV6)
            {
                ipAddress = ipAddress.MapToIPv6();
            }

            return new IPEndPoint(ipAddress, int.Parse(ss[1]));
        }

        public static IPEndPoint GetRealmAddress(this RouterAddressComponent self, string account)
        {
            int v = account.Mode(self.Info.Realms.Count);
            string address = self.Info.Realms[v];
            string[] ss = address.Split(':');
            IPAddress ipAddress = IPAddress.Parse(ss[0]);
            //if (self.IPAddress.AddressFamily == AddressFamily.InterNetworkV6)
            //{ 
            //    ipAddress = ipAddress.MapToIPv6();
            //}
            return new IPEndPoint(ipAddress, int.Parse(ss[1]));
        }
    }
}
