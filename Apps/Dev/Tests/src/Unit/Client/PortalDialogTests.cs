using Markwardt.Portal.Modules.Ui;

namespace Markwardt.Portal.Dev.Tests;

public sealed class PortalDialogTests
{
    [Fact]
    public void ADialogsAddressKeepsThePageAndReplacesWhatAnotherDialogSaid()
    {
        FakeNavigation navigation = new("http://dev.test/changes/a?tab=work&dialog=messages&to=kim");

        Assert.Equal("http://dev.test/changes/a?tab=work&dialog=admin&at=users%2Fu1", navigation.DialogAddress("admin", ("at", "users/u1")));
        Assert.Equal("http://dev.test/changes/a?tab=work", navigation.DialogAddress(null));
    }

    [Theory]
    [InlineData("http://dev.test/changes/a?tab=work", "")]
    [InlineData("http://dev.test/?dialog=login&code=a%20b#part", "code=a b|dialog=login")]
    [InlineData("?dialog=&to=x", "to=x")]
    public void WhatAnAddressSaysOfADialogIsRead(string address, string expected)
        => Assert.Equal(expected, string.Join('|', PortalDialog.Read(address).Select(pair => $"{pair.Key}={pair.Value}").Order()));

    [Fact]
    public void SwitchingTakesThePlaceOfTheDialogShown()
    {
        FakeNavigation navigation = new("http://dev.test/?dialog=login");

        navigation.SwitchDialog("forgot", ("step", "code"));

        Assert.Equal(("http://dev.test/?dialog=forgot&step=code", true), (navigation.Gone, navigation.Replaced));
    }

    private sealed class FakeNavigation : NavigationManager
    {
        public FakeNavigation(string address)
            => Initialize("http://dev.test/", address);

        public string? Gone { get; private set; }

        public bool Replaced { get; private set; }

        protected override void NavigateToCore(string uri, NavigationOptions options)
            => (Gone, Replaced) = (uri, options.ReplaceHistoryEntry);
    }
}
