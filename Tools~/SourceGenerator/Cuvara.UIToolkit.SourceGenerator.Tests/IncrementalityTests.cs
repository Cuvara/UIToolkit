namespace Cuvara.UIToolkit.SourceGenerator.Tests
{
    using System.Linq;
    using Microsoft.CodeAnalysis;
    using Microsoft.CodeAnalysis.CSharp;
    using Microsoft.CodeAnalysis.Text;
    using Xunit;

    /// <summary>
    /// The generator stays incremental: an edit that does not touch a ViewModel leaves the class
    /// model step and the source output Cached or Unchanged, so Unity does not regenerate (or
    /// recompile) anything for it.
    /// </summary>
    public sealed class IncrementalityTests
    {
        private const string ViewModel = @"
using Cuvara.UIToolkit.ViewModel;
namespace Game.UI
{
    public partial class WalletViewModel : BindableViewModel
    {
        [ObservableProperty(nameof(Caption))] private int gold;
        public string Caption => """";
        [UICommand] private void Spend() { }
    }
}
";

        private const string Unrelated = @"
namespace Game.Other
{
    public static class Numbers { public static int One() => 1; }
}
";

        [Fact]
        public void UnrelatedEditLeavesOutputCached()
        {
            var compilation = Harness.Compile(ViewModel, ("Unrelated.cs", Unrelated));
            var driver = Harness.CreateDriver(new ViewModelGenerator()).RunGenerators(compilation);
            Assert.Single(driver.GetRunResult().GeneratedTrees);

            var unrelated = compilation.SyntaxTrees.Single(t => t.FilePath == "Unrelated.cs");
            var edited = unrelated.WithChangedText(SourceText.From(Unrelated.Replace("=> 1;", "=> 2; public static int Two() => 2;")));
            var compilation2 = compilation.ReplaceSyntaxTree(unrelated, edited);

            driver = driver.RunGenerators(compilation2);
            var result = driver.GetRunResult().Results.Single();

            var modelOutputs = result.TrackedSteps[ViewModelGenerator.ClassModelsStep].SelectMany(s => s.Outputs).ToArray();
            Assert.NotEmpty(modelOutputs);
            Assert.All(modelOutputs, o => Assert.True(
                o.Reason == IncrementalStepRunReason.Cached || o.Reason == IncrementalStepRunReason.Unchanged,
                "Class model step output was " + o.Reason));

            var sourceOutputs = result.TrackedOutputSteps.SelectMany(s => s.Value).SelectMany(s => s.Outputs).ToArray();
            Assert.NotEmpty(sourceOutputs);
            Assert.All(sourceOutputs, o => Assert.True(
                o.Reason == IncrementalStepRunReason.Cached || o.Reason == IncrementalStepRunReason.Unchanged,
                "Source output step was " + o.Reason));
        }

        [Fact]
        public void EditToTheViewModelRegenerates()
        {
            // The control arm: the same check must see a change when the ViewModel itself changes.
            var compilation = Harness.Compile(ViewModel, ("Unrelated.cs", Unrelated));
            var driver = Harness.CreateDriver(new ViewModelGenerator()).RunGenerators(compilation);

            var input = compilation.SyntaxTrees.Single(t => t.FilePath == Harness.InputPath);
            var edited = input.WithChangedText(SourceText.From(ViewModel.Replace("private int gold;", "private long gold;")));
            driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(input, edited));
            var result = driver.GetRunResult().Results.Single();

            var sourceOutputs = result.TrackedOutputSteps.SelectMany(s => s.Value).SelectMany(s => s.Outputs).ToArray();
            Assert.Contains(sourceOutputs, o => o.Reason == IncrementalStepRunReason.Modified || o.Reason == IncrementalStepRunReason.New);
            Assert.Contains("global::System.Int64 Gold", result.GeneratedSources.Single().SourceText.ToString());
        }
    }
}
