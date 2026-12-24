namespace Cuvara.UIToolkit.Tests
{
    using System.Collections.Generic;
    using Cuvara.UIToolkit.ViewModel;
    using NUnit.Framework;
    using Unity.Properties;

    /// <summary>The <c>Set</c>-with-callback overload and <c>NotifyAlso</c>, as plain C#.</summary>
    public class BindableViewModelHelpersTests
    {
        private sealed class WalletViewModel : BindableViewModel
        {
            private int gold;

            public int ChangedCallbacks { get; private set; }

            [CreateProperty]
            public int Gold
            {
                get => this.gold;
                set
                {
                    if (this.Set(ref this.gold, value, () => ++this.ChangedCallbacks)) this.NotifyAlso(nameof(this.GoldCaption));
                }
            }

            [CreateProperty]
            public string GoldCaption => $"{this.gold} g";
        }

        [Test]
        public void TheCallback_RunsOnlyOnRealChange_AndDependentsAreNotified()
        {
            var wallet = new WalletViewModel();
            var raised = new List<string>();
            wallet.propertyChanged += (_, args) => raised.Add(args.propertyName.ToString());

            wallet.Gold = 5;
            wallet.Gold = 5;

            Assert.That(wallet.ChangedCallbacks, Is.EqualTo(1));
            Assert.That(raised, Is.EqualTo(new[] { nameof(WalletViewModel.Gold), nameof(WalletViewModel.GoldCaption) }));
        }
    }
}
