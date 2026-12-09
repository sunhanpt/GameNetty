using System;
using System.Linq;

namespace CapybaraRebuild
{
    /// <summary>客户端与 Gate 共用的冒险操作编号。协议按整数传输，已有编号必须保持稳定。</summary>
    public enum JourneyAction
    {
        Snapshot = 0,
        Start = 1,
        ReplayOpening = 2,
        SelectCampChapter = 3,
        StartChallenge = 4,
        Sweep = 5,
        Rest = 6,
        Advance = 7,
        ResolveEvent = 8,
        OpenWheel = 9,
        SkipWheel = 10,
        SpinWheel = 11,
        ResolveWheel = 12,
        SelectSkill = 13,
        RefreshSkills = 14,
        ChallengeAlternative = 15,
        OpenChallengeBox = 16,
        PlayRound = 17,
        Abandon = 18,
        ReturnToCamp = 19,
        SettleDaily = 20,
        ClaimActivity = 21,
        ClaimTowerChest = 22,
        EquipPet = 23,
        EquipRelic = 24,
        BuyRelic = 25,
        ChangeEquipment = 26,
        Forge = 27,
        TrainTalent = 28,
        OpenShopChest = 29
    }

    /// <summary>一次玩法操作的输入；具体动作决定如何解释 ID、选项和消耗字段。</summary>
    public readonly struct AdventureCommand
    {
        /// <summary>由双方共用的命令类型，决定其余字段的含义。</summary>
        public readonly JourneyAction Action;
        /// <summary>命令的目标标识、选项、货币、报价和抽取次数；各动作读取自己需要的字段。</summary>
        public readonly int Id, Option, Currency, Cost, Draws;

        /// <summary>记录一次冒险操作及其选项。</summary>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="id">目标条目的标识。</param>
        /// <param name="option">命令的附加选项，含义由动作类型决定。</param>
        /// <param name="currency">支付使用的货币或道具标识。</param>
        /// <param name="cost">本次操作报价或所需消耗。</param>
        /// <param name="draws">本次抽取次数。</param>
        public AdventureCommand(JourneyAction action, int id = 0, int option = 0,
            int currency = 0, int cost = 0, int draws = 0)
        {
            Action = action;
            Id = id;
            Option = option;
            Currency = currency;
            Cost = cost;
            Draws = draws;
        }
    }

    /// <summary>命令引起的表现数据，按动作携带回合战报、奖励或转盘落点。</summary>
    public sealed class AdventureResult
    {
        /// <summary>本次命令产生的回合回放。</summary>
        public RoundPlayback round;
        /// <summary>本次命令发放的奖励明细。</summary>
        public Reward[] rewards;
        /// <summary>转盘落点索引；初始值 -1 表示没有转盘结果。</summary>
        public int wheelIndex = -1;
    }

    /// <summary>可序列化的回合战报，客户端按 actions 的顺序播放服务端已结算的结果。</summary>
    public sealed class RoundPlayback
    {
        /// <summary>回放所属的回合编号。</summary>
        public int number;
        /// <summary>此回合结束后的战斗走向。</summary>
        public BattleRoundOutcome outcome;
        /// <summary>按服务端结算顺序排列的回合动作。</summary>
        public CombatPlayback[] actions;

        /// <summary>在回合报告和可传输的回放结构之间建立映射。</summary>
        public RoundPlayback() { }

        /// <summary>在回合报告和可传输的回放结构之间建立映射。</summary>
        /// <param name="report">玩法层刚结算完的回合报告。</param>
        internal RoundPlayback(BattleRound report)
        {
            number = report.Number;
            outcome = report.Outcome;
            actions = report.Actions.Select(action => new CombatPlayback(action)).ToArray();
        }
    }

    /// <summary>保存一次已经结算的动作，供客户端按战报播放。</summary>
    public sealed class CombatPlayback
    {
        /// <summary>动作的结算类别。</summary>
        public CombatActionKind kind;
        /// <summary>动作来源与目标编号、结算量、目标剩余生命、护盾吸收量和关联技能。</summary>
        public int source, target, amount, targetHp, absorbed, skillId;
        /// <summary>本次动作是否产生暴击。</summary>
        public bool critical;
        /// <summary>播放动作时选用的效果类型。</summary>
        public CombatEffect effect;

