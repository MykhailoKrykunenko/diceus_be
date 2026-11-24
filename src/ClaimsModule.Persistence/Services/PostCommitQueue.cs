using ClaimsModule.Application.Common.Abstractions;
using Microsoft.Extensions.Logging;

namespace ClaimsModule.Persistence.Services;

/// <summary>
/// Scoped queue of actions to run after the current unit of work commits. A failing action is logged,
/// not rethrown: the data is already committed, and the GL posting it would have queued stays
/// PostingStatus = Pending, where it is visible and can be retried.
/// </summary>
public sealed class PostCommitQueue(ILogger<PostCommitQueue> logger) : IPostCommitActions
{
    private readonly List<Func<CancellationToken, Task>> _actions = [];

    public void Enqueue(Func<CancellationToken, Task> action) => _actions.Add(action);

    public void Clear() => _actions.Clear();

    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        var pending = _actions.ToList();
        _actions.Clear();

        foreach (var action in pending)
        {
            try
            {
                await action(cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "A post-commit action failed; the committed data is unaffected.");
            }
        }
    }
}
