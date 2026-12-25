using Content.Shared._DeepLagoon.DiscordLink;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.Server._DeepLagoon.BodyCustomization;

/// <summary>
/// Publishes the profile's chat name color only while the attached player has the required supporter tier.
/// </summary>
public sealed partial class NameColorAccessSystem : EntitySystem
{
    [Dependency] private SharedDiscordBoostSystem _supporters = default!;
    [Dependency] private ActorSystem _actors = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (TryComp<HumanoidAppearanceComponent>(args.Entity, out var humanoid))
            Refresh(args.Entity, humanoid);
    }

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        if (TryComp<HumanoidAppearanceComponent>(args.Entity, out var humanoid))
            SetNameColor(args.Entity, humanoid, string.Empty);
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (TryComp<HumanoidAppearanceComponent>(args.Mob, out var humanoid))
            Refresh(args.Mob, humanoid);
    }

    public void Refresh(EntityUid uid, HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(uid, ref humanoid, false))
            return;

        var allowed = _supporters.CanCustomizeNameColor(_actors.GetSession(uid));
        SetNameColor(uid, humanoid, allowed ? humanoid.RequestedNameColor : string.Empty);
    }

    private void SetNameColor(EntityUid uid, HumanoidAppearanceComponent humanoid, string value)
    {
        var valid = value is { Length: 7 } && value[0] == '#' && Color.TryFromHex(value, out _)
            ? value
            : string.Empty;
        if (humanoid.NameColor == valid)
            return;

        humanoid.NameColor = valid;
        Dirty(uid, humanoid);
    }
}
