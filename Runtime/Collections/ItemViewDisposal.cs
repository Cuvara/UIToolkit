namespace Cuvara.UIToolkit.Collections
{
    using System;
    using System.Collections.Generic;

    /// <summary>Disposes a batch of row views so one that throws cannot leave the rest alive.</summary>
    internal static class ItemViewDisposal
    {
        /// <exception cref="AggregateException">One or more views threw; every view was still disposed.</exception>
        internal static void DisposeAll<T>(IEnumerable<T> views, string message)
            where T : IDisposable
        {
            List<Exception> failures = null;

            foreach (var view in views)
            {
                try
                {
                    view.Dispose();
                }
                catch (Exception exception)
                {
                    (failures ??= new()).Add(exception);
                }
            }

            if (failures != null) throw new AggregateException(message, failures);
        }
    }
}
