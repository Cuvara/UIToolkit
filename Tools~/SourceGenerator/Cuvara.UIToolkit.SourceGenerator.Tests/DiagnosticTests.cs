namespace Cuvara.UIToolkit.SourceGenerator.Tests
{
    using System;
    using System.Linq;
    using Microsoft.CodeAnalysis;
    using Xunit;

    /// <summary>
    /// Every misuse is a CUVUI diagnostic at the offending line, nothing is generated for the bad
    /// member (or class), and the rest still generates and compiles: misuse never produces broken
    /// code.
    /// </summary>
    public sealed class DiagnosticTests
    {
        private const string Usings = @"using System.Threading;
using Cuvara.UIToolkit.Flow;
using Cuvara.UIToolkit.ViewModel;
using Cysharp.Threading.Tasks;
";

        // ---- CUVUI001 ----

        [Fact]
        public void NotPartialClass() => Check(
            @"namespace Game { public class WalletViewModel : BindableViewModel // here
{ [ObservableProperty] private int gold; [UICommand] private void Go() { } } }",
            "CUVUI001", "// here", absent: new[] { "Gold", "GoCommand" }, expectFile: false);

        [Fact]
        public void NotPartialContainingType() => Check(
            @"namespace Game {
public class Outer // here
{
    public partial class WalletViewModel : BindableViewModel { [ObservableProperty] private int gold; }
} }",
            "CUVUI001", "// here", absent: new[] { "Gold" }, expectFile: false);

        // ---- CUVUI002 ----

        [Fact]
        public void NotBindableViewModel() => Check(
            @"namespace Game { public partial class Plain // here
{ [ObservableProperty] private int gold; [UICommand] private void Go() { } } }",
            "CUVUI002", "// here", absent: new[] { "Gold", "GoCommand" }, expectFile: false);

        [Fact]
        public void StructIsNotBindableViewModel() => Check(
            @"namespace Game { public partial struct Plain // here
{ [ObservableProperty] private int gold; } }",
            "CUVUI002", "// here", absent: new[] { "Gold" }, expectFile: false);

        // ---- CUVUI003 ----

        [Fact]
        public void ClashWithExistingProperty() => Check(
            @"namespace Game { public partial class Vm : BindableViewModel {
    [ObservableProperty] private int gold; // here
    public int Gold => 1;
    [ObservableProperty] private int gems;
} }",
            "CUVUI003", "// here", absent: new[] { "this.gold" }, present: new[] { "public global::System.Int32 Gems" });

        [Fact]
        public void ClashBetweenTwoGeneratedProperties() => Check(
            @"namespace Game { public partial class Vm : BindableViewModel {
    [ObservableProperty] private int gold;
    [ObservableProperty] private int _gold; // here
} }",
            "CUVUI003", "// here", absent: new[] { "this._gold" }, present: new[] { "this.gold" });

        [Fact]
        public void ClashWithInheritedMember() => Check(
            @"namespace Game { public partial class Vm : BaseScreenViewModel {
    [ObservableProperty] private CancellationToken lifetime; // here
    [ObservableProperty] private int gems;
} }",
            "CUVUI003", "// here", absent: new[] { "this.lifetime" }, present: new[] { "Gems" });

        [Fact]
        public void ClashWithFieldItself() => Check(
            @"namespace Game { public partial class Vm : BindableViewModel {
    [ObservableProperty] private int Gold; // here
} }",
            "CUVUI003", "// here", absent: new[] { "this.Gold" }, expectFile: false);

        [Fact]
        public void ClashWithNonPartialHook() => Check(
            @"namespace Game { public partial class Vm : BindableViewModel {
    [ObservableProperty] private int gold; // here
    private void OnGoldChanged(int value) { }
    [ObservableProperty] private int gems;
} }",
            "CUVUI003", "// here", absent: new[] { "this.gold" }, present: new[] { "OnGemsChanged" });

        [Fact]
        public void ClashWithExistingCommand() => Check(
            @"namespace Game { public partial class Vm : BindableViewModel {
    public UICommand SaveCommand => null;
    [UICommand] private void Save() { } // here
    [UICommand] private void Load() { }
} }",
            "CUVUI003", "// here", absent: new[] { "this.Save" }, present: new[] { "LoadCommand" });

        [Fact]
        public void ClashWithCommandField() => Check(
            @"namespace Game { public partial class Vm : BindableViewModel {
    private int saveCommand;
    [UICommand] private void Save() { } // here
} }",
            "CUVUI003", "// here", absent: new[] { "SaveCommand" }, expectFile: false);

        [Fact]
        public void ClashBetweenSyncAndAsyncNames() => Check(
            @"namespace Game { public partial class Vm : BindableViewModel {
    [UICommand] private void Save() { }
    [UICommand] private UniTask SaveAsync() => default; // here
} }",
            "CUVUI003", "// here", absent: new[] { "this.SaveAsync" }, present: new[] { "this.Save" });

        // ---- CUVUI004 ----

        [Theory]
        [InlineData("private static int gold;", "static")]
        [InlineData("private readonly int gold;", "readonly")]
        [InlineData("private const int gold = 1;", "const")]
        [InlineData("private int _;", "valid property name")]
        [InlineData("private int m_;", "valid property name")]
        [InlineData("private int _1st;", "valid property name")]
        public void InvalidField(string declaration, string reason)
        {
            var diagnostic = Check(
                "namespace Game { public partial class Vm : BindableViewModel {\n    [ObservableProperty] " + declaration + " // here\n    [ObservableProperty] private int gems;\n} }",
                "CUVUI004", "// here", absent: new[] { "this.gold", "this._" }, present: new[] { "Gems" });
            Assert.Contains(reason, diagnostic.GetMessage(), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("private Secret value;", "Game.Vm.Secret")]
        [InlineData("private SecretValue? value;", "Game.Vm.SecretValue")]
        [InlineData("private Secret[] value;", "Game.Vm.Secret")]
        [InlineData("private System.Collections.Generic.List<Secret> value;", "Game.Vm.Secret")]
        [InlineData("private (int Count, Secret Item) value;", "Game.Vm.Secret")]
        [InlineData("private Hidden value;", "Game.Hidden")]
        [InlineData("private Hidden.Inner value;", "Game.Hidden")]
        public void FieldTypeLessAccessibleThanGeneratedProperty(string declaration, string type)
        {
            // A public property of that type would be CS0053 in the generated file.
            var diagnostic = Check(
                "namespace Game {\ninternal sealed class Hidden { public sealed class Inner { } }\npublic partial class Vm : BindableViewModel {\n    private sealed class Secret { }\n    private struct SecretValue { }\n    [ObservableProperty] " + declaration + " // here\n    [ObservableProperty] private int gems;\n} }",
                "CUVUI004", "// here", absent: new[] { "this.value" }, present: new[] { "Gems" });
            Assert.Contains("'" + type + "', which is less accessible than the generated public property 'Value'", diagnostic.GetMessage(), StringComparison.Ordinal);
        }

        // ---- CUVUI005 ----

        [Theory]
        [InlineData("private void Go(Secret value) { }")]
        [InlineData("private void Go(Secret[] value) { }")]
        [InlineData("private void Go(System.Collections.Generic.List<Hidden> value) { }")]
        [InlineData("private UniTask Go(Secret value) => default;")]
        [InlineData("private UniTask Go(Hidden value, CancellationToken cancellationToken) => default;")]
        public void CommandParameterLessAccessibleThanGeneratedCommand(string declaration)
        {
            // The command property is public and its type argument is the parameter type.
            var diagnostic = Check(
                "namespace Game {\ninternal sealed class Hidden { }\npublic partial class Vm : BindableViewModel {\n    private sealed class Secret { }\n    [UICommand] " + declaration + " // here\n    [UICommand] private void Stop() { }\n} }",
                "CUVUI005", "// here", absent: new[] { "GoCommand" }, present: new[] { "StopCommand" });
            Assert.Contains("parameter 'value' uses", diagnostic.GetMessage(), StringComparison.Ordinal);
            Assert.Contains("less accessible than the generated public command property", diagnostic.GetMessage(), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("", "public int Count { [UICommand] get => 0; } // here", "property accessor")]
        [InlineData("", "public int Count { get => 0; [UICommand] set { } } // here", "property accessor")]
        [InlineData("", "public event System.Action Changed { [UICommand] add { } remove { } } // here", "event accessor")]
        [InlineData(", System.IDisposable", "[UICommand] void System.IDisposable.Dispose() { } // here", "explicit interface implementation")]
        [InlineData("", "[UICommand] public static Vm operator +(Vm a, Vm b) => a; // here", "an operator")]
        [InlineData("", "[UICommand] public static explicit operator int(Vm v) => 0; // here", "an operator")]
        [InlineData("", "[UICommand] ~Vm() { } // here", "a finalizer")]
        public void CommandOnMemberThatIsNotAnOrdinaryMethod(string baseList, string declaration, string reason)
        {
            // AttributeTargets.Method lets the compiler accept these; the generator must not
            // ignore them silently.
            var diagnostic = Check(
                "namespace Game { public partial class Vm : BindableViewModel" + baseList + " {\n    " + declaration + "\n    [UICommand] private void Stop() { }\n} }",
                "CUVUI005", "// here", absent: new[] { "get_Count", "set_Count", "add_Changed", "Dispose", "op_", "Finalize" }, present: new[] { "StopCommand" });
            Assert.Contains(reason, diagnostic.GetMessage(), StringComparison.Ordinal);
        }

        [Fact]
        public void CommandOnLocalFunction()
        {
            var diagnostic = Check(
                @"namespace Game { public partial class Vm : BindableViewModel {
    private void Run() { [UICommand] void Go() { } Go(); } // here
    [UICommand] private void Stop() { }
} }",
                "CUVUI005", "// here", absent: new[] { "GoCommand" }, present: new[] { "StopCommand" });
            Assert.Contains("local function", diagnostic.GetMessage(), StringComparison.Ordinal);
        }

        [Fact]
        public void CommandOnLocalFunctionOfAClassWithoutOtherAttributes()
        {
            // No class model exists for this class; the diagnostic still comes, and no file.
            Check(
                @"namespace Game { public class Plain {
    private void Run() { [UICommand] void Go() { } Go(); } // here
} }",
                "CUVUI005", "// here", absent: new[] { "GoCommand" }, expectFile: false);
        }

        [Theory]
        [InlineData("private static void Go() { }", "static")]
        [InlineData("private void Go<T>() { }", "generic")]
        [InlineData("private void Go(ref int x) { }", "ref, out or in")]
        [InlineData("private void Go(out int x) { x = 0; }", "ref, out or in")]
        [InlineData("private void Go(in int x) { }", "ref, out or in")]
        [InlineData("private void Go(int a, int b) { }", "at most one parameter")]
        [InlineData("private int Go() => 0;", "only void and")]
        [InlineData("private UniTask<int> Go() => default;", "only void and")]
        [InlineData("private System.Threading.Tasks.Task Go() => null;", "only void and")]
        [InlineData("private UniTask Go(int a, int b) => default;", "CancellationToken")]
        [InlineData("private UniTask Go(int a, CancellationToken b, int c) => default;", "at most a parameter")]
        public void UnsupportedCommandMethod(string declaration, string reason)
        {
            var diagnostic = Check(
                "namespace Game { public partial class Vm : BindableViewModel {\n    [UICommand] " + declaration + " // here\n    [UICommand] private void Stop() { }\n} }",
                "CUVUI005", "// here", absent: new[] { "GoCommand" }, present: new[] { "StopCommand" });
            Assert.Contains(reason, diagnostic.GetMessage(), StringComparison.Ordinal);
        }

        // ---- CUVUI006 ----

        [Theory]
        [InlineData("\"Missing\"", "")]
        [InlineData("nameof(Count)", "public int Count => 0;")]
        [InlineData("nameof(Check)", "private bool Check(int x) => true;")]
        [InlineData("nameof(Shared)", "private static bool Shared => true;")]
        [InlineData("\"\"", "")]
        public void InvalidCanExecute(string canExecute, string member) => Check(
            "namespace Game { public partial class Vm : BindableViewModel {\n    " + member + "\n    [UICommand(CanExecute = " + canExecute + ")] // here\n    private void Go() { }\n    [UICommand] private void Stop() { }\n} }",
            "CUVUI006", "// here", absent: new[] { "GoCommand" }, present: new[] { "StopCommand" });

        // ---- CUVUI007 (warning: still generated) ----

        [Fact]
        public void UnknownAlsoNotifyIsAWarningAndStillGenerates()
        {
            var diagnostic = Check(
                @"namespace Game { public partial class Vm : BindableViewModel {
    [ObservableProperty(""Nope"", nameof(Caption))] // here
    private int gold;
    public string Caption => """";
} }",
                "CUVUI007", "// here", absent: Array.Empty<string>(), present: new[] { "this.Notify(\"Nope\");", "this.Notify(\"Caption\");" });
            Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        }

        [Fact]
        public void AlsoNotifyMayNameAGeneratedProperty()
        {
            var outcome = Harness.Run(Usings + @"namespace Game { public partial class Vm : BindableViewModel {
    [ObservableProperty(nameof(Gems))] private int gold;
    [ObservableProperty] private int gems;
} }");
            Assert.Empty(outcome.GeneratorDiagnostics);
            Assert.Contains("this.Notify(\"Gems\");", outcome.Generated);
            Harness.AssertCompilesClean(outcome);
        }

        [Fact]
        public void EveryDescriptorIsCovered()
        {
            // Guards the table: a new id without a test here fails.
            var ids = new[] { "CUVUI001", "CUVUI002", "CUVUI003", "CUVUI004", "CUVUI005", "CUVUI006", "CUVUI007" };
            foreach (var id in ids)
            {
                var descriptor = Descriptors.ById(id);
                Assert.Equal(id, descriptor.Id);
                Assert.Equal(Descriptors.Category, descriptor.Category);
                Assert.Equal(id == "CUVUI007" ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, descriptor.DefaultSeverity);
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => Descriptors.ById("CUVUI008"));
        }

        /// <summary>
        /// Runs the input, asserts exactly one diagnostic with <paramref name="id"/> on the line
        /// holding <paramref name="marker"/>, that the generated text holds none of
        /// <paramref name="absent"/> and all of <paramref name="present"/>, and that the output
        /// compiles clean.
        /// </summary>
        private static Diagnostic Check(string body, string id, string marker, string[] absent, string[] present = null, bool expectFile = true)
        {
            var input = Usings + body;
            var outcome = Harness.Run(input);

            var diagnostics = outcome.GeneratorDiagnostics;
            Assert.True(diagnostics.Length == 1, "Expected exactly one diagnostic, got:\n" + string.Join("\n", diagnostics));
            var diagnostic = diagnostics[0];
            Assert.Equal(id, diagnostic.Id);

            var expectedLine = Array.FindIndex(Harness.Normalise(input).Split('\n'), l => l.Contains(marker, StringComparison.Ordinal));
            var span = diagnostic.Location.GetLineSpan();
            Assert.Equal(Harness.InputPath, span.Path);
            Assert.Equal(expectedLine, span.StartLinePosition.Line);

            var generated = outcome.Generated;
            foreach (var text in absent) Assert.DoesNotContain(text, generated, StringComparison.Ordinal);
            foreach (var text in present ?? Array.Empty<string>()) Assert.Contains(text, generated, StringComparison.Ordinal);
            Assert.Equal(expectFile, outcome.Result.Results[0].GeneratedSources.Length > 0);

            Harness.AssertCompilesClean(outcome);
            return diagnostic;
        }
    }
}
