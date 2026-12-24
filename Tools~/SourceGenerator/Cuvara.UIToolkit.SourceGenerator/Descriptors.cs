namespace Cuvara.UIToolkit.SourceGenerator
{
    using System;
    using Microsoft.CodeAnalysis;

    /// <summary>Every diagnostic the generator reports. Ids are part of the package's public contract.</summary>
    internal static class Descriptors
    {
        public const string Category = "Cuvara.UIToolkit.SourceGenerator";

        public static readonly DiagnosticDescriptor NotPartial = new DiagnosticDescriptor(
            "CUVUI001",
            "ViewModel type is not partial",
            "Type '{0}' must be declared 'partial' so the source generator can add the members of [ObservableProperty] and [UICommand] in '{1}'",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "The generated members go into another part of the same class, so the class and every type that contains it must be declared partial.");

        public static readonly DiagnosticDescriptor NotBindableViewModel = new DiagnosticDescriptor(
            "CUVUI002",
            "Type is not a BindableViewModel",
            "Type '{0}' must derive from Cuvara.UIToolkit.ViewModel.BindableViewModel to use [ObservableProperty] or [UICommand]",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "The generated setters call BindableViewModel.Set and Notify.");

        public static readonly DiagnosticDescriptor NameClash = new DiagnosticDescriptor(
            "CUVUI003",
            "Generated member name clashes",
            "The member '{0}' generated for '{1}' clashes with {2}",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "A generated property, command, command field or On<Name>Changed hook would have the same name as an existing member or as another generated member. Rename the field or method.");

        public static readonly DiagnosticDescriptor InvalidField = new DiagnosticDescriptor(
            "CUVUI004",
            "Invalid [ObservableProperty] field",
            "Field '{0}' cannot be an [ObservableProperty]: {1}",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "[ObservableProperty] needs a writable instance field whose name yields a valid property name and whose type is at least as accessible as the generated public property.");

        public static readonly DiagnosticDescriptor InvalidCommandMethod = new DiagnosticDescriptor(
            "CUVUI005",
            "Unsupported [UICommand] method",
            "Method '{0}' cannot be a [UICommand]: {1}",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Supported: an ordinary instance, non-generic method of the class (not a local function, accessor, operator, finalizer or explicit interface implementation) returning void with zero or one parameter, or returning Cysharp.Threading.Tasks.UniTask with an optional parameter and an optional trailing CancellationToken; no ref, out or in parameters, and a parameter type at least as accessible as the generated public command property.");

        public static readonly DiagnosticDescriptor InvalidCanExecute = new DiagnosticDescriptor(
            "CUVUI006",
            "Invalid [UICommand] CanExecute member",
            "CanExecute '{0}' of [UICommand] method '{1}' is not a bool property, bool field or parameterless bool method of '{2}'",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "CanExecute must name an instance bool property, an instance bool field or an instance parameterless method returning bool.");

        public static readonly DiagnosticDescriptor UnknownAlsoNotify = new DiagnosticDescriptor(
            "CUVUI007",
            "AlsoNotify name is not a property",
            "AlsoNotify name '{0}' of [ObservableProperty] field '{1}' is not a property of '{2}'",
            Category,
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "The generated setter still raises the name, but no binding can be listening to it. Pass nameof of a property of the class.");

        public static DiagnosticDescriptor ById(string id)
        {
            switch (id)
            {
                case "CUVUI001": return NotPartial;
                case "CUVUI002": return NotBindableViewModel;
                case "CUVUI003": return NameClash;
                case "CUVUI004": return InvalidField;
                case "CUVUI005": return InvalidCommandMethod;
                case "CUVUI006": return InvalidCanExecute;
                case "CUVUI007": return UnknownAlsoNotify;
                default: throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown diagnostic id.");
            }
        }
    }
}
