using System;
using System.Net;


namespace ET.Server
{
	[MessageSessionHandler(SceneType.Realm)]
	public class C2R_LoginHandler : MessageSessionHandler<C2R_Login, R2C_Login>
	{
		protected override async ETTask Run(Session session, C2R_Login request, R2C_Login response)
		{
			if (string.IsNullOrWhiteSpace(request.Account) || WechatAccount.IsReserved(request.Account.Trim()))
			{
				response.Error = ErrorCore.ERR_RpcFail;
				response.Message = "请输入有效的冒险账号。";
				return;
			}

			await IssueGateTicket(session, request.Account, response);
		}

		internal static async ETTask IssueGateTicket(Session session, string account, R2C_Login response)
		{
			long instanceId = session.InstanceId;
			StartSceneConfig config = RealmGateAddressHelper.GetGate(session.Zone(), account);
			Log.Debug($"gate address: {config}");
			
			// 向gate请求一个key,客户端可以拿着这个key连接gate
			R2G_GetLoginKey r2GGetLoginKey = R2G_GetLoginKey.Create();
			r2GGetLoginKey.Account = account;
			G2R_GetLoginKey g2RGetLoginKey = (G2R_GetLoginKey) await session.Fiber().Root.GetComponent<MessageSender>().Call(
				config.ActorId, r2GGetLoginKey);
			if (session.InstanceId != instanceId)
				return;

			response.Address = config.InnerIPPort.ToString();
			response.Key = g2RGetLoginKey.Key;
			response.GateId = g2RGetLoginKey.GateId;
			
			CloseSession(session).Coroutine();
		}

		internal static async ETTask CloseSession(Session session)
		{
			long instanceId = session.InstanceId;
			await session.Root().GetComponent<TimerComponent>().WaitAsync(1000);
			if (session.InstanceId == instanceId)
				session.Dispose();
		}
	}
}
