namespace Cuvara.UIToolkit.SourceGenerator.Tests
{
    using Xunit;

    /// <summary>
    /// What the generator writes, one snapshot per shape. Each test also asserts the output
    /// compilation (input + generated, C# 9) has zero errors and the generated code no warning.
    /// </summary>
    public sealed class SnapshotTests
    {
        /// <summary>Inputs shared with the shipped-DLL equivalence test.</summary>
        internal static readonly (string Name, string Input)[] MainInputs =
        {
            (nameof(FieldNamingForms), FieldNamingFormsInput),
            (nameof(AlsoNotifySeveralNames), AlsoNotifyInput),
            (nameof(CommandSignatures), CommandSignaturesInput),
            (nameof(CommandsGetLifetimeOnlyWhenPresent), LifetimeInput),
            (nameof(CanExecuteForms), CanExecuteInput),
            (nameof(GenericClass), GenericClassInput),
            (nameof(NestedClass), NestedClassInput),
        };

        private const string FieldNamingFormsInput = @"
using Cuvara.UIToolkit.ViewModel;

namespace Game.UI
{
    public partial class WalletViewModel : BindableViewModel
    {
        [ObservableProperty] private int gold;
        [ObservableProperty] private int _silver;
        [ObservableProperty] private int m_copper;
        [ObservableProperty] private string title;
        [ObservableProperty] private int @event;
    }
}
";

        private const string AlsoNotifyInput = @"
using Cuvara.UIToolkit.ViewModel;

namespace Game.UI
{
    public partial class WalletViewModel : BindableViewModel
    {
        [ObservableProperty(nameof(GoldCaption), nameof(Wealth), nameof(Total))]
        private int gold;

        [ObservableProperty]
        private int gems;

        public string GoldCaption => this.gold + "" gold"";

        public bool Wealth => this.gold > 1000;

        public int Total => this.gold + this.gems;
    }
}
";

        private const string CommandSignaturesInput = @"
using System.Threading;
using Cuvara.UIToolkit.ViewModel;
using Cysharp.Threading.Tasks;

namespace Game.UI
{
    public partial class ShopViewModel : BindableViewModel
    {
        [UICommand] private void Close() { }
        [UICommand] private void Select(int index) { }
        [UICommand] private UniTask RefreshAsync() => default;
        [UICommand] private UniTask Load(CancellationToken cancellationToken) => default;
        [UICommand] private UniTask BuyAsync(string itemId) => default;
        [UICommand] private UniTask SellAsync(string itemId, CancellationToken cancellationToken) => default;
    }
}
";

        private const string LifetimeInput = @"
using System.Threading;
using Cuvara.UIToolkit.Flow;
using Cuvara.UIToolkit.ViewModel;
using Cysharp.Threading.Tasks;

namespace Game.UI
{
    public partial class ShopScreenViewModel : BaseScreenViewModel
    {
        [UICommand] private void Close() { }
        [UICommand] private UniTask RefreshAsync() => default;
        [UICommand] private UniTask BuyAsync(string itemId, CancellationToken cancellationToken) => default;
    }

    public partial class RowViewModel : BindableViewModel
    {
        [UICommand] private UniTask RefreshAsync() => default;
    }
}
";

        private const string CanExecuteInput = @"
using Cuvara.UIToolkit.Flow;
using Cuvara.UIToolkit.ViewModel;
using Cysharp.Threading.Tasks;

namespace Game.UI
{
    public partial class FormViewModel : BaseScreenViewModel
    {
        private bool isDirty;

        [ObservableProperty] private bool isValid;

        public bool CanSubmit => this.isDirty && this.isValid;

        [UICommand(CanExecute = nameof(CanSubmit))] private void Submit() { }
        [UICommand(CanExecute = nameof(isDirty))] private void Revert() { }
        [UICommand(CanExecute = nameof(CanClear))] private void Clear() { }
        [UICommand(CanExecute = nameof(IsValid))] private UniTask SendAsync() => default;
        [UICommand(CanExecute = ""CanSubmit"")] private UniTask Upload(string path) => default;
        [UICommand(CanExecute = null)] private void Reset() { }

