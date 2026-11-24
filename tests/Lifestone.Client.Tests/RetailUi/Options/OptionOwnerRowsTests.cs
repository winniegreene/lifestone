using System.Reflection;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.RetailUi.Chat;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Ui;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Options;

/// <summary>
/// The option rows whose owner was another window's and which retail's readers settle (docs/retail-ui.md section 21.8): HearAllegianceChat is read by the allegiance line's send
/// (<c>ClientCommunicationSystem::SendTurbineChat</c>, 11.6096 0x0057E820, from <c>DoTurbineChat_Allegiance</c> 0x0057F8B0), and UseMouseTurning by nothing but its toggle. No dats: the Action
/// API is the chat tests' recording proxy and the state a reducer harness's.
/// </summary>
public sealed class OptionOwnerRowsTests
{
    private const uint AllegianceRoom = 11;

    private static (ChatCommands Commands, ChatCommandsTests.Recorder Recorder) Make(uint options1)
    {
        var h = new ReducerHarness();
        h.Reducer.OnCharacterList(h.Context, new CharacterListMsg(0, [], 0, 11, "a", 1u, 1));
        h.EnterWorld();
        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options1 = options1, Options2 = 0x100 });
        h.Reducer.OnTurbineChatChannels(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, 0x0295), new TurbineChatChannelsEvent(AllegianceRoom, 2, 3, 4, 5, 10, 0, 7, 8, 9));
        var actions = DispatchProxy.Create<IActionApi, ChatCommandsTests.Recorder>();
        var recorder = (ChatCommandsTests.Recorder)(object)actions;
        return (new ChatCommands(actions, () => null, () => false) { State = () => h.State, RealTime = () => 1000.0 }, recorder);
    }

    [Fact]
    public void An_allegiance_line_is_refused_with_0x0551_while_HearAllegianceChat_is_off_and_goes_while_it_is_on()
    {
        WeenieErrorText.TryFormat(0x0551, ChatRooms.GlobalName(ChatRooms.ChatTypes.Allegiance), out _, out var notListening);

        var (off, offCalls) = Make(options1: 0);
        Assert.False(PlayerOptionTable.HearAllegianceChat.IsOn(off.State!.Invoke()!.Self.Qualities));
        Assert.Equal(notListening, Assert.Single(off.Run("/a hello").Lines).Text);
        Assert.Empty(offCalls.Calls);

        var (on, onCalls) = Make(options1: PlayerOptionTable.HearAllegianceChat.Mask);
        on.Run("/a hello");
        var call = Assert.Single(onCalls.Calls);
        Assert.Equal(("TurbineChat", AllegianceRoom.ToString(System.Globalization.CultureInfo.InvariantCulture)), (call.Name, call.Args[0]));
    }

    [Fact]
    public void The_rows_retail_settles_are_honoured_and_only_the_house_barrier_s_is_left()
    {
        Assert.Equal(("built", true), (PlayerOptionTable.HearAllegianceChat.Owner, PlayerOptionTable.HearAllegianceChat.Honoured));
        Assert.Equal(("server", true), (PlayerOptionTable.UseMouseTurning.Owner, PlayerOptionTable.UseMouseTurning.Honoured));
        Assert.Equal(["DisableHouseRestrictionEffects"], PlayerOptionTable.Every.Where(static o => !o.Honoured).Select(static o => o.Name));
    }
}
