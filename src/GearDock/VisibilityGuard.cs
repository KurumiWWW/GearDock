namespace GearDock;

internal sealed class VisibilityGuard
{
    private long? _hiddenSince;
    private long _retryAfter;

    public bool ShouldRecreate(bool shellCloaked, long nowMs)
    {
        if (!shellCloaked)
        {
            _hiddenSince = null;
            return false;
        }

        // Allow transient shell animations to finish and bound recovery attempts.
        _hiddenSince ??= nowMs;
        if (nowMs - _hiddenSince < 1000 || nowMs < _retryAfter) return false;
        _retryAfter = nowMs + 10000;
        return true;
    }
}
