namespace Microsoft.UI.Dispatching;

public sealed class DispatcherQueue
{
    public bool TryEnqueue(Action action) => RedControlUtility.UiQueue.Post is { } post && Post(post, action);

    private static bool Post(Action<Action> post, Action action)
    {
        post(action);
        return true;
    }
}
