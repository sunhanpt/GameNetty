using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Text.Json;
using CapybaraRebuild;
using ET;
using MemoryPack;

/// <summary>使用独立测试会话验证本地 Gate 上的登录、读档和命令重试。</summary>
internal static class GateSmoke
{
    /// <summary>对本地路由执行登录、存档和命令并发检查。</summary>
    /// <param name="router">用来取得服务端入口的路由。</param>
    public static async Task Run(Uri router)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
        var catalog = AdventureCatalog.Server;
        var account = "capybara-smoke-" + Guid.NewGuid().ToString("N");
        var cancellation = timeout.Token;
        int rpcId = 0;
        long playerId = 0;

        using var route = JsonDocument.Parse(await http.GetStringAsync(new Uri(router, "/get_router"), cancellation));
        string realmAddress = route.RootElement.EnumerateObject().Single(field =>
            string.Equals(field.Name, "Realms", StringComparison.OrdinalIgnoreCase)).Value[0].GetString();

        G2C_CapybaraAdventure spin;
        using (var gate = await Login())
        {
            var rejected = await Overview(gate, "old");
            Require(rejected.Error == 210103 && rejected.View == null, "Reject outdated overview client");
            var first = await Overview(gate, catalog.Version);
            Require(first.Error == 0 && first.Revision == 0 && first.View?.ResumePhase == (int)Phase.Camp,
                "New player enters camp from overview alone");
            var wrongCatalog = Request(JourneyAction.Snapshot, 0);
            wrongCatalog.CatalogVersion = "old";
            var wrongVersion = await Call(gate, wrongCatalog);
            Require(wrongVersion.Error == 210103 && wrongVersion.StateJson == null, "Catalog mismatch");
            var initial = await Call(gate, Request(JourneyAction.Snapshot, 0));
            Require(initial.Error == 0 && initial.Revision == 0 && Read(initial).run == null, "Initial snapshot");

            var head = await Race(gate, JourneyAction.ReplayOpening, initial.Revision, id: 1);
            var firstSave = Read(head);
            int fee = catalog.Data.chapters.Single(chapter => chapter.id == 1).stamina;
            Require(firstSave.run.phase == Phase.Skill && firstSave.profile.stamina == Read(initial).profile.stamina - fee,
                "Concurrent chapter start charges one entry fee");
            var invalid = await Call(gate, Request(JourneyAction.SelectSkill, head.Revision, int.MaxValue));
            Require(invalid.Error == 210101 && invalid.Revision == head.Revision, "Invalid skill leaves the revision intact");

            head = await AdvanceUntil(gate, head, view => view.HasWheel);
            Require(Read(head).run.stage == 6, "Recorded turntable day");
            head = await Apply(gate, JourneyAction.OpenWheel, head);
            spin = await Apply(gate, JourneyAction.SpinWheel, head);
            Require(Read(spin).run.pendingWheelRewardId != 0 && AdventureCatalog.Read<AdventureResult>(spin.ResultJson).wheelIndex >= 0,
                "Persisted turntable result");
        }
        Console.WriteLine("PASS Router, Realm, Gate, catalog check and simultaneous first writes.");

        using (var resumed = await Login())
        {
            var overview = await Overview(resumed, catalog.Version);
            var profile = await Exchange<C2G_CampProfile, G2C_CampProfile>(resumed,
                new C2G_CampProfile { RpcId = ++rpcId, CatalogVersion = catalog.Version },
                CapybaraMessage.C2G_CampProfile, CapybaraMessage.G2C_CampProfile, cancellation);
            var saved = Read(spin);
            Require(overview.Error == 0 && overview.Revision == spin.Revision &&
                overview.View.ResumePhase == (int)saved.run.phase && overview.View.Gold == saved.profile.gold,
                "Reconnect shows camp and resume state");
            using (var json = JsonDocument.Parse(profile.ProfileJson))
                Require(!json.RootElement.TryGetProperty("run", out _) && profile.Error == 0 && profile.Revision == spin.Revision &&
                    json.RootElement.GetProperty("stamina").GetInt32() == overview.View.Stamina,
                    "Lazy profile excludes run and preserves revision");
            var head = await Call(resumed, Request(JourneyAction.Snapshot, 0));
            Require(head.Error == 0 && head.Revision == spin.Revision && head.StateJson == spin.StateJson, "Restore turntable after reconnect");
            int overviewBytes = MemoryPackSerializer.Serialize(overview).Length;
            int snapshotBytes = MemoryPackSerializer.Serialize(head).Length;
            Require(overviewBytes < snapshotBytes, "Overview is smaller than the pending run");
            Console.WriteLine($"PASS Reconnect MemoryPack payload: camp overview {overviewBytes} bytes, snapshot {snapshotBytes} bytes.");
            head = await Race(resumed, JourneyAction.ResolveWheel, head.Revision);
            Require(Read(head).run.pendingWheelRewardId == 0, "Concurrent turntable claims settle once");
            head = await AdvanceUntil(resumed, head, view => view.Phase == Phase.Battle);
            Require(Read(head).run.stage == 7, "Recorded battle day");

            int previousRound = Read(head).run.round;
            var report = await Race(resumed, JourneyAction.PlayRound, head.Revision);
            var playback = AdventureCatalog.Read<AdventureResult>(report.ResultJson).round;
            Require(playback.number == previousRound + 1 && playback.actions.Length > 0, "Round report and retry");
            head = Read(report).run.phase == Phase.Result ? report : await Apply(resumed, JourneyAction.Abandon, report);
            var settled = await Race(resumed, JourneyAction.ReturnToCamp, head.Revision);
            Require(Read(settled).run == null, "Concurrent settlement returns to camp once");

            using var returned = await Login();
            var persisted = await Call(returned, Request(JourneyAction.Snapshot, 0));
            Require(persisted.Error == 0 && persisted.Revision == settled.Revision && persisted.StateJson == settled.StateJson,
                "Restore settled account after login");
        }
        Console.WriteLine("PASS Stable player ID, reconnect, concurrent turntable and battle commands, and settlement.");

