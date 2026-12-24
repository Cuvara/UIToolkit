namespace Cuvara.UIToolkit.SourceGenerator.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Collections.Immutable;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text;
    using Microsoft.CodeAnalysis;
    using Microsoft.CodeAnalysis.CSharp;
    using Xunit;

    /// <summary>
    /// Compiles a test input against stubs of the package's ViewModel types at C# 9, runs a
    /// generator over it and compares the generated source with a committed snapshot.
    /// </summary>
    internal static class Harness
    {
        public const string InputPath = "Input.cs";

        public static readonly CSharpParseOptions ParseOptions = new CSharpParseOptions(LanguageVersion.CSharp9);

        /// <summary>
        /// Small stand-ins for the package and Unity types the generated code calls. The
        /// member signatures match Runtime/ViewModel (two Set overloads, Notify, the command
        /// constructors), so overload resolution in a test is what it is in Unity; the bodies
        /// are just enough for the behaviour test.
        /// </summary>
        public const string Stubs = @"
namespace Unity.Properties
{
    [System.AttributeUsage(System.AttributeTargets.Field | System.AttributeTargets.Property)]
    public sealed class CreatePropertyAttribute : System.Attribute { }
}

namespace Cysharp.Threading.Tasks
{
    public readonly struct UniTask { }
    public readonly struct UniTask<T> { }
}

namespace Cuvara.UIToolkit.ViewModel
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using Cysharp.Threading.Tasks;

    public abstract class BindableViewModel
    {
        public readonly List<string> Raised = new List<string>();

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string property = """")
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            this.Notify(property);
            return true;
        }

        protected bool Set<T>(ref T field, T value, Action onChanged, [CallerMemberName] string property = """")
        {
            if (!this.Set(ref field, value, property)) return false;
            onChanged?.Invoke();
            return true;
        }

        protected void NotifyAlso(params string[] properties) { foreach (var p in properties) this.Notify(p); }

        protected void Notify([CallerMemberName] string property = """") { this.Raised.Add(property); }
    }

    public sealed class UICommand : BindableViewModel
    {
        public readonly Action Run;
        public readonly Func<bool> CanRun;
        public UICommand(Action execute, Func<bool> canExecute = null) { this.Run = execute; this.CanRun = canExecute; }
    }

    public sealed class UICommand<T> : BindableViewModel
    {
        public readonly Action<T> Run;
        public readonly Func<bool> CanRun;
        public UICommand(Action<T> execute, Func<bool> canExecute = null) { this.Run = execute; this.CanRun = canExecute; }
    }

    public sealed class AsyncUICommand : BindableViewModel
    {
        public readonly Func<CancellationToken, UniTask> Run;
        public readonly Func<bool> CanRun;
        public readonly Func<CancellationToken> Lifetime;
        public AsyncUICommand(Func<CancellationToken, UniTask> execute, Func<bool> canExecute = null, Func<CancellationToken> lifetime = null)
        { this.Run = execute; this.CanRun = canExecute; this.Lifetime = lifetime; }
    }

    public sealed class AsyncUICommand<T> : BindableViewModel
    {
        public readonly Func<T, CancellationToken, UniTask> Run;
        public readonly Func<bool> CanRun;
        public readonly Func<CancellationToken> Lifetime;
        public AsyncUICommand(Func<T, CancellationToken, UniTask> execute, Func<bool> canExecute = null, Func<CancellationToken> lifetime = null)
        { this.Run = execute; this.CanRun = canExecute; this.Lifetime = lifetime; }
    }
}

namespace Cuvara.UIToolkit.Flow
{
    using System.Threading;
    using Cuvara.UIToolkit.ViewModel;

    public abstract class BaseScreenViewModel : BindableViewModel
    {
        public CancellationTokenSource LifetimeSource = new CancellationTokenSource();
        protected CancellationToken Lifetime => this.LifetimeSource.Token;
    }
}
";

        /// <summary>A separate referenced assembly, for field types from other assemblies.</summary>
        public const string OtherAssemblySource = @"
namespace Other.Library
{
    public class Item { }
    public struct Point { public int X; }
    public enum Mode { A, B }
    public class Box<T> { public class Lid { } }
}
";

        private static readonly Lazy<MetadataReference[]> FrameworkReferences = new Lazy<MetadataReference[]>(() =>
            ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(Path.PathSeparator)
                .Where(p =>
                {
                    var n = Path.GetFileNameWithoutExtension(p);
                    return n.StartsWith("System.", StringComparison.Ordinal) || n == "netstandard" || n == "mscorlib";
                })
                .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
                .ToArray());

        private static readonly Lazy<MetadataReference> OtherAssembly = new Lazy<MetadataReference>(() =>
        {
            var compilation = CSharpCompilation.Create(
                "Other.Library",
                new[] { CSharpSyntaxTree.ParseText(OtherAssemblySource, ParseOptions) },
                FrameworkReferences.Value,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var stream = new MemoryStream();
            var emit = compilation.Emit(stream);
            Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
            return MetadataReference.CreateFromImage(stream.ToArray());
        });

        public static string PackageRoot => Metadata("PackageRoot");

        public static string SnapshotDirectory => Path.Combine(Metadata("ProjectDir"), "Snapshots");

        public static string ShippedDllPath => Path.Combine(PackageRoot, "Runtime", "Analyzers", "Cuvara.UIToolkit.SourceGenerator.dll");

        /// <summary>The package's real attribute sources (linked into this project as resources).</summary>
        public static string AttributeSource(string fileName)
        {
            using var stream = typeof(Harness).Assembly.GetManifestResourceStream(fileName)
                               ?? throw new InvalidOperationException("Missing embedded resource " + fileName);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        public static CSharpCompilation Compile(string input, params (string Path, string Source)[] extra)
        {
            var trees = new List<SyntaxTree>
            {
                CSharpSyntaxTree.ParseText(Stubs, ParseOptions, "Stubs.cs"),
                CSharpSyntaxTree.ParseText(AttributeSource("ObservablePropertyAttribute.cs"), ParseOptions, "ObservablePropertyAttribute.cs"),
                CSharpSyntaxTree.ParseText(AttributeSource("UICommandAttribute.cs"), ParseOptions, "UICommandAttribute.cs"),
                CSharpSyntaxTree.ParseText(input, ParseOptions, InputPath),
            };
            foreach (var (path, source) in extra) trees.Add(CSharpSyntaxTree.ParseText(source, ParseOptions, path));

            return CSharpCompilation.Create(
                "Tests.Input",
                trees,
                FrameworkReferences.Value.Append(OtherAssembly.Value),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Disable));
        }

        public static GeneratorDriver CreateDriver(IIncrementalGenerator generator) =>
            CSharpGeneratorDriver.Create(
                new[] { generator.AsSourceGenerator() },
                parseOptions: ParseOptions,
                driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        public static RunOutcome Run(string input, IIncrementalGenerator generator = null)
        {
            var compilation = Compile(input);
            var driver = CreateDriver(generator ?? new ViewModelGenerator())
                .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

            return new RunOutcome(driver.GetRunResult(), output, generatorDiagnostics);
        }

        /// <summary>Every generated file, by hint name, as one normalised text.</summary>
        public static string GeneratedText(GeneratorDriverRunResult result)
        {
            var sb = new StringBuilder();
            foreach (var source in result.Results.SelectMany(r => r.GeneratedSources).OrderBy(s => s.HintName, StringComparer.Ordinal))
            {
                sb.Append("//// ").Append(source.HintName).Append('\n');
                sb.Append(Normalise(source.SourceText.ToString()));
            }

            return sb.ToString();
        }

        /// <summary>Compares with Snapshots/<paramref name="name"/>.txt; UPDATE_SNAPSHOTS=1 rewrites it.</summary>
        public static void AssertSnapshot(string name, string actual)
        {
            var path = Path.Combine(SnapshotDirectory, name + ".txt");
            actual = Normalise(actual);

            if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
            {
                Directory.CreateDirectory(SnapshotDirectory);
                File.WriteAllText(path, actual, new UTF8Encoding(false));
                return;
            }

            Assert.True(File.Exists(path), $"Snapshot {path} is missing. Run the tests with UPDATE_SNAPSHOTS=1 to create it.");
            var expected = Normalise(File.ReadAllText(path));
            Assert.Equal(expected, actual);
        }

        /// <summary>Generates, compares with the snapshot and asserts the output compiles clean.</summary>
        public static RunOutcome AssertGenerates(string name, string input)
        {
            var outcome = Run(input);
            Assert.Empty(outcome.GeneratorDiagnostics);
            AssertSnapshot(name, GeneratedText(outcome.Result));
            AssertCompilesClean(outcome);
            return outcome;
        }

        /// <summary>No error anywhere in the output compilation, and no warning in generated code.</summary>
        public static void AssertCompilesClean(RunOutcome outcome)
        {
            var diagnostics = outcome.Output.GetDiagnostics();
            var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.True(errors.Length == 0, "Output compilation has errors:\n" + string.Join("\n", errors.Select(e => e.ToString())));

            var generatedWarnings = diagnostics
                .Where(d => d.Severity == DiagnosticSeverity.Warning && d.Location.SourceTree != null
                            && d.Location.SourceTree.FilePath.EndsWith(".g.cs", StringComparison.Ordinal))
                .ToArray();
            Assert.True(generatedWarnings.Length == 0, "Generated code has warnings:\n" + string.Join("\n", generatedWarnings.Select(e => e.ToString())));
        }

        public static string Normalise(string text) => text.Replace("\r\n", "\n").Replace("\r", "\n");

        private static string Metadata(string key) =>
            typeof(Harness).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value;
    }

    internal sealed class RunOutcome
    {
        public RunOutcome(GeneratorDriverRunResult result, Compilation output, ImmutableArray<Diagnostic> generatorDiagnostics)
        {
            this.Result = result;
            this.Output = output;
            this.GeneratorDiagnostics = generatorDiagnostics;
        }

        public GeneratorDriverRunResult Result { get; }

        public Compilation Output { get; }

        public ImmutableArray<Diagnostic> GeneratorDiagnostics { get; }

        public string Generated => Harness.GeneratedText(this.Result);
    }
}
