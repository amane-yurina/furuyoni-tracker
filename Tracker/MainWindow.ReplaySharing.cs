using System.Windows;

namespace Furuyoni;

public partial class MainWindow
{
    readonly ReplaySharing? replaySharing;

    void ScheduleReplaySharing()
    {
        if (!closed && settings.ShareReplays == true && replaySharing != null)
            _ = replaySharing.Schedule(snapshot.Games);
    }

    bool? ChangeReplaySharing(Window owner)
    {
        if (settings.ShareReplays == true) SetReplaySharing(false, owner);
        else PromptForReplaySharing(owner);
        return settings.ShareReplays;
    }

    void PromptForReplaySharing(Window owner)
    {
        if (replaySharing == null || closed) return;
        var dialog = new ReplaySharingWindow(replaySharing.PrivacyPolicyUri) { Owner = owner };
        SetReplaySharing(dialog.ShowDialog() == true, owner);
    }

    void SetReplaySharing(bool enabled, Window owner)
    {
        var updated = settings with { ShareReplays = enabled };
        if (!enabled)
        {
            settings = updated;
            replaySharing?.Pause();
        }

        try { updated.Save(dataDir); }
        catch (Exception e) when (ReplayLibrary.Recoverable(e))
        {
            MessageBox.Show(owner, L.T("replaySharingSaveFailed"), L.T("replaySharingTitle"));
            return;
        }

        settings = updated;
        ScheduleReplaySharing();
    }
}
