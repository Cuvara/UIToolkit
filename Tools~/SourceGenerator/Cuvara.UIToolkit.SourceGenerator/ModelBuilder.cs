namespace Cuvara.UIToolkit.SourceGenerator
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using System.Threading;
    using Microsoft.CodeAnalysis;
    using Microsoft.CodeAnalysis.CSharp;
    using Microsoft.CodeAnalysis.CSharp.Syntax;

    /// <summary>
    /// Turns one ViewModel class symbol into a <see cref="ClassModel"/>: the members to generate
    /// and the diagnostics to report. The only place that reads symbols; everything after it
    /// works on plain values.
    /// </summary>
    internal static class ModelBuilder
    {
        public const string AttributeNamespace = "Cuvara.UIToolkit.ViewModel";
        public const string ObservablePropertyAttribute = AttributeNamespace + ".ObservablePropertyAttribute";
        public const string UICommandAttribute = AttributeNamespace + ".UICommandAttribute";
        private const string BindableViewModel = AttributeNamespace + ".BindableViewModel";
        private const string UniTask = "Cysharp.Threading.Tasks.UniTask";
        private const string CancellationToken = "System.Threading.CancellationToken";

        private const string UICommandType = "global::Cuvara.UIToolkit.ViewModel.UICommand";
        private const string AsyncUICommandType = "global::Cuvara.UIToolkit.ViewModel.AsyncUICommand";

        /// <summary>Fully qualified, <c>global::</c>-prefixed, keyword types spelled as their
        /// System type (<c>global::System.Int32</c>), nullable value types as <c>T?</c>.</summary>
        public static readonly SymbolDisplayFormat TypeFormat = new SymbolDisplayFormat(
            globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Included,
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
            genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
            miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

        public static ClassModel Build(INamedTypeSymbol type, Compilation compilation, CancellationToken cancellationToken)
        {
            var diagnostics = new List<DiagnosticInfo>();
            var key = MetadataName(type);
            var hintName = HintName(key);

            // ---- Class-level errors suppress the whole class. ----
            for (var t = type; t != null; t = t.ContainingType)
            {
                var notPartial = FirstNonPartialDeclaration(t, cancellationToken);
                if (notPartial != null)
                {
                    diagnostics.Add(Diagnostic("CUVUI001", notPartial.Identifier.GetLocation(), Display(t), Display(type)));
                }
            }

            if (diagnostics.Count == 0 && !DerivesFrom(type, BindableViewModel))
            {
                diagnostics.Add(Diagnostic("CUVUI002", type.Locations.FirstOrDefault(), Display(type)));
            }

            if (diagnostics.Count > 0)
            {
                return Empty(key, hintName, diagnostics);
            }

            // ---- Members. ----
            var existing = ExistingMembers(type, compilation);
            var generated = new Dictionary<string, string>(StringComparer.Ordinal); // generated name -> source member
            var properties = new List<PropertyModel>();
            var alsoNotifyChecks = new List<(IFieldSymbol Field, AttributeData Attribute, string[] Names)>(); // parallel to properties

            foreach (var member in type.GetMembers())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (member is not IFieldSymbol field) continue;

                var attribute = FindAttribute(field, ObservablePropertyAttribute);
                if (attribute == null) continue;

                var property = BuildProperty(type, field, attribute, existing, generated, diagnostics, cancellationToken, out var alsoNotify);
                if (property == null) continue;

                properties.Add(property);
                alsoNotifyChecks.Add((field, attribute, alsoNotify));
            }

            var commands = new List<CommandModel>();
            foreach (var member in type.GetMembers())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (member is not IMethodSymbol method || IsConstructor(method)) continue;

                var attribute = FindAttribute(method, UICommandAttribute);
                if (attribute == null) continue;

                if (method.MethodKind != MethodKind.Ordinary)
                {
                    // Accessors, operators, finalizers and explicit interface implementations are
                    // allowed by AttributeTargets.Method but cannot back a command.
                    diagnostics.Add(Diagnostic("CUVUI005", method.Locations.FirstOrDefault(), method.Name, NotOrdinaryReason(method.MethodKind)));
                    continue;
                }

                var command = BuildCommand(type, method, attribute, compilation, existing, generated, properties, diagnostics, cancellationToken);
                if (command != null) commands.Add(command);
            }

            // ---- AlsoNotify, once every generated property name is known. ----
            var propertyNames = PropertyNames(type, compilation);
            foreach (var p in properties) propertyNames.Add(p.PropertyName);
            foreach (var c in commands) propertyNames.Add(c.CommandName);

            for (var i = 0; i < alsoNotifyChecks.Count; ++i)
            {
                var (field, attribute, names) = alsoNotifyChecks[i];
                var kept = new List<string>();
                foreach (var name in names)
                {
                    if (string.IsNullOrEmpty(name))
                    {
                        diagnostics.Add(Diagnostic("CUVUI007", AttributeLocation(attribute, field, cancellationToken), name ?? "null", field.Name, Display(type)));
                        continue;
                    }

                    if (!propertyNames.Contains(name))
                    {
                        diagnostics.Add(Diagnostic("CUVUI007", AttributeLocation(attribute, field, cancellationToken), name, field.Name, Display(type)));
                    }

                    kept.Add(name);
                }

                properties[i] = properties[i] with { AlsoNotify = new EquatableArray<string>(kept.ToArray()) };
            }

            return new ClassModel(
                key,
                hintName,
                type.ContainingNamespace == null || type.ContainingNamespace.IsGlobalNamespace ? null : type.ContainingNamespace.ToDisplayString(),
                new EquatableArray<TypeDeclaration>(ContainingTypes(type)),
                Declaration(type),
                new EquatableArray<PropertyModel>(properties.ToArray()),
                new EquatableArray<CommandModel>(commands.ToArray()),
                new EquatableArray<DiagnosticInfo>(diagnostics.ToArray()));
        }

        // ------------------------------------------------------------------ properties

        private static PropertyModel BuildProperty(
            INamedTypeSymbol type,
            IFieldSymbol field,
            AttributeData attribute,
            Dictionary<string, List<ISymbol>> existing,
            Dictionary<string, string> generated,
            List<DiagnosticInfo> diagnostics,
            CancellationToken cancellationToken,
            out string[] alsoNotify)
        {
            alsoNotify = Array.Empty<string>();
            var location = field.Locations.FirstOrDefault();

            string reason = null;
            if (field.IsConst) reason = "it is const";
            else if (field.IsStatic) reason = "it is static";
            else if (field.IsReadOnly) reason = "it is readonly";

            var propertyName = PropertyName(field.Name);
            if (reason == null && propertyName == null) reason = "its name does not yield a valid property name";

            if (reason == null)
            {
                // The generated property is public: a less accessible type would be CS0053 in the
                // generated file.
                var lessAccessible = LessAccessibleType(field.Type, type);
                if (lessAccessible != null)
                {
                    reason = "its type uses '" + lessAccessible + "', which is less accessible than the generated public property '" + propertyName + "'";
                }
            }

            if (reason != null)
            {
                diagnostics.Add(Diagnostic("CUVUI004", location, field.Name, reason));
                return null;
            }

            var hookName = "On" + propertyName + "Changed";
            if (Clashes(propertyName, field.Name, existing, generated, diagnostics, location, isHook: false)) return null;
            if (Clashes(hookName, field.Name, existing, generated, diagnostics, location, isHook: true)) return null;

            generated[propertyName] = field.Name;
            generated[hookName] = field.Name;
            alsoNotify = ReadAlsoNotify(attribute, cancellationToken);

            return new PropertyModel(
                field.Name,
                Escape(field.Name),
                propertyName,
                field.Type.ToDisplayString(TypeFormat),
                hookName,
                EquatableArray<string>.Empty);
        }

        /// <summary><c>gold</c>, <c>_gold</c>, <c>m_gold</c> -> <c>Gold</c>; null when the result
        /// is not a valid identifier.</summary>
        public static string PropertyName(string fieldName)
        {
            var name = fieldName;
            if (name.StartsWith("m_", StringComparison.Ordinal)) name = name.Substring(2);
            else if (name.StartsWith("_", StringComparison.Ordinal)) name = name.Substring(1);

            if (name.Length == 0) return null;

            name = char.ToUpperInvariant(name[0]) + name.Substring(1);
            if (!SyntaxFacts.IsValidIdentifier(name)) return null;
            if (SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None) return null;

            return name;
        }

        private static string[] ReadAlsoNotify(AttributeData attribute, CancellationToken cancellationToken)
        {
            // The semantic value first; when an argument did not bind (nameof of a property this
            // generator is about to create) fall back to the syntax, which still names it.
            var fromSyntax = ArgumentsFromSyntax(attribute, cancellationToken, named: null);
            if (attribute.ConstructorArguments.Length == 1)
            {
                var arg = attribute.ConstructorArguments[0];
                if (arg.Kind == TypedConstantKind.Array && !arg.IsNull)
                {
                    var values = arg.Values;
                    var names = new string[values.Length];
                    for (var i = 0; i < values.Length; ++i)
                    {
                        names[i] = values[i].Kind == TypedConstantKind.Error || values[i].Value == null
                            ? (fromSyntax != null && i < fromSyntax.Count ? fromSyntax[i] : null)
                            : values[i].Value as string;
                    }

                    return names;
                }

                if (arg.IsNull && arg.Kind == TypedConstantKind.Array) return Array.Empty<string>();
            }

            return fromSyntax == null ? Array.Empty<string>() : fromSyntax.ToArray();
        }

        // ------------------------------------------------------------------ commands

        private static CommandModel BuildCommand(
            INamedTypeSymbol type,
            IMethodSymbol method,
            AttributeData attribute,
            Compilation compilation,
            Dictionary<string, List<ISymbol>> existing,
            Dictionary<string, string> generated,
            List<PropertyModel> properties,
            List<DiagnosticInfo> diagnostics,
            CancellationToken cancellationToken)
        {
            var location = method.Locations.FirstOrDefault();
            var reason = UnsupportedReason(method, out var isAsync, out var parameterType, out var takesToken);
            if (reason != null)
            {
                diagnostics.Add(Diagnostic("CUVUI005", location, method.Name, reason));
                return null;
            }

            var baseName = method.Name.Length > 5 && method.Name.EndsWith("Async", StringComparison.Ordinal)
                ? method.Name.Substring(0, method.Name.Length - 5)
                : method.Name;
            var commandName = baseName + "Command";
            var fieldName = char.ToLowerInvariant(commandName[0]) + commandName.Substring(1);

            if (Clashes(commandName, method.Name, existing, generated, diagnostics, location, isHook: false)) return null;
            if (Clashes(fieldName, method.Name, existing, generated, diagnostics, location, isHook: false)) return null;

            // CanExecute.
            string canExecute = null;
            var canExecuteName = ReadCanExecute(attribute, cancellationToken, out var canExecuteGiven);
            if (canExecuteGiven)
            {
                canExecute = CanExecuteExpression(type, canExecuteName, compilation, properties);
                if (canExecute == null)
                {
                    diagnostics.Add(Diagnostic("CUVUI006", AttributeLocation(attribute, method, cancellationToken), canExecuteName ?? "null", method.Name, Display(type)));
                    return null;
                }
            }

            generated[commandName] = method.Name;
            generated[fieldName] = method.Name;

            var target = "this." + Escape(method.Name);
            string commandType;
            string execute;
            string lifetime = null;
            if (!isAsync)
            {
                commandType = parameterType == null ? UICommandType : UICommandType + "<" + parameterType + ">";
                execute = target;
            }
            else
            {
                commandType = parameterType == null ? AsyncUICommandType : AsyncUICommandType + "<" + parameterType + ">";
                if (takesToken) execute = target;
                else execute = parameterType == null ? "(ct) => " + target + "()" : "(arg, ct) => " + target + "(arg)";

                if (HasLifetime(type, compilation)) lifetime = "() => this.Lifetime";
            }

            return new CommandModel(method.Name, commandName, fieldName, commandType, execute, canExecute, lifetime);
        }

        private static string UnsupportedReason(IMethodSymbol method, out bool isAsync, out string parameterType, out bool takesToken)
        {
            var reason = SignatureReason(method, out isAsync, out var parameter, out takesToken);
            parameterType = parameter?.ToDisplayString(TypeFormat);
            if (reason != null || parameter == null) return reason;

            // The command property is public and its type argument is the parameter type: a less
            // accessible type would be CS0053 in the generated file.
            var lessAccessible = LessAccessibleType(parameter, method.ContainingType);
            return lessAccessible == null
                ? null
                : "parameter '" + method.Parameters[0].Name + "' uses '" + lessAccessible + "', which is less accessible than the generated public command property";
        }

        private static string SignatureReason(IMethodSymbol method, out bool isAsync, out ITypeSymbol parameterType, out bool takesToken)
        {
            isAsync = false;
            parameterType = null;
            takesToken = false;

            if (method.IsStatic) return "it is static";
            if (method.IsGenericMethod) return "it is generic";

            foreach (var p in method.Parameters)
            {
                if (p.RefKind != RefKind.None) return "parameter '" + p.Name + "' is ref, out or in";
                if (p.Type.IsRefLikeType || p.Type.TypeKind == TypeKind.Pointer || p.Type.TypeKind == TypeKind.FunctionPointer)
                {
                    return "parameter '" + p.Name + "' has a type that cannot be a generic argument";
                }
            }

            var parameters = method.Parameters;
            if (method.ReturnsVoid)
            {
                if (parameters.Length > 1) return "a void method takes at most one parameter";
                if (parameters.Length == 1) parameterType = parameters[0].Type;

                return null;
            }

            if (!IsType(method.ReturnType, UniTask) || method.ReturnsByRef || method.ReturnsByRefReadonly)
            {
                return "it returns '" + method.ReturnType.ToDisplayString() + "'; only void and Cysharp.Threading.Tasks.UniTask are supported";
            }

            isAsync = true;
            switch (parameters.Length)
            {
                case 0:
                    return null;
                case 1:
                    if (IsType(parameters[0].Type, CancellationToken)) takesToken = true;
                    else parameterType = parameters[0].Type;

                    return null;
                case 2:
                    if (!IsType(parameters[1].Type, CancellationToken))
                    {
                        return "the second parameter of a UniTask method must be a CancellationToken";
                    }

                    parameterType = parameters[0].Type;
                    takesToken = true;
                    return null;
                default:
                    return "a UniTask method takes at most a parameter and a CancellationToken";
            }
        }

        private static string ReadCanExecute(AttributeData attribute, CancellationToken cancellationToken, out bool given)
        {
            given = false;
            foreach (var pair in attribute.NamedArguments)
            {
                if (pair.Key != "CanExecute") continue;

                given = true;
                if (pair.Value.Kind != TypedConstantKind.Error && pair.Value.Value is string s) return s;
                if (pair.Value.Kind != TypedConstantKind.Error && pair.Value.IsNull)
                {
                    given = false; // CanExecute = null: always, as documented.
                    return null;
                }
            }

            // Not bound (nameof of a generated property): read it from the syntax.
            var fromSyntax = ArgumentsFromSyntax(attribute, cancellationToken, named: "CanExecute");
            if (fromSyntax != null && fromSyntax.Count == 1)
            {
                given = true;
                return fromSyntax[0];
            }

            return null;
        }

        private static string CanExecuteExpression(INamedTypeSymbol type, string name, Compilation compilation, List<PropertyModel> properties)
        {
            if (string.IsNullOrEmpty(name)) return null;

            // A bool [ObservableProperty] of this class: it does not exist yet, but it will.
            foreach (var p in properties)
            {
                if (p.PropertyName == name) return p.TypeName == "global::System.Boolean" ? "() => this." + Escape(name) : null;
            }

            foreach (var member in MembersInHierarchy(type, name, compilation))
            {
                switch (member)
                {
                    case IPropertySymbol property when !property.IsStatic && !property.IsIndexer
                                                     && property.Type.SpecialType == SpecialType.System_Boolean
                                                     && property.GetMethod != null
                                                     && compilation.IsSymbolAccessibleWithin(property.GetMethod, type, type):
                        return "() => this." + Escape(name);
                    case IFieldSymbol field when !field.IsStatic && field.Type.SpecialType == SpecialType.System_Boolean:
                        return "() => this." + Escape(name);
                    case IMethodSymbol method when !method.IsStatic && !method.IsGenericMethod && method.MethodKind == MethodKind.Ordinary
                                                 && method.Parameters.Length == 0
                                                 && method.ReturnType.SpecialType == SpecialType.System_Boolean
                                                 && !method.ReturnsByRef && !method.ReturnsByRefReadonly:
                        return "this." + Escape(name);
                }
            }

            return null;
        }

        private static string NotOrdinaryReason(MethodKind kind)
        {
            switch (kind)
            {
                case MethodKind.PropertyGet:
                case MethodKind.PropertySet:
                    return "it is a property accessor; [UICommand] applies to ordinary methods of the class";
                case MethodKind.EventAdd:
                case MethodKind.EventRemove:
                case MethodKind.EventRaise:
                    return "it is an event accessor; [UICommand] applies to ordinary methods of the class";
                case MethodKind.ExplicitInterfaceImplementation:
                    return "it is an explicit interface implementation; [UICommand] applies to ordinary methods of the class";
                case MethodKind.UserDefinedOperator:
                case MethodKind.Conversion:
                    return "it is an operator; [UICommand] applies to ordinary methods of the class";
                case MethodKind.Destructor:
                    return "it is a finalizer; [UICommand] applies to ordinary methods of the class";
                default:
                    return "it is not an ordinary method of the class";
            }
        }

        /// <summary>[UICommand] on a local function: the attribute target is Method, so the
        /// compiler allows it, but a local function cannot back a command.</summary>
        public static DiagnosticInfo LocalFunctionCommand(ISymbol localFunction) =>
            Diagnostic("CUVUI005", localFunction.Locations.FirstOrDefault(), localFunction.Name, "it is a local function; [UICommand] applies to ordinary methods of the class");

        private static bool HasLifetime(INamedTypeSymbol type, Compilation compilation)
        {
            foreach (var member in MembersInHierarchy(type, "Lifetime", compilation))
            {
                if (member is IPropertySymbol p && !p.IsStatic && !p.IsIndexer && IsType(p.Type, CancellationToken)
                    && p.GetMethod != null && compilation.IsSymbolAccessibleWithin(p.GetMethod, type, type))
                {
                    return true;
                }

                // The nearest member named Lifetime hides any further up.
                return false;
            }

            return false;
        }

        // ------------------------------------------------------------------ names and clashes

        private static bool Clashes(
            string name,
            string source,
            Dictionary<string, List<ISymbol>> existing,
            Dictionary<string, string> generated,
            List<DiagnosticInfo> diagnostics,
            Location location,
            bool isHook)
        {
            if (generated.TryGetValue(name, out var other))
            {
                diagnostics.Add(Diagnostic("CUVUI003", location, name, source, "the member generated for '" + other + "'"));
                return true;
            }

            if (existing.TryGetValue(name, out var members))
            {
                // The user implementing the generated partial hook is the point of the hook.
                if (isHook && members.All(IsPartialMethodImplementation)) return false;

                diagnostics.Add(Diagnostic("CUVUI003", location, name, source, "an existing member"));
                return true;
            }

            return false;
        }

        private static bool IsPartialMethodImplementation(ISymbol member)
        {
            if (member is not IMethodSymbol method || !method.ReturnsVoid) return false;

            foreach (var reference in method.DeclaringSyntaxReferences)
            {
                if (reference.GetSyntax() is MethodDeclarationSyntax declaration
                    && declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
                    && (declaration.Body != null || declaration.ExpressionBody != null))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Names a generated member must not take: the class's own members, the class
        /// name, and every inherited member the class can see.</summary>
        private static Dictionary<string, List<ISymbol>> ExistingMembers(INamedTypeSymbol type, Compilation compilation)
        {
            var result = new Dictionary<string, List<ISymbol>>(StringComparer.Ordinal);

            void Add(ISymbol member)
            {
                if (!result.TryGetValue(member.Name, out var list)) result[member.Name] = list = new List<ISymbol>();
                list.Add(member);
            }

            Add(type);
            foreach (var member in type.GetMembers())
            {
                if (member.IsImplicitlyDeclared || IsConstructor(member)) continue;
                Add(member);
            }

            for (var t = type.BaseType; t != null; t = t.BaseType)
            {
                foreach (var member in t.GetMembers())
                {
                    if (member.IsImplicitlyDeclared || IsConstructor(member)) continue;
                    if (!compilation.IsSymbolAccessibleWithin(member, type, type)) continue;
                    Add(member);
                }
            }

            return result;
        }

        private static HashSet<string> PropertyNames(INamedTypeSymbol type, Compilation compilation)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var t = type; t != null; t = t.BaseType)
            {
                foreach (var member in t.GetMembers())
                {
                    if (member is IPropertySymbol p && !p.IsIndexer
                        && (SymbolEqualityComparer.Default.Equals(t, type) || compilation.IsSymbolAccessibleWithin(p, type, type)))
                    {
                        names.Add(p.Name);
                    }
                }
            }

            return names;
        }

        private static IEnumerable<ISymbol> MembersInHierarchy(INamedTypeSymbol type, string name, Compilation compilation)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                foreach (var member in t.GetMembers(name))
                {
                    if (SymbolEqualityComparer.Default.Equals(t, type) || compilation.IsSymbolAccessibleWithin(member, type, type))
                    {
                        yield return member;
                    }
                }
            }
        }

        private static bool IsConstructor(ISymbol member) =>
            member is IMethodSymbol m && (m.MethodKind == MethodKind.Constructor || m.MethodKind == MethodKind.StaticConstructor);

        // ------------------------------------------------------------------ accessibility

        /// <summary>
        /// The first type in <paramref name="type"/> (itself, a containing type, a type argument
        /// or an array element type) that is less accessible than a public member of
        /// <paramref name="owner"/>, as display text; null when there is none. Mirrors the C#
        /// rule behind CS0053 (Roslyn's AccessCheck.IsAtLeastAsVisibleAs).
        /// </summary>
        private static string LessAccessibleType(ITypeSymbol type, INamedTypeSymbol owner)
        {
            switch (type)
            {
                case IArrayTypeSymbol array:
                    return LessAccessibleType(array.ElementType, owner);
                case IPointerTypeSymbol pointer:
                    return LessAccessibleType(pointer.PointedAtType, owner);
                case INamedTypeSymbol named when named.TypeKind != TypeKind.Error:
                    if (named.ContainingType != null)
                    {
                        var fromContaining = LessAccessibleType(named.ContainingType, owner);
                        if (fromContaining != null) return fromContaining;
                    }

                    if (!IsAsAccessibleAsPublicMemberOf(named, owner)) return named.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

                    foreach (var argument in named.TypeArguments)
                    {
                        var fromArgument = LessAccessibleType(argument, owner);
                        if (fromArgument != null) return fromArgument;
                    }

                    return null;
                default:
                    return null; // type parameters, dynamic, error types: nothing to check
            }
        }

        /// <summary>Is the accessibility domain of <paramref name="type"/> at least that of a
        /// public member declared in <paramref name="owner"/>?</summary>
        private static bool IsAsAccessibleAsPublicMemberOf(INamedTypeSymbol type, INamedTypeSymbol owner)
        {
            var declared = type.DeclaredAccessibility;
            if (declared == Accessibility.Public) return true;

            var internalAccess = SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, owner.ContainingAssembly)
                                 || (type.ContainingAssembly != null && owner.ContainingAssembly != null
                                     && type.ContainingAssembly.GivesAccessTo(owner.ContainingAssembly));
            var parent = type.ContainingType;

            // The chain the member's domain is made of: the public member in owner, then owner
            // in its container, and so on out to the namespace. One link that is at least as
            // restrictive as the type's accessibility is enough.
            if (IsAtLeastAsRestrictive(declared, parent, Accessibility.Public, owner, internalAccess)) return true;
            for (var t = owner; t != null; t = t.ContainingType)
            {
                if (IsAtLeastAsRestrictive(declared, parent, t.DeclaredAccessibility, t.ContainingType, internalAccess)) return true;
            }

            return false;
        }

        private static bool IsAtLeastAsRestrictive(Accessibility declared, INamedTypeSymbol parent, Accessibility link, INamedTypeSymbol linkContainer, bool internalAccess)
        {
            var linkIsInternalOrNarrower = link == Accessibility.Private || link == Accessibility.Internal || link == Accessibility.ProtectedAndInternal;
            switch (declared)
            {
                case Accessibility.Internal:
                    return linkIsInternalOrNarrower && internalAccess;
                case Accessibility.ProtectedAndInternal:
                    return linkIsInternalOrNarrower && internalAccess && ProtectedRestricts(parent, link, linkContainer);
                case Accessibility.Protected:
                    return ProtectedRestricts(parent, link, linkContainer);
                case Accessibility.ProtectedOrInternal:
                    if (parent == null) return false;
                    switch (link)
                    {
                        case Accessibility.Private:
                            return internalAccess || WithinSubclassOf(linkContainer, parent);
                        case Accessibility.Internal:
                        case Accessibility.ProtectedAndInternal:
                            return internalAccess;
                        case Accessibility.Protected:
                            return InheritsFromOrEquals(linkContainer, parent);
                        case Accessibility.ProtectedOrInternal:
                            return internalAccess && InheritsFromOrEquals(linkContainer, parent);
                        default:
                            return false;
                    }

                case Accessibility.Private:
                    if (link != Accessibility.Private || parent == null) return false;
                    for (var t = linkContainer; t != null; t = t.ContainingType)
                    {
                        if (SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, parent.OriginalDefinition)) return true;
                    }

                    return false;
                default:
                    return true; // not a declared accessibility of a type: leave it to the compiler
            }
        }

        private static bool ProtectedRestricts(INamedTypeSymbol parent, Accessibility link, INamedTypeSymbol linkContainer)
        {
            if (parent == null) return false;
            if (link == Accessibility.Private) return WithinSubclassOf(linkContainer, parent);
            if (link == Accessibility.Protected || link == Accessibility.ProtectedAndInternal) return InheritsFromOrEquals(linkContainer, parent);

            return false;
        }

        private static bool WithinSubclassOf(INamedTypeSymbol container, INamedTypeSymbol parent)
        {
            for (var t = container; t != null; t = t.ContainingType)
            {
                if (InheritsFromOrEquals(t, parent)) return true;
            }

            return false;
        }

        private static bool InheritsFromOrEquals(INamedTypeSymbol type, INamedTypeSymbol baseType)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, baseType.OriginalDefinition)) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ declarations

        private static TypeDeclarationSyntax FirstNonPartialDeclaration(INamedTypeSymbol type, CancellationToken cancellationToken)
        {
            foreach (var reference in type.DeclaringSyntaxReferences)
            {
                if (reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax declaration
                    && !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
                {
                    return declaration;
                }
            }

            return null;
        }

        private static TypeDeclaration[] ContainingTypes(INamedTypeSymbol type)
        {
            var chain = new List<TypeDeclaration>();
            for (var t = type.ContainingType; t != null; t = t.ContainingType) chain.Insert(0, Declaration(t));

            return chain.ToArray();
        }

        private static TypeDeclaration Declaration(INamedTypeSymbol type)
        {
            string keyword;
            if (type.IsRecord) keyword = type.TypeKind == TypeKind.Struct ? "record struct" : "record";
            else if (type.TypeKind == TypeKind.Struct) keyword = "struct";
            else if (type.TypeKind == TypeKind.Interface) keyword = "interface";
            else keyword = "class";

            var name = new StringBuilder(Escape(type.Name));
            if (type.TypeParameters.Length > 0)
            {
                name.Append('<');
                for (var i = 0; i < type.TypeParameters.Length; ++i)
                {
                    var p = type.TypeParameters[i];
                    if (i > 0) name.Append(", ");
                    if (p.Variance == VarianceKind.In) name.Append("in ");
                    else if (p.Variance == VarianceKind.Out) name.Append("out ");
                    name.Append(Escape(p.Name));
                }

                name.Append('>');
            }

            return new TypeDeclaration(keyword, name.ToString());
        }

        private static string MetadataName(INamedTypeSymbol type)
        {
            var parts = new List<string>();
            for (var t = type; t != null; t = t.ContainingType) parts.Insert(0, t.MetadataName);

            var ns = type.ContainingNamespace == null || type.ContainingNamespace.IsGlobalNamespace
                ? null
                : type.ContainingNamespace.ToDisplayString();
            var nested = string.Join("+", parts);

            return ns == null ? nested : ns + "." + nested;
        }

        private static string HintName(string metadataName)
        {
            var sb = new StringBuilder(metadataName.Length + 24);
            foreach (var c in metadataName)
            {
                sb.Append(char.IsLetterOrDigit(c) || c == '.' || c == '_' ? c : (c == '+' ? '.' : '_'));
            }

            return sb.Append(".ViewModel.g.cs").ToString();
        }

        // ------------------------------------------------------------------ helpers

        private static ClassModel Empty(string key, string hintName, List<DiagnosticInfo> diagnostics) =>
            new ClassModel(
                key,
                hintName,
                null,
                EquatableArray<TypeDeclaration>.Empty,
                null,
                EquatableArray<PropertyModel>.Empty,
                EquatableArray<CommandModel>.Empty,
                new EquatableArray<DiagnosticInfo>(diagnostics.ToArray()));

        private static AttributeData FindAttribute(ISymbol symbol, string metadataName)
        {
            foreach (var attribute in symbol.GetAttributes())
            {
                if (attribute.AttributeClass != null && IsType(attribute.AttributeClass, metadataName)) return attribute;
            }

            return null;
        }

        private static bool IsType(ITypeSymbol type, string metadataName)
        {
            if (type is not INamedTypeSymbol named || named.IsGenericType) return false;

            return named.ContainingType == null
                && named.ContainingNamespace != null
                && named.ContainingNamespace.ToDisplayString() + "." + named.MetadataName == metadataName;
        }

        private static bool DerivesFrom(INamedTypeSymbol type, string metadataName)
        {
            for (var t = type.BaseType; t != null; t = t.BaseType)
            {
                if (IsType(t, metadataName)) return true;
            }

            return false;
        }

        /// <summary>
        /// The string arguments of the attribute as written: a string literal, or the last name
        /// of a <c>nameof(...)</c>. Positional arguments when <paramref name="named"/> is null,
        /// otherwise the one named argument.
        /// </summary>
        private static List<string> ArgumentsFromSyntax(AttributeData attribute, CancellationToken cancellationToken, string named)
        {
            if (attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken) is not AttributeSyntax syntax
                || syntax.ArgumentList == null)
            {
                return null;
            }

            var result = new List<string>();
            foreach (var argument in syntax.ArgumentList.Arguments)
            {
                var name = argument.NameEquals?.Name.Identifier.ValueText;
                if (named == null ? name != null : name != named) continue;

                result.Add(StringFromSyntax(argument.Expression));
            }

            return result;
        }

        private static string StringFromSyntax(ExpressionSyntax expression)
        {
            switch (expression)
            {
                case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                    return literal.Token.ValueText;
                case InvocationExpressionSyntax invocation
                    when invocation.Expression is IdentifierNameSyntax { Identifier: { ValueText: "nameof" } }
                         && invocation.ArgumentList.Arguments.Count == 1:
                    switch (invocation.ArgumentList.Arguments[0].Expression)
                    {
                        case SimpleNameSyntax simple: return simple.Identifier.ValueText;
                        case MemberAccessExpressionSyntax access: return access.Name.Identifier.ValueText;
                        case QualifiedNameSyntax qualified: return qualified.Right.Identifier.ValueText;
                    }

                    return null;
                default:
                    return null;
            }
        }

        private static Location AttributeLocation(AttributeData attribute, ISymbol fallback, CancellationToken cancellationToken) =>
            attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation() ?? fallback.Locations.FirstOrDefault();

        private static DiagnosticInfo Diagnostic(string id, Location location, params string[] args) =>
            new DiagnosticInfo(id, LocationInfo.From(location), new EquatableArray<string>(args));

        private static string Display(INamedTypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

        public static string Escape(string identifier) =>
            SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None ? "@" + identifier : identifier;
    }
}
