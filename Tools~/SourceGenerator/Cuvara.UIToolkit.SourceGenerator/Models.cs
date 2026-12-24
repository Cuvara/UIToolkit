namespace Cuvara.UIToolkit.SourceGenerator
{
    using System;
    using Microsoft.CodeAnalysis;
    using Microsoft.CodeAnalysis.Text;

    // Pipeline models. Every one is a record of strings, value types and EquatableArray, so the
    // incremental driver can compare a run's output with the previous run's by value. None keeps
    // an ISymbol, a SyntaxNode or a Compilation alive across steps.

    /// <summary>Everything the generator emits (or reports) for one ViewModel class.</summary>
    internal sealed record ClassModel(
        string Key,
        string HintName,
        string Namespace,
        EquatableArray<TypeDeclaration> ContainingTypes,
        TypeDeclaration Type,
        EquatableArray<PropertyModel> Properties,
        EquatableArray<CommandModel> Commands,
        EquatableArray<DiagnosticInfo> Diagnostics);

    /// <summary>One <c>partial</c> type declaration: its keyword and its name with type parameters.</summary>
    internal sealed record TypeDeclaration(string Keyword, string NameWithTypeParameters);

    /// <summary>A property generated from an <c>[ObservableProperty]</c> field.</summary>
    internal sealed record PropertyModel(
        string FieldName,
        string FieldIdentifier,
        string PropertyName,
        string TypeName,
        string HookName,
        EquatableArray<string> AlsoNotify);

    /// <summary>A command generated from a <c>[UICommand]</c> method.</summary>
    internal sealed record CommandModel(
        string MethodName,
        string CommandName,
        string FieldName,
        string CommandType,
        string ExecuteExpression,
        string CanExecuteExpression,
        string LifetimeExpression);

    /// <summary>A diagnostic with its location flattened to values.</summary>
    internal sealed record DiagnosticInfo(string Id, LocationInfo Location, EquatableArray<string> Arguments)
    {
        public Diagnostic ToDiagnostic()
        {
            var args = new object[this.Arguments.Count];
            for (var i = 0; i < args.Length; ++i) args[i] = this.Arguments[i];

            return Diagnostic.Create(Descriptors.ById(this.Id), this.Location?.ToLocation() ?? Microsoft.CodeAnalysis.Location.None, args);
        }
    }

    /// <summary>A source location as plain values (a Location holds its SyntaxTree).</summary>
    internal sealed record LocationInfo(string FilePath, TextSpan Span, LinePositionSpan LineSpan)
    {
        public static LocationInfo From(Location location)
        {
            if (location == null || location.SourceTree == null) return null;

            return new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
        }

        public Location ToLocation() => Microsoft.CodeAnalysis.Location.Create(this.FilePath, this.Span, this.LineSpan);
    }
}
