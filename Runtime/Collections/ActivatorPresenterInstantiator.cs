#pragma warning disable CS0618 // deprecated together with the item presenters it builds

namespace Cuvara.UIToolkit.Collections
{
    using System;
    using Cuvara.UIToolkit.Core;

    /// <summary>
    /// Default <see cref="IPresenterInstantiator"/>: builds a presenter with
    /// <see cref="Activator.CreateInstance(Type)"/>.
    /// </summary>
    /// <remarks>
    /// The fallback the adapters use when no instantiator is supplied — a presenter with a
    /// parameterless constructor needs nothing more than this. A host with its own
    /// container binds <see cref="IPresenterInstantiator"/> to that container instead and
    /// passes it explicitly; this type never has to know that binding exists.
    /// </remarks>
    [System.Obsolete("Item presenters are deprecated and will be removed in 0.13. Row views are built by the Func<TItemView> factory given to ViewBindings.List, Grid or MultiTemplateList, so no presenter instantiator is needed; see Documentation~/MIGRATION-0.12.md.")]
    public sealed class ActivatorPresenterInstantiator : IPresenterInstantiator
    {
        /// <summary>Shared stateless instance; there is never a reason to allocate more than one.</summary>
        public static ActivatorPresenterInstantiator Instance { get; } = new();

        public object Instantiate(Type type)
        {
            return Activator.CreateInstance(type);
        }
    }
}
