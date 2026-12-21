using YouTubeVideoPlayer.Twitch;

namespace YouTubeVideoPlayer.Tests.Twitch;

public class ConnectionAnnouncerTests
{
    [Fact]
    public void OnConnected_TheFirstTime_Greets()
    {
        var announcer = new ConnectionAnnouncer();

        Assert.Equal(ConnectionAnnouncer.ConnectedMessage, announcer.OnConnected());
    }

    [Fact]
    public void OnConnected_Later_SaysTheBotIsBack()
    {
        var announcer = new ConnectionAnnouncer();
        announcer.OnConnected();

        Assert.Equal(ConnectionAnnouncer.ReconnectedMessage, announcer.OnConnected());
        Assert.Equal(ConnectionAnnouncer.ReconnectedMessage, announcer.OnConnected());
    }

    [Fact]
    public void OnConnected_AfterACredentialSwap_SaysNothing_OnlyThatOnce()
    {
        var announcer = new ConnectionAnnouncer();
        announcer.OnConnected();

        announcer.ExpectQuietReconnect();

        Assert.Null(announcer.OnConnected());
        Assert.Equal(ConnectionAnnouncer.ReconnectedMessage, announcer.OnConnected()); // a lost connection afterwards
    }

    [Fact]
    public void OnConnected_AfterAFailedCredentialSwap_IsAnnouncedAgain()
    {
        var announcer = new ConnectionAnnouncer();
        announcer.OnConnected();
        announcer.ExpectQuietReconnect();

        announcer.CancelQuietReconnect();

        Assert.Equal(ConnectionAnnouncer.ReconnectedMessage, announcer.OnConnected());
    }

    [Fact]
    public void OnConnected_QuietBeforeTheFirstConnection_CountsAsConnected()
    {
        var announcer = new ConnectionAnnouncer();
        announcer.ExpectQuietReconnect();

        Assert.Null(announcer.OnConnected());
        Assert.Equal(ConnectionAnnouncer.ReconnectedMessage, announcer.OnConnected());
    }

    [Theory]
    [InlineData(TwitchConnectionState.Connected, true)]
    [InlineData(TwitchConnectionState.Connecting, false)]
    [InlineData(TwitchConnectionState.Disconnected, false)]
    [InlineData(TwitchConnectionState.LoginFailed, false)]
    [InlineData(TwitchConnectionState.SignInRequired, false)]
    public void Goodbye_OnlyWhileConnected(TwitchConnectionState state, bool saysGoodbye)
    {
        var announcer = new ConnectionAnnouncer();

        Assert.Equal(saysGoodbye ? ConnectionAnnouncer.GoodbyeMessage : null, announcer.Goodbye(state));
    }

    [Fact]
    public void Messages_AreTheOnesTheServiceUses()
    {
        Assert.Equal(ConnectionAnnouncer.ConnectedMessage, TwitchChatService.ConnectedMessage);
        Assert.Equal(ConnectionAnnouncer.ReconnectedMessage, TwitchChatService.ReconnectedMessage);
        Assert.Equal(ConnectionAnnouncer.GoodbyeMessage, TwitchChatService.GoodbyeMessage);
    }
}
