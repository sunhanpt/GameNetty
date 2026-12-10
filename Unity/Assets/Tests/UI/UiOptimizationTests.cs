#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CapybaraRebuild;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GameNetty.Tests
{
    /// <summary>覆盖低频整页刷新、Prefab 回调重绑和慢网开窗失效三个回归边界。</summary>
    public sealed class UiOptimizationTests
    {
        /// <summary>只有钱包两个字段变化才能走增量刷新，服务端一起修正的进度必须正常展示。</summary>
        [Test]
        public void WalletDeltaRejectsStructuralChanges()
        {
            var before = new Profile { gold = 7, stamina = 1 };
            var after = new Profile { gold = 8, stamina = 2 };
            Assert.IsTrue(CampBalanceUpdate.OnlyBalances(before, after));
            after.chapterProgress.Add(new ChapterProgress { chapter = 1, stage = 2 });
            Assert.IsFalse(CampBalanceUpdate.OnlyBalances(before, after));
            after.chapterProgress.Clear();
            after.inventory.Add(new Reward { id = 24, count = 1 });
            Assert.IsFalse(CampBalanceUpdate.OnlyBalances(before, after));
        }

        /// <summary>推迟下载完成时间，验证双击、来源消失、失败、重试及绑定异常的明确结果。</summary>
        [UnityTest]
        public IEnumerator DelayedOpenHasOneOwner()
        {
            var gate = new UiOpenGate();
            var download = new TaskCompletionSource<bool>();
            bool current = true;
            int opens = 0, errors = 0;
            // 与按钮相同的开窗入口，测试控制准备任务和当前宿主。
            Task<UiOpenResult> Open(Func<Task> prepare) => gate.OpenAsync(prepare, () => current, () => opens++, _ => errors++);
            var pending = Open(() => download.Task);
            Assert.AreEqual(UiOpenResult.Busy, Open(() => Task.CompletedTask).Result);
            current = false;
            gate.CheckSource();
            while (!pending.IsCompleted) yield return null;
            Assert.AreEqual(UiOpenResult.Obsolete, pending.Result);
            Assert.AreEqual(0, opens);
            current = true;
            Assert.AreEqual(UiOpenResult.LoadFailed, Open(() => Task.FromException(new Exception())).Result);
            Assert.AreEqual(UiOpenResult.Opened, Open(() => Task.CompletedTask).Result);
            Assert.AreEqual(UiOpenResult.BindFailed, gate.OpenAsync(() => Task.CompletedTask, () => current,
                () => { current = false; throw new Exception(); }, _ => errors++).Result);
            download.SetException(new Exception("旧来源的迟到错误"));
            Assert.AreEqual(1, opens);
            Assert.AreEqual(2, errors);
        }

        /// <summary>使用项目配置与正式章节窗口验证余额提交，检查列表位置、行实例和出发按钮。</summary>
        [UnityTest]
        public IEnumerator ChapterListSurvivesBalanceCommit()
        {
            var ready = Task.WhenAll(GameAssets.PrepareCatalogAsync(), GameAssets.PrepareAdventureConfigAsync(),
                GameAssets.PrepareUiAsync(GameAssets.UiGroup.Camp), GameAssets.PrepareUiAsync(GameAssets.UiGroup.CampDetails));
            while (!ready.IsCompleted) yield return null;
            ready.GetAwaiter().GetResult();
            var data = GameData.Load();
            var oldGame = new Adventure(data, new Save { profile = new Profile { highest = 15, stamina = 0 } }, null);
            var newGame = new Adventure(data, new Save { profile = new Profile { highest = 15, stamina = oldGame.StaminaLimit, gold = 42 } }, null);
            var oldSnapshot = new ET.AdventureSnapshot(oldGame, 1);
            var root = new GameObject("营地验证", typeof(RectTransform), typeof(Canvas));
            try
            {
                var viewport = (RectTransform)root.transform;
                viewport.sizeDelta = new Vector2(1080, 1920);
                var screen = root.AddComponent<AdventureScreen>();
                screen.enabled = false;
                var host = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/HotUpdate/UI/Views/UiHost.prefab"), viewport).GetComponent<UiHost>();
                var page = host.ReplacePage(AdventureScreen.ViewPrefab(AdventureViewId.Camp));
                var hud = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/HotUpdate/UI/Widgets/PlayerHud.prefab"),
                    page).GetComponent<RectTransform>();
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                // 只替代登录接线，实际窗口绘制和快照绑定使用正式入口。
                void Set(string field, object value) => typeof(AdventureScreen).GetField(field, flags).SetValue(screen, value);
                Set("ui", host);
                Set("portrait", viewport);
                Set("overlay", page);
                Set("playerHud", hud);
                Set("displayed", oldSnapshot);
                Set("widgets", new UiPrefabWidgets(viewport, (image, address, sliced, aspect) => { }));
                host.Navigate(() => typeof(AdventureScreen).GetMethod("DrawChapterPicker", flags).Invoke(screen, null));
                var picker = host.ActiveView;
                var list = picker.GetComponentInChildren<ScrollRect>();
                var firstRow = list.content.GetChild(0);
                var start = picker.GetComponentsInChildren<Button>().Single(button => button.name == "Start selected chapter");
                Assert.IsFalse(start.interactable);
                yield return null;
                Canvas.ForceUpdateCanvases();
                list.verticalNormalizedPosition = 0.4f;
                float position = list.verticalNormalizedPosition;
                Set("displayed", new ET.AdventureSnapshot(newGame, 2));
                var refresh = typeof(AdventureScreen).GetMethod("TryRefreshCampBalances", flags);
                Assert.AreEqual(true, refresh.Invoke(screen, new object[] { oldSnapshot }));
                Assert.AreSame(page, host.Page);
                Assert.AreSame(picker, host.ActiveView);
                Assert.AreSame(firstRow, list.content.GetChild(0));
                Assert.AreEqual(position, list.verticalNormalizedPosition, 0.001f);
                Assert.AreEqual("42", hud.Find("CampCurrencies/Gold/Value").GetComponent<Text>().text);
                Assert.IsTrue(start.interactable);
            }
            finally { Object.Destroy(root); }
            yield return null;
        }

        /// <summary>使用正式热更 Prefab，连续绑定两次并点击，旧回调不能重复收到穿戴和商店意图。</summary>
        [UnityTest]
        public IEnumerator CampViewsReplaceBindings()
        {
            var shop = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/HotUpdate/UI/Views/Shop.prefab")).GetComponent<ShopView>();
            var gear = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/HotUpdate/UI/Views/EquipmentDetails.prefab")).GetComponent<EquipmentDetailsView>();
            try
            {
                int calls = 0;
                shop.Bind(ShopCategory.Equipment, true, 1, () => calls += 100, _ => calls += 100);
                shop.Bind(ShopCategory.Value, false, 1, () => calls++, _ => calls++);
                shop.SetBalances("3/10", 9, 42);
                var wallet = shop.transform.Find("ShopCurrencies");
                wallet.Find("Stamina/Plate").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual("42", wallet.Find("Gold/Value").GetComponent<Text>().text);
                shop.transform.Find("Shop tabs/Tabs 4/Slot 1/Idle").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(2, calls);
                shop.Unbind();
                wallet.Find("Stamina/Plate").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(2, calls);

                // 模拟重复打开同一件装备与切换到背包装备。
                void BindGear(bool worn, Action change) => gear.Bind("测试装备", "攻击 +1", null, null, worn, "穿戴",
                    10, "2/3", false, 1, null, change, null);
                BindGear(true, () => calls += 100);
                BindGear(false, () => calls++);
                var equip = gear.GetComponentsInChildren<Button>().Single(b => b.GetComponentInChildren<Text>()?.text == "穿戴");
                equip.onClick.Invoke();
                Assert.AreEqual(3, calls);
                gear.Unbind();
                equip.onClick.Invoke();
                Assert.AreEqual(3, calls);
            }
            finally
            {
                if (shop != null) Object.Destroy(shop.gameObject);
                if (gear != null) Object.Destroy(gear.gameObject);
            }
            yield return null;
        }
    }
}
#endif
