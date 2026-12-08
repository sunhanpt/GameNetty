using System;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        internal bool IsBattlePrompt => Phase == Phase.Event && Run.eventKind is >= 3 and <= 5 && !HasWheel;

        private void SetWheel()
        {
            Run.wheelId = resources.TryGetValue(Run.resourceId, out var resource) ? resource.wheelId : 0;
            var opening = data.recordedOpening;
            if (Run.legacyQueue && ((Run.chapter == opening.chapter && Run.stage == opening.wheelDay) || Run.eventId == opening.wheelEvent))
            {
                // The legacy queue stores its wheel outcome against the original wheel.
                Run.wheelId = 1;
                Run.wheelOpened = true;
            }
        }

        public static string EventName(int kind)
        {
            switch (kind)
            {
                case 3: return "遭遇战";
                case 4: return "精英挑战";
                case 5: return "首领战";
                case 6: return "技能领悟";
                case 7: return "旅途商店";
                case 8: return "营地休息";
                case 9: return "发现宝箱";
                case 10: return "首领前夕";
                case 11: return "旅途奇遇";
                case 12: return "垂钓点";
                case 13: return "结束垂钓";
                case 2: return "旅途抉择";
                default: return "旅途见闻";
            }
        }

        public WheelDefinition Wheel => Phase == Phase.Event && ActiveChallenge == null && Run.wheelId != 0
            ? data.wheels?.FirstOrDefault(wheel => wheel.id == Run.wheelId) : null;

        public bool HasWheel => Wheel != null;
        internal int JourneySupplyPrice => JourneyBalance.SupplyPrice;
        public bool CanBuyJourneySupplies => Phase == Phase.Event && Run.eventKind == 7 && Run.gold >= JourneySupplyPrice;
        internal bool HasJourneyChoice => Phase == Phase.Event && Run.eventKind is 2 or 7 or 12;
        internal JourneyEventModels JourneyModels => data.journeyEventModels;
        internal JourneyModel CurrentJourneyModel()
        {
            if (Phase != Phase.Event || (!HasJourneyChoice && !HasWheel) || JourneyModels == null) return null;
            int id = Run.eventKind == 7 ? -7 : JourneyModels.bindings.FirstOrDefault(row => row.resourceId == Run.resourceId)?.modelId ?? 0;
            return id == 0 ? null : JourneyModels.models.FirstOrDefault(row => row.id == id);
        }
        public string WheelStory => resources.TryGetValue(Run.resourceId, out var resource) ? resource.wheelStory : null;
        public string WheelAction => resources.TryGetValue(Run.resourceId, out var resource) ? resource.wheelAction : null;

        public void OpenWheel()
        {
            if (!HasWheel || Run.wheelOpened) return;
            Run.wheelOpened = true;
            Commit();
        }

        public void SkipWheel()
        {
            if (!HasWheel || Run.pendingWheelRewardId != 0) return;
            Run.wheelId = 0;
            Run.wheelOpened = false;
            Record("离开了好运转盘。");
            FinishStage();
            Commit();
        }

        public int WheelIndex
        {
            get
            {
                var wheel = Wheel;
                if (wheel == null) return -1;
                int selected = Run.pendingWheelRewardId;
                if (selected == 0 && Run.replayOpening && Run.stage == data.recordedOpening.wheelDay)
                    selected = data.recordedOpening.wheelReward;
                int chosen = Array.FindIndex(wheel.rewards, reward => reward.id == selected);
                if (chosen >= 0) return chosen;

                var random = new SeededRandom(Run.seed, Run.stage, 41);
                int roll = random.Next(wheel.rewards.Sum(reward => Math.Max(0, reward.weight)));
                for (int i = 0; i < wheel.rewards.Length; i++)
                {
                    roll -= Math.Max(0, wheel.rewards[i].weight);
                    if (roll < 0) return i;
                }
                throw new InvalidOperationException("Invalid turntable reward pool.");
            }
        }

        /// <summary>确定转盘表现的落点，保留待结算奖励，让中断后恢复的动画沿用同一次结果。</summary>
        public int BeginWheelSpin()
        {
            int index = WheelIndex;
            if (index < 0) return index;
            int rewardId = Wheel.rewards[index].id;
            if (Run.pendingWheelRewardId == rewardId && Run.wheelOpened) return index;
            Run.pendingWheelRewardId = rewardId;
            Run.wheelOpened = true;
            Commit();
            return index;
        }

        /// <summary>按已保存的转盘结果发放奖励并推进事件，供动画完成后调用。</summary>
        public void ResolveWheel()
        {
            int index = BeginWheelSpin();
            if (index < 0) return;
            var reward = Wheel.rewards[index];
            var fortune = reward.kind == 2 || reward.value == 0 ? JournalFortune.None :
                reward.value < 0 ? JournalFortune.Unlucky : JournalFortune.Lucky;
            string attributes = null;
            if (reward.kind != 2 && reward.value != 0)
            {
                string attribute = reward.target switch
                {
                    "HP" => "HP%",
                    "HPMax" => "HPMax%",
                    "Attack" => "Attack%",
                    "Defense" => "Defence%",
                    "Exp" => "Experience",
                    _ => null
                };
                if (attribute != null) attributes = $"{attribute}={reward.value}";
            }
            Record("好运转盘 · " + reward.label, fortune, attributes);
            if (reward.kind == 2)
            {
                if (int.TryParse(reward.target, out int source))
                {
                    var choices = SkillCandidates(source).ToList();
                    var random = new SeededRandom(Run.seed, Run.stage, 42);
                    var skill = random.Weighted(choices, item => item.weight);
                    if (skill != null) LearnSkill(skill);
                    else Record("暂无可获得的技能。");
                }
            }
            else
            {
                int maxHp = Player().Stat("HPMax");
                switch (reward.target)
                {
                    case "Exp":
                        GrantExperience(reward.value);
                        break;
                    case "HP":
                        Run.hp = Math.Clamp(Run.hp + (int)((long)maxHp * reward.value / 100), 1, maxHp);
                        break;
                    case "Attack":
                    case "Defense":
                    case "HPMax":
                        string key = reward.target == "Defense" ? "Defence" : reward.target;
                        Run.eventAttributes.Add(key + "%=" + reward.value);
                        int nextMax = Math.Max(1, Player().Stat("HPMax"));
                        Run.hp = Math.Clamp(Run.hp + Math.Max(0, nextMax - maxHp), 1, nextMax);
                        break;
                }
            }
            Run.wheelId = Run.pendingWheelRewardId = 0;
            Run.wheelOpened = false;
            if (Phase != Phase.Skill) FinishStage();
            Commit();
        }

        public void ResolveEvent(int choice)
        {
            if (Phase != Phase.Event || choice < 0 || choice > 1) return;
            if (HasWheel)
            {
                if (choice == 0) ResolveWheel();
                else SkipWheel();
                return;
            }
            int kind = Run.eventKind;
            if (choice == 1)
            {
                if (!HasJourneyChoice) return;
                Record(kind switch
                {
                    2 => "绕过了岔路。",
                    7 => "离开了旅途商店。",
                    _ => "离开了垂钓点。"
                });
                FinishStage();
                Commit();
                return;
            }
            if (kind >= 3 && kind <= 5)
            {
                BeginBattle(kind - 2);
                Commit();
                return;
            }
            if (kind == 6 && PrepareSkill(SkillOfferOrigin.Event)) { Commit(); return; }

            int maxHp = Player().Stat("HPMax");
            int before = Run.hp;
            if (kind == 7)
            {
                if (!CanBuyJourneySupplies) return;
                Run.gold -= JourneySupplyPrice;
                Run.hp = Math.Min(maxHp, Run.hp + maxHp / JourneyBalance.SupplyHealDivisor);
                Record("购买补给。", attributes: $"Gold=-{JourneySupplyPrice}|HP={Run.hp - before}");
            }
            else if (kind == 12)
            {
                int roll = new SeededRandom(Run.seed, Run.stage, 13).Next(100);
                int reward = roll < JourneyBalance.FishingChance ? JourneyBalance.FishingBaseGold + roll / JourneyBalance.FishingGoldRollDivisor : 0;
                Run.gold += reward;
                int experience = reward > 0 ? JourneyBalance.FishingWinExperience : JourneyBalance.FishingMissExperience;
                Record(reward > 0 ? "钓到鱼。" : "鱼从钩上溜走了。",
                    reward > 0 ? JournalFortune.Lucky : JournalFortune.Unlucky, $"Gold={reward}|Experience={experience}");
                GrantExperience(experience);
            }
            else if (kind == 8 || kind == 10)
            {
                Run.hp = Math.Min(maxHp, Run.hp + maxHp / JourneyBalance.RestHealDivisor);
                Record(Run.hp == before ? "生命已满。" : "休整完成。", attributes: $"HP={Run.hp - before}");
            }
            else
            {
                int bonus = (kind == 9 ? JourneyBalance.ChestBaseGold : JourneyBalance.EventBaseGold) + new SeededRandom(Run.seed, Run.stage, 9).Next(JourneyBalance.EventGoldRoll);
                var fortune = kind == 9 ? JournalFortune.Great :
                    (resources.TryGetValue(Run.resourceId, out var resource) ? resource.fortuneType : 0) switch
                    {
                        2 => JournalFortune.Lucky,
                        3 => JournalFortune.Great,
                        _ => JournalFortune.None
                    };
                if (kind == 2)
                {
                    var stat = data.stats.ById(Run.stat);
                    if (stat != null)
                    {
                        int previous = Player().Stat("HPMax");
                        Run.eventAttributes.Add(stat.attributes);
                        Run.hp += Math.Max(0, Player().Stat("HPMax") - previous);
                        Record(JournalAttributePrefix + stat.attributes,
                            fortune == JournalFortune.None ? JournalFortune.Lucky : fortune, stat.attributes);
                        fortune = JournalFortune.None;
                    }
                }
                Run.gold += bonus;
                Record(kind == 9 ? "发现宝箱。" : "旅途收获。", fortune,
                    $"Gold={bonus}|Experience={JourneyBalance.EventExperience}");
                GrantExperience(JourneyBalance.EventExperience);
            }
            if (Phase != Phase.Skill) FinishStage();
            Commit();
        }
    }
}