        private bool CanClear() => this.isDirty;
    }
}
";

        private const string GenericClassInput = @"
using System.Collections.Generic;
using Cuvara.UIToolkit.ViewModel;
using Cysharp.Threading.Tasks;

namespace Game.UI
{
    public partial class PickerViewModel<TItem, TKey> : BindableViewModel
        where TItem : class
    {
        [ObservableProperty] private TItem selected;
        [ObservableProperty] private List<TKey> keys;
        [ObservableProperty] private Dictionary<TKey, TItem[]> index;

        [UICommand] private void Pick(TItem item) { }
        [UICommand] private UniTask RemoveAsync(TKey key) => default;
    }
}
";

        private const string NestedClassInput = @"
using Cuvara.UIToolkit.ViewModel;

namespace Game.UI
{
    public static partial class Screens
    {
        public partial class Outer<T>
        {
            internal partial struct Holder
            {
                public partial class Inner : BindableViewModel
                {
                    [ObservableProperty] private T value;
                    [UICommand] private void Ping() { }
                }
            }
        }
    }
}
";

        [Fact]
        public void FieldNamingForms() => Harness.AssertGenerates(nameof(this.FieldNamingForms), FieldNamingFormsInput);

        [Fact]
        public void AlsoNotifySeveralNames() => Harness.AssertGenerates(nameof(this.AlsoNotifySeveralNames), AlsoNotifyInput);

        [Fact]
        public void PartialHookImplementedByUser()
        {
            const string input = @"
using Cuvara.UIToolkit.ViewModel;

namespace Game.UI
{
    public partial class WalletViewModel : BindableViewModel
    {
        [ObservableProperty] private int gold;

        public int Changes { get; private set; }

        partial void OnGoldChanged(int value) => this.Changes += value;
    }
}
";
            Harness.AssertGenerates(nameof(this.PartialHookImplementedByUser), input);
        }

        [Fact]
        public void FieldTypes()
        {
            const string input = @"
using System;
using System.Collections.Generic;
using Cuvara.UIToolkit.ViewModel;
using Other.Library;

namespace Game.UI
{
    public partial class TypesViewModel : BindableViewModel
    {
        public enum TabKind { Main, Settings }

        [ObservableProperty] private int[] scores;
        [ObservableProperty] private string[][] grid;
        [ObservableProperty] private List<string> names;
        [ObservableProperty] private Dictionary<string, List<int?>> lookup;
        [ObservableProperty] private int? maybe;
        [ObservableProperty] private DateTime? when;
        [ObservableProperty] private Item item;
        [ObservableProperty] private Point point;
        [ObservableProperty] private Mode mode;
        [ObservableProperty] private Box<int>.Lid lid;
        [ObservableProperty] private TabKind tab;
        [ObservableProperty] private (int Count, string Label) pair;
        [ObservableProperty] private object anything;
        [ObservableProperty] private Action<string> callback;
    }
}
";
            Harness.AssertGenerates(nameof(this.FieldTypes), input);
        }

        [Fact]
        public void LessThanPublicTypesThatAreAccessibleEnough()
        {
            // A generated member is public, but its accessibility domain is that of the class:
            // an internal ViewModel may use internal types, and a ViewModel nested privately in
            // Outer may use types private or protected in Outer. No CUVUI004/005, no CS0053.
            const string input = @"
using System.Collections.Generic;
using Cuvara.UIToolkit.ViewModel;

namespace Game.UI
{
    internal sealed class Hidden { }

    internal partial class InternalViewModel : BindableViewModel
    {
        [ObservableProperty] private Hidden hidden;
        [ObservableProperty] private List<Hidden> all;
        [UICommand] private void Pick(Hidden value) { }
    }

    public partial class Outer
    {
        private sealed class Secret { }

        protected class Shared { }

        private partial class PrivateViewModel : BindableViewModel
        {
            [ObservableProperty] private Secret secret;
            [ObservableProperty] private Hidden hidden;
            [UICommand] private void Use(Secret value) { }
        }

        protected partial class ProtectedViewModel : BindableViewModel
        {
            [ObservableProperty] private Shared shared;
        }
    }
}
";
            Harness.AssertGenerates(nameof(this.LessThanPublicTypesThatAreAccessibleEnough), input);
        }