        // 经 Realm 获取进服信息，建立新的 Gate 测试连接。
        async Task<ClientWebSocket> Login()
        {
            using var realm = new ClientWebSocket();
            await realm.ConnectAsync(new Uri("ws://" + realmAddress + "/"), cancellation);
            var ticket = await Exchange<C2R_Login, R2C_Login>(realm,
                new C2R_Login { Account = account, RpcId = ++rpcId },
                OuterMessage.C2R_Login, OuterMessage.R2C_Login, cancellation);
            Require(ticket.Error == 0 && ticket.Key != 0, "Realm login");
            var gate = new ClientWebSocket();
            try
            {
                await gate.ConnectAsync(new Uri("ws://" + ticket.Address + "/"), cancellation);
                var login = await Exchange<C2G_LoginGate, G2C_LoginGate>(gate,
                    new C2G_LoginGate { RpcId = ++rpcId, Key = ticket.Key, GateId = ticket.GateId },
                    OuterMessage.C2G_LoginGate, OuterMessage.G2C_LoginGate, cancellation);
                Require(login.Error == 0 && login.PlayerId != 0, $"Gate login ({login.Error})");
                if (playerId == 0) playerId = login.PlayerId;
                Require(login.PlayerId == playerId, "Stable player ID across logins");
                return gate;
            }
            catch
            {
                gate.Dispose();
                throw;
            }
        }

        // 读取测试玩家的营地首页摘要。
        Task<G2C_CampOverview> Overview(ClientWebSocket gate, string version) =>
            Exchange<C2G_CampOverview, G2C_CampOverview>(gate,
                new C2G_CampOverview { RpcId = ++rpcId, CatalogVersion = version },
                CapybaraMessage.C2G_CampOverview, CapybaraMessage.G2C_CampOverview, cancellation);

        // 创建带预期修订号的冒险测试请求。
        C2G_CapybaraAdventure Request(JourneyAction action, long revision, int id = 0) => new()
        {
            RpcId = ++rpcId,
            CatalogVersion = catalog.Version,
            CommandId = Guid.NewGuid().ToString("N"),
            Action = (int)action,
            ExpectedRevision = revision,
            Id = id
        };

        // 向测试 Gate 发送冒险请求。
        Task<G2C_CapybaraAdventure> Call(ClientWebSocket gate, C2G_CapybaraAdventure request) =>
            Exchange<C2G_CapybaraAdventure, G2C_CapybaraAdventure>(gate, request,
                CapybaraMessage.C2G_CapybaraAdventure, CapybaraMessage.G2C_CapybaraAdventure, cancellation);

        // 提交操作并取得后续检查所用的新快照。
        async Task<G2C_CapybaraAdventure> Apply(ClientWebSocket gate, JourneyAction action, G2C_CapybaraAdventure state, int id = 0)
        {
            var response = await Call(gate, Request(action, state.Revision, id));
            Require(response.Error == 0 && response.Revision == state.Revision + 1, $"{action} ({response.Error})");
            return response;
        }

        // 连续推进测试冒险，直到快照满足指定条件。
        async Task<G2C_CapybaraAdventure> AdvanceUntil(ClientWebSocket gate, G2C_CapybaraAdventure head, Func<Adventure, bool> done)
        {
            for (int step = 0; step < 25; step++)
            {
                var view = new Adventure(catalog.Data, Read(head), null);
                if (done(view)) return head;
                head = view.Phase switch
                {
                    Phase.Trail => await Apply(gate, JourneyAction.Advance, head),
                    Phase.Skill => await Apply(gate, JourneyAction.SelectSkill, head, view.Run.choices[0]),
                    Phase.Event => await Apply(gate, JourneyAction.ResolveEvent, head),
                    _ => throw new InvalidOperationException($"Unexpected journey phase {view.Phase}.")
                };
            }
            throw new InvalidOperationException("Journey checkpoint not reached.");
        }

