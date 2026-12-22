using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using YouTubeVideoPlayer.Tests.TestSupport;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.Twitch.Commands;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.Tests.Twitch;

/// <summary>What <c>!shuffle</c>, <c>!playlistshuffle</c> and <c>!autovote</c> have in common.</summary>
public class SwitchCommandTests
{
    /// <summary>A switch in memory that counts its changes.</summary>
    private sealed class Lamp : SwitchCommand
    {
        private bool _on;

        public Lamp(bool on, TimeSpan cooldown = default, ILog? log = null) : base(log ?? TestLog.Null, cooldown) => _on = on;

        public int Changes { get; private set; }

        public bool Broken { get; init; }

        public string? Blocked { get; init; }

        public override string Name => "lamp";

        public override string Description => "A lamp.";

        protected override bool IsOn => _on;

        protected override string? Obstacle => Blocked;

        protected override string FailedReply => "It is broken.";

        protected override void Set(bool on)
        {
            if (Broken)
                throw new IOException("no power");

            _on = on;
            Changes++;
        }

        protected override string Describe(string now) => $"The lamp is {now}{(_on ? "ON" : "OFF")}.";
    }

    private static Task<string?> RunAsync(SwitchCommand command, string text) => command.ExecuteAsync(Chat.Command(text));

    [Theory]
    [InlineData("!lamp")]
    [InlineData("!lamp status")]
    [InlineData("!lamp onn")]
    [InlineData("!lamp please on")]
    public async Task AnythingButOnOrOff_TellsTheState(string text)
    {
        var lamp = new Lamp(on: false);

        Assert.False(lamp.IsUsedIn(Chat.Command(text)));
        Assert.Equal("The lamp is OFF.", await RunAsync(lamp, text));
        Assert.Equal(0, lamp.Changes);
    }

    [Theory]
    [InlineData(false, "!lamp on", "The lamp is now ON.")]
    [InlineData(false, "!lamp ON", "The lamp is now ON.")]
    [InlineData(true, "!lamp off", "The lamp is now OFF.")]
    [InlineData(true, "!lamp Off please", "The lamp is now OFF.")]
    public async Task OnAndOff_ChangeIt_AndTellTheNewState(bool before, string text, string expected)
    {
        var lamp = new Lamp(before);

        Assert.True(lamp.IsUsedIn(Chat.Command(text)));
        Assert.Equal(expected, await RunAsync(lamp, text));
        Assert.Equal(1, lamp.Changes);
    }

    /// <summary>Two moderators who react at the same time do not cancel each other out, as two toggles did.</summary>
    [Fact]
    public async Task ASecondOn_ChangesNothing()
    {
        var lamp = new Lamp(on: false);

        await RunAsync(lamp, "!lamp on");
        var second = await RunAsync(lamp, "!lamp on");

        Assert.Equal("The lamp is ON.", second);
        Assert.Equal(1, lamp.Changes);
    }

    [Fact]
    public async Task AnObstacle_IsTheReplyToAChange()
    {
        var lamp = new Lamp(on: true) { Blocked = "It is glued." };

        Assert.Equal("It is glued.", await RunAsync(lamp, "!lamp off"));
        Assert.Equal("The lamp is ON.", await RunAsync(lamp, "!lamp"));
        Assert.Equal(0, lamp.Changes);
    }

    [Fact]
    public async Task AFailedChange_SaysSo_AndIsLogged()
    {
        var log = new RecordingLog();

        Assert.Equal("It is broken.", await RunAsync(new Lamp(on: false, log: log) { Broken = true }, "!lamp on"));
        Assert.Contains("!lamp on failed.", log.Content);
    }

    [Fact]
    public void EverybodyCanAsk_OnlyModeratorsBroadcasterAndPrivilegedUsersCanSwitch() => UiContext.Run(async () =>
    {
        var chat = Chat.Channel(out var sent);
        var lamp = new Lamp(on: false);
        using var manager = new ChatCommandManager(TestLog.Null, chat, new IChatCommand[] { lamp }, new[] { "friend" }, new FakeTimeProvider());

        chat.Say("!lamp on", user: "viewer");
        await Async.SettleAsync();
        Assert.Empty(sent); // ignored silently, like every moderator command
        Assert.Equal(0, lamp.Changes);

        chat.Say("!lamp", user: "viewer");
        chat.Say("!lamp on", user: "mod", moderator: true);
        chat.Say("!lamp off", user: "streamer", broadcaster: true);
        chat.Say("!lamp on", user: "friend"); // listed in privilegedUsers
        await Async.SettleAsync();

        Assert.Equal(new[] { "The lamp is OFF.", "The lamp is now ON.", "The lamp is now OFF.", "The lamp is now ON." }, sent);
    });

    [Fact]
    public void AViewerWhoAsks_DoesNotBlockTheModerator_ButEachPartHasItsCooldown() => UiContext.Run(async () =>
    {
        var chat = Chat.Channel(out var sent);
        var time = new FakeTimeProvider();
        var lamp = new Lamp(on: false, TimeSpan.FromSeconds(5));
        using var manager = new ChatCommandManager(TestLog.Null, chat, new IChatCommand[] { lamp }, Array.Empty<string>(), time);

        chat.Say("!lamp", user: "viewer");
        chat.Say("!lamp on", user: "viewer"); // not allowed, so it starts no cooldown either
        chat.Say("!lamp on", user: "mod", moderator: true);
        chat.Say("!lamp", user: "viewer");
        chat.Say("!lamp off", user: "mod2", moderator: true);
        await Async.SettleAsync();
        Assert.Equal(new[] { "The lamp is OFF.", "The lamp is now ON." }, sent);

        time.Advance(TimeSpan.FromSeconds(5));
        chat.Say("!lamp off", user: "mod2", moderator: true);
        await Async.SettleAsync();
        Assert.Equal("The lamp is now OFF.", sent.Last());
    });

    [Fact]
    public void TheCommandLists_ShowTheCommandToEverybody_AndItsSwitchToModerators() => UiContext.Run(async () =>
    {
        var chat = Chat.Channel(out var sent);
        ChatCommandManager? manager = null;
        manager = new ChatCommandManager(TestLog.Null,
            chat,
            new IChatCommand[]
            {
                new Lamp(on: false),
                new VodCommandsCommand(() => manager!.Commands, TimeSpan.Zero),
                new ModVodCommandsCommand(() => manager!.Commands, TimeSpan.Zero)
            },
            Array.Empty<string>());

        chat.Say("!vodcommands");
        chat.Say("!modvodcommands", moderator: true);
        await Async.SettleAsync();
        manager.Dispose();

        Assert.Equal(new[] { "Commands: !lamp", "Moderator commands: !lamp on/off" }, sent);
    });

    /// <summary>The app has the three on/off commands, and the separate status and toggle commands are gone.</summary>
    [Fact]
    public void TheApp_HasThreeSwitches_InsteadOfStatusAndToggleCommands()
    {
        var commands = typeof(IChatCommand).Assembly.GetTypes()
            .Where(t => typeof(IChatCommand).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false })
            .Select(t => (IChatCommand)RuntimeHelpers.GetUninitializedObject(t))
            .ToList();

        var switches = commands.OfType<SwitchCommand>().ToList();
        Assert.Equal(new[] { "autovote", "playlistshuffle", "shuffle" }, switches.Select(c => c.Name).OrderBy(n => n));
        Assert.All(switches, c => Assert.Contains($"!{c.Name} on or !{c.Name} off", c.Description));
        Assert.DoesNotContain(commands, c => c.Name.StartsWith("toggle") || c.Name.EndsWith("status"));
    }
}