        [Fact]
        public void GenericClass() => Harness.AssertGenerates(nameof(this.GenericClass), GenericClassInput);

        [Fact]
        public void NestedClass() => Harness.AssertGenerates(nameof(this.NestedClass), NestedClassInput);

        [Fact]
        public void GlobalNamespace()
        {
            const string input = @"
using Cuvara.UIToolkit.ViewModel;

public partial class GlobalViewModel : BindableViewModel
{
    [ObservableProperty] private int count;
    [UICommand] private void Increment() { }
}
";
            Harness.AssertGenerates(nameof(this.GlobalNamespace), input);
        }

        [Fact]
        public void PartialClassAcrossFiles()
        {
            // The class model is built from the symbol, so members from both parts land in one file.
            const string input = @"
using Cuvara.UIToolkit.ViewModel;

namespace Game.UI
{
    public partial class SplitViewModel : BindableViewModel
    {
        [ObservableProperty] private int first;
    }

    public partial class SplitViewModel
    {
        [ObservableProperty] private int second;
        [UICommand] private void Go() { }
    }
}
";
            Harness.AssertGenerates(nameof(this.PartialClassAcrossFiles), input);
        }

        [Fact]
        public void CommandSignatures() => Harness.AssertGenerates(nameof(this.CommandSignatures), CommandSignaturesInput);

        [Fact]
        public void CommandsGetLifetimeOnlyWhenPresent() => Harness.AssertGenerates(nameof(this.CommandsGetLifetimeOnlyWhenPresent), LifetimeInput);

        [Fact]
        public void CanExecuteForms() => Harness.AssertGenerates(nameof(this.CanExecuteForms), CanExecuteInput);

        [Fact]
        public void UICommandAttributeResolvesNextToUICommandClass()
        {
            // [UICommand] binds to UICommandAttribute although class UICommand is in the same
            // namespace: C# only considers Attribute-derived types for an attribute name. The
            // class is used as a field type too, so both are in scope at once.
            const string input = @"
using Cuvara.UIToolkit.ViewModel;

namespace Game.UI
{
    public partial class MenuViewModel : BindableViewModel
    {
        private UICommand handWritten;

        public UICommand HandWritten => this.handWritten ??= new UICommand(() => { });

        [UICommand] private void Open() { }
    }
}
";
            var outcome = Harness.AssertGenerates(nameof(this.UICommandAttributeResolvesNextToUICommandClass), input);
            Assert.Contains("OpenCommand", outcome.Generated);
        }

        [Fact]
        public void AsyncSuffixOnlyStrippedWhenSomethingRemains()
        {
            const string input = @"
using Cuvara.UIToolkit.ViewModel;
using Cysharp.Threading.Tasks;

namespace Game.UI
{
    public partial class EdgeViewModel : BindableViewModel
    {
        [UICommand] private UniTask Async() => default;
        [UICommand] private void SaveAsyncly() { }
    }
}
";
            Harness.AssertGenerates(nameof(this.AsyncSuffixOnlyStrippedWhenSomethingRemains), input);
        }

        [Fact]
        public void ClassWithoutAttributesGetsNoFile()
        {
            var outcome = Harness.Run(@"
using Cuvara.UIToolkit.ViewModel;
namespace Game.UI { public partial class PlainViewModel : BindableViewModel { private int gold; } }
");
            Assert.Empty(outcome.Result.Results[0].GeneratedSources);
            Assert.Empty(outcome.GeneratorDiagnostics);
        }
    }
}
