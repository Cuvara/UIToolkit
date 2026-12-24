namespace Cuvara.UIToolkit.SourceGenerator.Tests
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.Loader;
    using Microsoft.CodeAnalysis;
    using Xunit;

    /// <summary>
    /// The DLL Unity loads is Runtime/Analyzers/Cuvara.UIToolkit.SourceGenerator.dll, a committed
    /// binary. This proves it is not stale: loaded by path, it generates exactly what this build
    /// of the generator project generates, for every main snapshot input.
    /// </summary>
    public sealed class ShippedDllTests
    {
        [Fact]
        public void ShippedDllMatchesProjectBuild()
        {
            Assert.True(File.Exists(Harness.ShippedDllPath), "Missing " + Harness.ShippedDllPath + "; run Tools~/SourceGenerator/build.py.");

            var context = new ShippedContext();
            try
            {
                var assembly = context.LoadFromStream(new MemoryStream(File.ReadAllBytes(Harness.ShippedDllPath)));
                Assert.NotSame(typeof(ViewModelGenerator).Assembly, assembly);

                var generatorType = assembly.GetTypes().Single(t => typeof(IIncrementalGenerator).IsAssignableFrom(t) && !t.IsAbstract);
                Assert.NotNull(generatorType.GetCustomAttribute<GeneratorAttribute>());
                var shipped = (IIncrementalGenerator)Activator.CreateInstance(generatorType);

                foreach (var (name, input) in SnapshotTests.MainInputs)
                {
                    var expected = Harness.Run(input, new ViewModelGenerator());
                    var actual = Harness.Run(input, shipped);

                    Assert.True(expected.Generated.Length > 0, name + " generated nothing");
                    Assert.Equal(expected.Generated, actual.Generated);
                    Assert.Equal(
                        string.Join("\n", expected.GeneratorDiagnostics.Select(d => d.ToString())),
                        string.Join("\n", actual.GeneratorDiagnostics.Select(d => d.ToString())));
                }

                // And for misuses, so the diagnostics table is not stale either.
                var misuses = new[]
                {
                    "using Cuvara.UIToolkit.ViewModel; namespace G { public class Vm : BindableViewModel { [ObservableProperty] private int gold; } }",
                    "using Cuvara.UIToolkit.ViewModel; namespace G { public partial class Vm : BindableViewModel { private class S { } [ObservableProperty] private S secret; [UICommand] private void Go(S value) { } public int N { [UICommand] get => 0; } private void R() { [UICommand] void L() { } L(); } } }",
                };
                foreach (var misuse in misuses)
                {
                    var expected = Harness.Run(misuse, new ViewModelGenerator()).GeneratorDiagnostics.Select(d => d.ToString()).ToArray();
                    Assert.NotEmpty(expected);
                    Assert.Equal(expected, Harness.Run(misuse, shipped).GeneratorDiagnostics.Select(d => d.ToString()));
                }
            }
            finally
            {
                context.Unload();
            }
        }

        [Fact]
        public void ShippedDllReferencesOnlyRoslynAndTheFramework()
        {
            // Unity loads the analyzer on its own: anything beyond Roslyn and netstandard would
            // fail to resolve there.
            using var stream = File.OpenRead(Harness.ShippedDllPath);
            using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
            var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);

            var references = md.AssemblyReferences
                .Select(h => md.GetAssemblyReference(h))
                .Select(r => md.GetString(r.Name) + " " + r.Version)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToArray();

            Assert.All(references, r => Assert.True(
                r.StartsWith("netstandard ", StringComparison.Ordinal)
                || r.StartsWith("Microsoft.CodeAnalysis ", StringComparison.Ordinal)
                || r.StartsWith("Microsoft.CodeAnalysis.CSharp ", StringComparison.Ordinal)
                || r.StartsWith("System.Collections.Immutable ", StringComparison.Ordinal),
                "Unexpected reference " + r));
            Assert.Contains("Microsoft.CodeAnalysis 4.3.0.0", references);
        }

        /// <summary>Loads the shipped DLL beside this build's copy; Roslyn itself resolves from the
        /// default context, as it does inside Unity's compiler.</summary>
        private sealed class ShippedContext : AssemblyLoadContext
        {
            public ShippedContext()
                : base("shipped-generator", isCollectible: true)
            {
            }

            protected override Assembly Load(AssemblyName assemblyName) => null;
        }
    }
}
