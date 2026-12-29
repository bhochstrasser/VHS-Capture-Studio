using System.Threading;

namespace Studio;

// One-slot mailbox: media workers never queue thousands of UI updates.
// Each job owns its mailbox, so completed jobs cannot change a new dialog state.
internal sealed class LatestProgress<T> where T : class
{
    private T? latest;
    internal void Publish(T value) => Interlocked.Exchange(ref latest,value);
    internal T? Take() => Interlocked.Exchange(ref latest,null);
}
