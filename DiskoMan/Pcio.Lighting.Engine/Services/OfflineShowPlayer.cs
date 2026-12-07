using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

public enum OfflinePlayerState { Stopped, Playing, Paused }

public sealed class OfflineShowPlayer
{
    private readonly ShowRunner _runner;
    public OfflineShowPlayer(LightingShow show, IEnumerable<FixtureProfile> profiles) : this(new ShowRunner(show, profiles)) { }
    public OfflineShowPlayer(ShowRunner runner) => _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    public OfflinePlayerState State { get; private set; }
    public ShowRunner Runner => _runner;

    public void Start()
    {
        if (State != OfflinePlayerState.Stopped) throw new InvalidOperationException("Stop playback before starting again.");
        _runner.Reset();
        try { _runner.Advance(0); }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException) { Stop(); throw; }
        State = OfflinePlayerState.Playing;
    }
    public void Pause()
    {
        if (State != OfflinePlayerState.Playing) throw new InvalidOperationException("Playback is not running.");
        State = OfflinePlayerState.Paused;
    }
    public void Resume()
    {
        if (State != OfflinePlayerState.Paused) throw new InvalidOperationException("Playback is not paused.");
        State = OfflinePlayerState.Playing;
    }
    public void Stop() { _runner.Reset(); State = OfflinePlayerState.Stopped; }
    public void Advance(double seconds)
    {
        if (State != OfflinePlayerState.Playing) throw new InvalidOperationException("Playback is not running.");
        try { _runner.Advance(seconds); }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException) { Stop(); throw; }
    }
    public bool TriggerManual()
    {
        if (State != OfflinePlayerState.Playing) throw new InvalidOperationException("Playback is not running.");
        try { return _runner.TriggerManual(); }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException) { Stop(); throw; }
    }
}
