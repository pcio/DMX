using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

/// <summary>Evaluates a show against a fixed rig, starting at full output and applying blackout on stop.</summary>
public sealed class ShowPlayback
{
    private readonly DmxOutputCoordinator _engine;
    private readonly OfflineShowPlayer _player;

    public ShowPlayback(LightingShow show, DmxOutputCoordinator engine)
    {
        ArgumentNullException.ThrowIfNull(show);
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        var composer = new ShowFrameComposer(engine.Fixtures);
        _player = new OfflineShowPlayer(show, engine.Profiles);
        foreach (var state in show.States) composer.ComposeRawFrame(state.Scene.Fixtures);
    }

    public OfflinePlayerState State => _player.State;
    public ShowRunner Runner => _player.Runner;

    public void Start()
    {
        if (_player.State != OfflinePlayerState.Stopped) throw new InvalidOperationException("Stop playback before starting again.");
        _engine.Blackout();
        _player.Start();
        Apply();
        _engine.SetMasterDimmer(255);
    }
    public void Pause() => _player.Pause();
    public void Resume() => _player.Resume();
    public void SelectState(Guid stateId)
    {
        if (_player.State != OfflinePlayerState.Paused) throw new InvalidOperationException("Select a scene only while playback is paused.");
        _player.Runner.SelectState(stateId);
        Apply();
    }
    public void Advance(double seconds) { _player.Advance(seconds); Apply(); }
    public bool TriggerManual() { var result = _player.TriggerManual(); Apply(); return result; }
    public void Stop() { _player.Stop(); _engine.Blackout(); }
    private void Apply() => _engine.ApplyShowValues(_player.Runner.FixtureValues);
}
