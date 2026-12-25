using Content.Shared._DeepLagoon.DiscordLink;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private const string DefaultNameColor = "#FFD700";

    private bool CanCustomizeNameColor() =>
        _entManager.System<SharedDiscordBoostSystem>().CanCustomizeNameColor(_playerManager.LocalSession);

    private bool SetNameColorOverride(bool enabled)
    {
        if (Profile == null || !CanCustomizeNameColor())
            return false;

        Profile = Profile.WithNameColor(enabled
            ? (Profile.NameColor.Length == 0 ? DefaultNameColor : Profile.NameColor)
            : string.Empty);
        SetDirty();
        return true;
    }
}