        /// <summary>保存单次战斗动作的回放数据。</summary>
        public CombatPlayback() { }

        /// <summary>保存单次战斗动作的回放数据。</summary>
        /// <param name="action">需写入回放的单次结算动作。</param>
        internal CombatPlayback(CombatAction action)
        {
            kind = action.Kind;
            source = action.Source;
            target = action.Target;
            amount = action.Amount;
            targetHp = action.TargetHp;
            absorbed = action.Absorbed;
            skillId = action.SkillId;
            critical = action.Critical;
            effect = action.Effect;
        }

        /// <summary>用传输字段还原可播放的战斗动作。</summary>
        internal CombatAction ToAction() =>
            new CombatAction(kind, source, target, amount, targetHp, absorbed, critical, effect, skillId);
    }

    public sealed partial class Adventure
    {
        /// <summary>分派冒险命令。状态未改变且没有可重播的转盘结果时返回 null，由调用方拒绝本次操作。</summary>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        public AdventureResult Execute(AdventureCommand command, int seed)
        {
            int previousChangeCount = ChangeCount;
            var result = new AdventureResult();
            switch (command.Action)
            {
                case JourneyAction.Start: Start(command.Id, seed); break;
                case JourneyAction.ReplayOpening:
                    if (command.Id == data.recordedOpening?.chapter) Start(command.Id, data.recordedOpening.seed, true);
                    break;
                case JourneyAction.SelectCampChapter: SelectCampChapter(command.Id); break;
                case JourneyAction.StartChallenge: StartChallenge(command.Option, command.Id, seed); break;
                case JourneyAction.Sweep: Sweep(command.Id, seed); break;
                case JourneyAction.Rest: RestAtCamp(); break;
                case JourneyAction.Advance:
                    if (Phase != Phase.Trail) break;
                    Advance();
                    if (Phase == Phase.Event && !HasWheel && !HasJourneyChoice && !IsBattlePrompt && Run.eventKind != 8)
                        ResolveEvent(0);
                    break;
                case JourneyAction.ResolveEvent:
                    if ((uint)command.Option <= 1 && !HasWheel) ResolveEvent(command.Option);
                    break;
                case JourneyAction.OpenWheel: OpenWheel(); break;
                case JourneyAction.SkipWheel: SkipWheel(); break;
                case JourneyAction.SpinWheel: result.wheelIndex = BeginWheelSpin(); break;
                case JourneyAction.ResolveWheel:
                    if (HasWheel && Run.pendingWheelRewardId != 0) ResolveWheel();
                    break;
                case JourneyAction.SelectSkill: SelectSkill(command.Id); break;
                case JourneyAction.RefreshSkills: RefreshSkillChoices(); break;
                case JourneyAction.ChallengeAlternative: ChooseChallengeAlternative(); break;
                case JourneyAction.OpenChallengeBox: OpenChallengeBox(); break;
                case JourneyAction.PlayRound:
                    if (PlayRound() is BattleRound round) result.round = new RoundPlayback(round);
                    break;
                case JourneyAction.Abandon: Abandon(); break;
                case JourneyAction.ReturnToCamp: ReturnToCamp(); break;
                case JourneyAction.SettleDaily: SettleDaily(); break;
                case JourneyAction.ClaimActivity: ClaimActivity(command.Id); break;
                case JourneyAction.ClaimTowerChest: ClaimTowerChest(command.Id); break;
                case JourneyAction.EquipPet: EquipPet(command.Id); break;
                case JourneyAction.EquipRelic: EquipRelic(command.Option, command.Id); break;
                case JourneyAction.BuyRelic: BuyRelic(command.Option, command.Id); break;
                case JourneyAction.ChangeEquipment: ChangeEquipment(command.Option, command.Id); break;
                case JourneyAction.Forge: Forge(); break;
                case JourneyAction.TrainTalent: TrainTalentAttribute(command.Id); break;
                case JourneyAction.OpenShopChest:
                    var chest = CampStock?.chests?.FirstOrDefault(item => item.id == command.Id);
                    if (chest != null)
                        result.rewards = OpenEquipmentChest(chest, seed, (command.Currency, command.Cost, command.Draws));
                    break;
            }

            // A resumed wheel already has a saved target and can replay its presentation.
            return ChangeCount != previousChangeCount || result.wheelIndex >= 0 ? result : null;
        }
    }
}
