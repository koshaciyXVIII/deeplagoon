#nullable enable
using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._DeepLagoon.Currency;
using Content.Server._DeepLagoon.DiscordLink;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._DeepLagoon.DiscordLink;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._DeepLagoon;

[TestFixture, NonParallelizable]
public sealed class NameColorTests
{
    [Test]
    public async Task NameColorRequiresRadianceTierAndFollowsLiveEntitlement()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Destructive = true, InLobby = true });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var player = pair.Player!;
            var supporters = entities.System<SharedDiscordBoostSystem>();
            var preferences = pair.Server.ResolveDependency<IServerPreferencesManager>();
            var slot = preferences.GetPreferences(player.UserId).SelectedCharacterIndex;
            var draft = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithNameColor("#123456");

            SetTestPass(entities, player, 2);
            Assert.That(supporters.CanCustomizeNameColor(player), Is.False);
            preferences.SetProfile(player.UserId, slot, draft, authoritative: false, persist: false).GetAwaiter().GetResult();
            var profile = (HumanoidCharacterProfile) preferences.GetPreferences(player.UserId).SelectedCharacter;
            Assert.That(profile.NameColor, Is.Empty, "Tiers below Radiance cannot save a custom name color");

            SetTestPass(entities, player, 3);
            Assert.That(supporters.CanCustomizeNameColor(player), Is.True);
            preferences.SetProfile(player.UserId, slot, draft, authoritative: false, persist: false).GetAwaiter().GetResult();
            profile = (HumanoidCharacterProfile) preferences.GetPreferences(player.UserId).SelectedCharacter;
            Assert.That(profile.NameColor, Is.EqualTo("#123456"));

            var character = entities.SpawnEntity("MobHuman", map.GridCoords);
            entities.System<SharedHumanoidAppearanceSystem>().LoadProfile(character, profile);
            pair.Server.PlayerMan.SetAttachedEntity(player, character);
            var appearance = entities.GetComponent<HumanoidAppearanceComponent>(character);
            Assert.That(appearance.NameColor, Is.EqualTo("#123456"));

            SetTestPass(entities, player, 2);
            Assert.That(appearance.NameColor, Is.Empty, "Dropping below Radiance removes the live name color");
            Assert.That(entities.GetComponent<HumanoidAppearanceComponent>(character).RequestedNameColor, Is.EqualTo("#123456"));

            SetTestPass(entities, player, 3);
            Assert.That(appearance.NameColor, Is.EqualTo("#123456"), "Restoring Radiance re-applies the saved color");

            SetTestPass(entities, player, 2);
            var sneaky = profile.WithNameColor("#654321");
            preferences.SetProfile(player.UserId, slot, sneaky, authoritative: false, persist: false).GetAwaiter().GetResult();
            profile = (HumanoidCharacterProfile) preferences.GetPreferences(player.UserId).SelectedCharacter;
            Assert.That(profile.NameColor, Is.EqualTo("#123456"), "A profile update without access keeps the old saved color");
            Assert.That(appearance.NameColor, Is.Empty);

            SetTestPass(entities, player, 3);
            Assert.That(appearance.NameColor, Is.EqualTo("#123456"));
            pair.Server.PlayerMan.SetAttachedEntity(player, null);
            Assert.That(appearance.NameColor, Is.Empty, "Detaching the player removes the live name color");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CustomNameColorIsShownInChatAndFallsBackAfterRevocation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Destructive = true });
        var map = await pair.CreateTestMap();
        const string name = "Color Tester";
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithName(name)
            .WithNameColor("#123456");
        EntityUid speaker = default;
        NetEntity netSpeaker = default;
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var player = pair.Player!;
            SetTestPass(entities, player, 3);
            speaker = entities.SpawnEntity("MobHuman", map.GridCoords);
            entities.System<SharedHumanoidAppearanceSystem>().LoadProfile(speaker, profile);
            pair.Server.PlayerMan.SetAttachedEntity(player, speaker);
            entities.System<MetaDataSystem>().SetEntityName(speaker, name);
            netSpeaker = entities.GetNetEntity(speaker);
        });
        await pair.RunTicksSync(5);
        await pair.Server.WaitAssertion(() =>
        {
            pair.Server.EntMan.System<ChatSystem>().TrySendInGameICMessage(speaker, "first message", InGameICChatType.Speak, false);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var clientEntities = pair.Client.EntMan;
            var clientSpeaker = clientEntities.GetEntity(netSpeaker);
            var clientAppearance = clientEntities.GetComponent<HumanoidAppearanceComponent>(clientSpeaker);
            Assert.That(clientAppearance.NameColor, Is.EqualTo("#123456"));
            var chat = pair.Client.ResolveDependency<Robust.Client.UserInterface.IUserInterfaceManager>()
                .GetUIController<ChatUIController>();
            var entry = chat.History.Last(item => item.Msg.Message.Contains("first message", StringComparison.OrdinalIgnoreCase));
            Assert.That(entry.Msg.WrappedMessage, Does.Contain($"[Name][color=#123456]{name}[/color][/Name]"));

            var customOnly = entry.Msg.WrappedMessage;
            Assert.That(chat.GetNameColor(name), Is.Not.EqualTo("#123456"));
            Assert.That(customOnly, Does.Not.Contain($"[Name][color={chat.GetNameColor(name)}]{name}[/color][/Name]"));
        });

        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            SetTestPass(entities, pair.Player!, 2);
            var appearance = entities.GetComponent<HumanoidAppearanceComponent>(speaker);
            Assert.That(appearance.NameColor, Is.Empty);
        });
        await pair.RunTicksSync(5);
        await pair.Server.WaitAssertion(() =>
        {
            pair.Server.EntMan.System<ChatSystem>().TrySendInGameICMessage(speaker, "second message", InGameICChatType.Speak, false);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var clientEntities = pair.Client.EntMan;
            var clientSpeaker = clientEntities.GetEntity(netSpeaker);
            Assert.That(clientEntities.GetComponent<HumanoidAppearanceComponent>(clientSpeaker).NameColor, Is.Empty);
            var chat = pair.Client.ResolveDependency<Robust.Client.UserInterface.IUserInterfaceManager>()
                .GetUIController<ChatUIController>();
            var entry = chat.History.Last(item => item.Msg.Message.Contains("second message", StringComparison.OrdinalIgnoreCase));
            var fallback = chat.GetNameColor(name);
            Assert.That(entry.Msg.WrappedMessage, Does.Contain($"[Name][color={fallback}]{name}[/color][/Name]"));
            Assert.That(entry.Msg.WrappedMessage, Does.Not.Contain("#123456"));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CharacterEditorEnablesNameColorOnlyWithRadianceTier()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Destructive = true, InLobby = true });
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        HumanoidProfileEditor editor = null!;
        await pair.Server.WaitAssertion(() => SetTestPass(pair.Server.EntMan, pair.Player!, 2));
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
            var lobby = ui.GetUIController<LobbyUIController>();
            lobby.OpenCharacterEditor();
            editor = (HumanoidProfileEditor) typeof(LobbyUIController).GetField("_profileEditor", fields)!.GetValue(lobby)!;
            var prefs = pair.Client.ResolveDependency<IClientPreferencesManager>().Preferences!;
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), prefs.SelectedCharacterIndex);
            using var state = JsonDocument.Parse(editor.CreateTguiProfileState("appearance").ToString());
            Assert.That(state.RootElement.GetProperty("canCustomizeNameColor").GetBoolean(), Is.False);
            Assert.That(state.RootElement.GetProperty("customNameColor").GetBoolean(), Is.False);
            Assert.That(editor.HandleTguiProfileAction("name-color-enabled", "{\"value\":true}"), Is.False);
            Assert.That(editor.HandleTguiProfileAction("name-color", "{\"value\":\"#12AB34\"}"), Is.False);
            Assert.That(editor.Profile!.NameColor, Is.Empty);
        });

        await pair.Server.WaitAssertion(() => SetTestPass(pair.Server.EntMan, pair.Player!, 3));
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
            using (var state = JsonDocument.Parse(editor.CreateTguiProfileState("appearance").ToString()))
            {
                Assert.That(state.RootElement.GetProperty("canCustomizeNameColor").GetBoolean(), Is.True);
                Assert.That(state.RootElement.GetProperty("customNameColor").GetBoolean(), Is.False);
            }

            Assert.That(editor.HandleTguiProfileAction("name-color-enabled", "{\"value\":true}"), Is.True);
            Assert.That(editor.Profile!.NameColor, Is.EqualTo("#FFD700"));
            Assert.That(editor.HandleTguiProfileAction("name-color", "{\"value\":\"#12AB34\"}"), Is.True);
            Assert.That(editor.Profile!.NameColor, Is.EqualTo("#12AB34"));
            using (var state = JsonDocument.Parse(editor.CreateTguiProfileState("appearance").ToString()))
            {
                Assert.That(state.RootElement.GetProperty("nameColor").GetString(), Is.EqualTo("#12AB34"));
                Assert.That(state.RootElement.GetProperty("customNameColor").GetBoolean(), Is.True);
            }

            Assert.That(editor.HandleTguiProfileAction("name-color", "{\"value\":\"red\"}"), Is.False);
            Assert.That(editor.Profile!.NameColor, Is.EqualTo("#12AB34"));
            Assert.That(editor.HandleTguiProfileAction("name-color-enabled", "{\"value\":false}"), Is.True);
            Assert.That(editor.Profile!.NameColor, Is.Empty);
            ui.WindowRoot.Children.OfType<CharacterEditorWindow>().Single().CloseConfirmed();
        });
        await pair.CleanReturnAsync();
    }

    private static void SetTestPass(IEntityManager entities, ICommonSession player, int tier)
    {
        entities.System<LagoonEconomySystem>().Remember(player,
            new LagoonEconomySnapshot(0, new LagoonEconomyState { Revision = long.MaxValue, PassTier = tier, PassTicks = TimeSpan.FromHours(1).Ticks }));
        typeof(DiscordLinkSystem).GetMethod("PublishBoosts", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(entities.System<DiscordLinkSystem>(), null);
    }
}