        // 对同一修订号发起竞争请求，检查命令的并发处理结果。
        async Task<G2C_CapybaraAdventure> Race(ClientWebSocket gate, JourneyAction action, long revision, int id = 0)
        {
            var left = Request(action, revision, id);
            var right = Request(action, revision, id);
            await Write(gate, left, CapybaraMessage.C2G_CapybaraAdventure, cancellation);
            await Write(gate, right, CapybaraMessage.C2G_CapybaraAdventure, cancellation);
            var pair = new[]
            {
                await Receive<G2C_CapybaraAdventure>(gate, CapybaraMessage.G2C_CapybaraAdventure, cancellation),
                await Receive<G2C_CapybaraAdventure>(gate, CapybaraMessage.G2C_CapybaraAdventure, cancellation)
            };
            Require(pair.Select(reply => reply.RpcId).ToHashSet().SetEquals(new[] { left.RpcId, right.RpcId }) &&
                pair.Select(reply => reply.Error).Order().SequenceEqual(new[] { 0, 210104 }) &&
                pair.All(reply => reply.Revision == revision + 1), $"Concurrent {action} has one commit");
            var winner = pair.Single(reply => reply.Error == 0);
            Require(pair.Single(reply => reply.Error != 0).StateJson == winner.StateJson, "Conflict reports the committed snapshot");
            var retry = winner.RpcId == left.RpcId ? left : right;
            retry.RpcId = ++rpcId;
            var replay = await Call(gate, retry);
            Require(replay.Error == 0 && replay.Revision == winner.Revision && replay.StateJson == winner.StateJson &&
                replay.ResultJson == winner.ResultJson, $"{action} retry returns the committed result");
            retry.RpcId = ++rpcId;
            retry.Id++;
            var changed = await Call(gate, retry);
            Require(changed.Error == 210104 && changed.Revision == winner.Revision && changed.ResultJson == null,
                $"{action} changed payload cannot replay");
            return winner;
        }
    }

    /// <summary>从冒险响应的快照正文还原存档。</summary>
    /// <param name="response">需要填充的协议响应。</param>
    private static Save Read(G2C_CapybaraAdventure response) => AdventureCatalog.Read<Save>(response.StateJson);

    /// <summary>写入一条带协议号的请求，再读取并解码预期类型的响应。</summary>
    /// <param name="socket">本次读写使用的测试 WebSocket。</param>
    /// <param name="request">本次处理的请求。</param>
    /// <param name="opcode">协议消息号。</param>
    /// <param name="responseOpcode">预期接收的响应协议号。</param>
    /// <param name="cancellation">控制异步操作取消的信号。</param>
    private static async Task<TResponse> Exchange<TRequest, TResponse>(ClientWebSocket socket, TRequest request,
        ushort opcode, ushort responseOpcode, CancellationToken cancellation) where TRequest : IRequest where TResponse : IResponse
    {
        await Write(socket, request, opcode, cancellation);
        var response = await Receive<TResponse>(socket, responseOpcode, cancellation);
        Require(response.RpcId == request.RpcId, $"Response RPC {request.RpcId}");
        return response;
    }

    /// <summary>向测试 WebSocket 写入带有协议号的请求。</summary>
    /// <param name="socket">本次读写使用的测试 WebSocket。</param>
    /// <param name="request">本次处理的请求。</param>
    /// <param name="opcode">协议消息号。</param>
    /// <param name="cancellation">控制异步操作取消的信号。</param>
    private static Task Write<T>(ClientWebSocket socket, T request, ushort opcode, CancellationToken cancellation)
    {
        var body = MemoryPackSerializer.Serialize(request);
        var packet = new byte[body.Length + sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(packet, opcode);
        body.CopyTo(packet, sizeof(ushort));
        return socket.SendAsync(new ArraySegment<byte>(packet), WebSocketMessageType.Binary, true, cancellation);
    }

    /// <summary>接收并校验指定协议号的服务端响应。</summary>
    /// <param name="socket">本次读写使用的测试 WebSocket。</param>
    /// <param name="opcode">协议消息号。</param>
    /// <param name="cancellation">控制异步操作取消的信号。</param>
    private static async Task<T> Receive<T>(ClientWebSocket socket, ushort opcode, CancellationToken cancellation)
    {
        using var packet = new MemoryStream();
        var buffer = new byte[8192];
        WebSocketReceiveResult frame;
        do
        {
            frame = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellation);
            Require(frame.MessageType == WebSocketMessageType.Binary, $"Expected binary WebSocket response {opcode}");
            packet.Write(buffer, 0, frame.Count);
        } while (!frame.EndOfMessage);

        var bytes = packet.ToArray();
        Require(bytes.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16LittleEndian(bytes) == opcode,
            $"Expected opcode {opcode}");
        return MemoryPackSerializer.Deserialize<T>(bytes.AsSpan(sizeof(ushort)));
    }

    /// <summary>条件不满足时抛出带检查项名称的冒烟测试异常。</summary>
    /// <param name="condition">预期为真的检查条件。</param>
    /// <param name="description">断言失败时输出的说明。</param>
    private static void Require(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }
}
