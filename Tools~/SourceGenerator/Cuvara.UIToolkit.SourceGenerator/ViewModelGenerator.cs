namespace Cuvara.UIToolkit.SourceGenerator
{
    using System;
    using System.Collections.Generic;
    using System.Collections.Immutable;
    using Microsoft.CodeAnalysis;
    using Microsoft.CodeAnalysis.CSharp.Syntax;
    using Microsoft.CodeAnalysis.Text;

    /// <summary>
    /// Generates notifying properties from <c>[ObservableProperty]</c> fields and commands from
    /// <c>[UICommand]</c> methods of a <c>partial</c> <c>BindableViewModel</c> subclass.
    /// </summary>
    /// <remarks>
    /// Pipeline: one <c>ForAttributeWithMetadataName</c> per attribute turns each attributed
    /// member into the <see cref="ClassModel"/> of its class (built from the class symbol, so it
    /// sees every member and every partial part); the two are collected, de-duplicated by class
    /// and emitted one file per class. Every model is value-equatable, so an edit that does not
    /// change a class leaves its step outputs Cached or Unchanged and its file is not rewritten.
    /// </remarks>
    [Generator(LanguageNames.CSharp)]
    public sealed class ViewModelGenerator : IIncrementalGenerator
    {
        /// <summary>Tracking name of the per-class model step (tests assert its caching).</summary>
        public const string ClassModelsStep = "Cuvara.UIToolkit.ClassModels";

        /// <inheritdoc/>
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var fromFields = context.SyntaxProvider.ForAttributeWithMetadataName(
                ModelBuilder.ObservablePropertyAttribute,
                static (node, _) => node is VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: FieldDeclarationSyntax } },
                static (ctx, ct) => ModelBuilder.Build(ctx.TargetSymbol.ContainingType, ctx.SemanticModel.Compilation, ct));

            // Ordinary methods, plus every other member AttributeTargets.Method allows (accessors,
            // operators, finalizers, explicit interface implementations): the model reports
            // those as CUVUI005 instead of ignoring them.
            var fromMethods = context.SyntaxProvider.ForAttributeWithMetadataName(
                ModelBuilder.UICommandAttribute,
                static (node, _) => node is (BaseMethodDeclarationSyntax and not ConstructorDeclarationSyntax) or AccessorDeclarationSyntax,
                static (ctx, ct) => ModelBuilder.Build(ctx.TargetSymbol.ContainingType, ctx.SemanticModel.Compilation, ct));

            // A local function is not a member of the class, so the class model never sees it.
            var fromLocalFunctions = context.SyntaxProvider.ForAttributeWithMetadataName(
                ModelBuilder.UICommandAttribute,
                static (node, _) => node is LocalFunctionStatementSyntax,
                static (ctx, _) => ModelBuilder.LocalFunctionCommand(ctx.TargetSymbol));

            context.RegisterSourceOutput(fromLocalFunctions, static (spc, diagnostic) => spc.ReportDiagnostic(diagnostic.ToDiagnostic()));

            var classes = fromFields.Collect()
                .Combine(fromMethods.Collect())
                .SelectMany(static (pair, _) => Distinct(pair.Left, pair.Right))
                .WithTrackingName(ClassModelsStep);

            context.RegisterSourceOutput(classes, static (spc, model) =>
            {
                foreach (var diagnostic in model.Diagnostics) spc.ReportDiagnostic(diagnostic.ToDiagnostic());

                if (model.Type == null || (model.Properties.Count == 0 && model.Commands.Count == 0)) return;

                spc.AddSource(model.HintName, SourceText.From(Emitter.Emit(model), System.Text.Encoding.UTF8));
            });
        }

        /// <summary>Every attributed member of a class produced the same model: keep one per class,
        /// in a stable order.</summary>
        private static ImmutableArray<ClassModel> Distinct(ImmutableArray<ClassModel> a, ImmutableArray<ClassModel> b)
        {
            var seen = new Dictionary<string, ClassModel>(StringComparer.Ordinal);
            foreach (var m in a) if (m != null && !seen.ContainsKey(m.Key)) seen.Add(m.Key, m);
            foreach (var m in b) if (m != null && !seen.ContainsKey(m.Key)) seen.Add(m.Key, m);

            var keys = new List<string>(seen.Keys);
            keys.Sort(StringComparer.Ordinal);

            var builder = ImmutableArray.CreateBuilder<ClassModel>(keys.Count);
            foreach (var key in keys) builder.Add(seen[key]);

            return builder.MoveToImmutable();
        }
    }
}
