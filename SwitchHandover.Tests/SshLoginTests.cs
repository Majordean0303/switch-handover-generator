using System.Reflection;
using Renci.SshNet;
using Renci.SshNet.Common;
using SwitchHandover.Core.Services;

namespace SwitchHandover.Tests;

public class SshLoginTests
{
    private static readonly DeviceCredentials Credentials = new() { Username = "test-user", Password = "test-pass", Secret = "test-secret" };

    [Theory]
    [InlineData("Password:", false, "test-pass")]
    [InlineData("\r\nPassword: ", false, "test-pass")]
    [InlineData("test-user@switch.example's password:", false, "test-pass")]
    [InlineData("Username:", true, "test-user")]
    [InlineData("Username: ", false, "test-user")]
    [InlineData("login:", true, "test-user")]
    [InlineData("Password:", true, null)]
    [InlineData("test-user@switch.example's password:", true, null)]
    [InlineData("One-time code:", false, null)]
    [InlineData("Password: one-time code:", false, null)]
    [InlineData("New password:", false, null)]
    [InlineData("Retype new password:", false, null)]
    [InlineData("", false, null)]
    public void AnswersOnlyKnownLoginQuestions(string question, bool isEchoed, string? expected) =>
        Assert.Equal(expected, SshTelnetSessionFactory.AnswerKeyboardQuestion(question, isEchoed, Credentials));

    [Fact]
    public void ConnectionOffersPasswordAndKeyboardInteractive()
    {
        var connection = SshTelnetSessionFactory.CreateSshConnection("switch.example", Credentials, new ConnectionSettings(SshPort: 2222));

        Assert.Equal("switch.example", connection.Host);
        Assert.Equal(2222, connection.Port);
        Assert.Equal("test-user", connection.Username);
        Assert.Equal(TimeSpan.FromSeconds(10), connection.Timeout);
        Assert.Collection(connection.AuthenticationMethods,
            method => Assert.IsType<PasswordAuthenticationMethod>(method),
            method => Assert.IsType<KeyboardInteractiveAuthenticationMethod>(method));
        Assert.All(connection.AuthenticationMethods, method => Assert.Equal("test-user", method.Username));
    }

    [Fact]
    public void KeyboardInteractiveQuestionsAreAnsweredByTheRule()
    {
        var connection = SshTelnetSessionFactory.CreateSshConnection("switch.example", Credentials, new ConnectionSettings());
        var keyboard = Assert.Single(connection.AuthenticationMethods.OfType<KeyboardInteractiveAuthenticationMethod>());
        AuthenticationPrompt[] prompts = [new(0, true, "Username:"), new(1, false, "Password:"), new(2, true, "Password:"), new(3, false, "One-time code:")];

        // SSH.NET raises this event itself when the server asks; without a server the test calls the subscribed handler.
        var field = typeof(KeyboardInteractiveAuthenticationMethod).GetField(nameof(KeyboardInteractiveAuthenticationMethod.AuthenticationPrompt), BindingFlags.Instance | BindingFlags.NonPublic);
        var handler = Assert.IsType<EventHandler<AuthenticationPromptEventArgs>>(field?.GetValue(keyboard));
        handler(keyboard, new AuthenticationPromptEventArgs("test-user", "", "", prompts));

        Assert.Equal(["test-user", "test-pass", null, null], prompts.Select(prompt => prompt.Response));
    }
}
