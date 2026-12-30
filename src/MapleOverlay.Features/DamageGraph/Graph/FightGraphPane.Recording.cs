namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The video of the fight that the player linked, watched from any moment of the graph.</summary>
internal sealed partial class FightGraphPane
{
    internal LinkedRecording Recording { get; }

    private void RecordingClicked()
    {
        if (_browser is not { Name: { } name, Current: { } fight })
        {
            return;
        }
        if (fight.Recording is null)
        {
            Recording.Link(name, fight);
        }
        else
        {
            Menus.Toggle(_recordingButton, Recording.Menu(name, fight));
        }
    }

    private void Watch(double seconds)
    {
        if (_browser is { Name: { } name, Current: { } fight })
        {
            Recording.Watch(name, fight, seconds);
        }
    }
}
