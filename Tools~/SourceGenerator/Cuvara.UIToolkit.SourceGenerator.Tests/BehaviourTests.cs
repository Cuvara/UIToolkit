namespace Cuvara.UIToolkit.SourceGenerator.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.Loader;
    using System.Threading;
    using Xunit;

    /// <summary>
    /// The generated code, compiled and run against the stubs: the setter raises only on change,
    /// AlsoNotify names follow in order, the hook runs once, commands are created once and wired
    /// to the method, the CanExecute member and the Lifetime token. The real types are covered by
    /// the package's Unity tests; this pins the generated wiring itself.
    /// </summary>
    public sealed class BehaviourTests
    {
        private const string Input = @"
using System.Threading;
using Cuvara.UIToolkit.Flow;
using Cuvara.UIToolkit.ViewModel;
using Cysharp.Threading.Tasks;

namespace Game.UI
{
    public partial class WalletViewModel : BaseScreenViewModel
    {
        [ObservableProperty(nameof(Caption), nameof(Rich))] private int gold;

        public string Caption => this.gold.ToString();
        public bool Rich => this.gold > 100;
        public int HookCalls;
        public int LastHookValue;
        public string Log = """";
        public CancellationToken SeenToken;

        partial void OnGoldChanged(int value) { this.HookCalls++; this.LastHookValue = value; }

        [UICommand(CanExecute = nameof(Rich))] private void Spend() => this.Log += ""spend;"";
        [UICommand] private void Pick(string id) => this.Log += ""pick:"" + id + "";"";
        [UICommand] private UniTask SyncAsync() { this.Log += ""sync;""; return default; }
        [UICommand] private UniTask Buy(string id, CancellationToken ct) { this.Log += ""buy:"" + id + "";""; this.SeenToken = ct; return default; }
    }
}
";

        [Fact]
        public void GeneratedMembersBehave()
        {
            var outcome = Harness.Run(Input);
            Harness.AssertCompilesClean(outcome);

            var context = new AssemblyLoadContext("behaviour", isCollectible: true);
            try
            {
                using var stream = new MemoryStream();
                var emit = outcome.Output.Emit(stream);
                Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
                stream.Position = 0;
                var assembly = context.LoadFromStream(stream);

                var type = assembly.GetType("Game.UI.WalletViewModel");
                var vm = Activator.CreateInstance(type);
                var raised = (List<string>)type.BaseType.BaseType.GetField("Raised").GetValue(vm);
                var gold = type.GetProperty("Gold");

                // [CreateProperty] on the generated property.
                Assert.Contains(gold.GetCustomAttributes(), a => a.GetType().FullName == "Unity.Properties.CreatePropertyAttribute");

                gold.SetValue(vm, 150);
                Assert.Equal(new[] { "Gold", "Caption", "Rich" }, raised);
                Assert.Equal(1, (int)type.GetField("HookCalls").GetValue(vm));
                Assert.Equal(150, (int)type.GetField("LastHookValue").GetValue(vm));

                raised.Clear();
                gold.SetValue(vm, 150);
                Assert.Empty(raised);
                Assert.Equal(1, (int)type.GetField("HookCalls").GetValue(vm));

                // Commands: one instance, wired to the method, CanExecute and Lifetime.
                var spendCommand = type.GetProperty("SpendCommand");
                var spend = spendCommand.GetValue(vm);
                Assert.Same(spend, spendCommand.GetValue(vm));
                Assert.Equal("Cuvara.UIToolkit.ViewModel.UICommand", spend.GetType().FullName);
                ((Action)spend.GetType().GetField("Run").GetValue(spend))();
                Assert.True(((Func<bool>)spend.GetType().GetField("CanRun").GetValue(spend))());

                var pick = type.GetProperty("PickCommand").GetValue(vm);
                Assert.Equal("Cuvara.UIToolkit.ViewModel.UICommand`1", pick.GetType().GetGenericTypeDefinition().FullName);
                Assert.Equal(typeof(string), pick.GetType().GetGenericArguments().Single());
                ((Action<string>)pick.GetType().GetField("Run").GetValue(pick))("a");

                var sync = type.GetProperty("SyncCommand").GetValue(vm);
                Assert.Equal("Cuvara.UIToolkit.ViewModel.AsyncUICommand", sync.GetType().FullName);
                var syncRun = (Delegate)sync.GetType().GetField("Run").GetValue(sync);
                syncRun.DynamicInvoke(CancellationToken.None);
                Assert.Null(sync.GetType().GetField("CanRun").GetValue(sync));

                var buy = type.GetProperty("BuyCommand").GetValue(vm);
                Assert.Equal("Cuvara.UIToolkit.ViewModel.AsyncUICommand`1", buy.GetType().GetGenericTypeDefinition().FullName);
                Assert.Equal(typeof(string), buy.GetType().GetGenericArguments().Single());
                var lifetime = (Func<CancellationToken>)buy.GetType().GetField("Lifetime").GetValue(buy);
                var source = (CancellationTokenSource)type.BaseType.GetField("LifetimeSource").GetValue(vm);
                Assert.Equal(source.Token, lifetime());
                var buyRun = (Delegate)buy.GetType().GetField("Run").GetValue(buy);
                buyRun.DynamicInvoke("b", source.Token);
                Assert.Equal(source.Token, (CancellationToken)type.GetField("SeenToken").GetValue(vm));

                Assert.Equal("spend;pick:a;sync;buy:b;", (string)type.GetField("Log").GetValue(vm));
                Assert.Same(buy, type.GetProperty("BuyCommand").GetValue(vm));
                Assert.True(type.GetProperties().Where(p => p.Name.EndsWith("Command", StringComparison.Ordinal)).All(p => p.GetSetMethod() == null));
            }
            finally
            {
                context.Unload();
            }
        }
    }
}
