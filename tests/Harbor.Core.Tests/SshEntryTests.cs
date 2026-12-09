using Harbor.Core.Model;

namespace Harbor.Core.Tests;

// SPEC FR-78, ADR-0059: the SSH entry kind.
public class SshEntryTests
{
    private static ConnectionEntry Ssh(string? host = "srv", int port = 22) =>
        ConnectionEntry.CreateNew("s", EntryKind.Ssh) with { Host = host, Port = port };

    [Fact]
    public void Default_ports_depend_on_the_kind()
    {
        Assert.Equal(22, ConnectionEntry.DefaultPortFor(EntryKind.Ssh));
        Assert.Equal(3389, ConnectionEntry.DefaultPortFor(EntryKind.RdpConnection));
        Assert.Equal(3389, ConnectionEntry.DefaultPortFor(EntryKind.Other));
    }

    [Fact]
    public void Address_hides_only_the_default_port_of_the_kind()
    {
        Assert.Equal("srv", Ssh().Address);
        Assert.Equal("srv:2222", Ssh(port: 2222).Address);
        Assert.Equal("srv:3389", Ssh(port: 3389).Address);
        Assert.Equal("srv:22", (ConnectionEntry.CreateNew("r") with { Host = "srv", Port = 22 }).Address);
        Assert.Null(Ssh(host: " ").Address);
    }

    [Fact]
    public void Ssh_is_connectable_but_not_launchable_with_remote_desktop()
    {
        Assert.False(Ssh().CanLaunch);
        Assert.True(Ssh().CanConnect);
        Assert.False(Ssh(host: null).CanConnect);
        var rdp = ConnectionEntry.CreateNew("r") with { Host = "h" };
        Assert.True(rdp.CanLaunch);
        Assert.True(rdp.CanConnect);
        var other = ConnectionEntry.CreateNew("o", EntryKind.Other) with { Host = "h" };
        Assert.False(other.CanLaunch);
        Assert.False(other.CanConnect);
    }

    [Fact]
    public void Ssh_user_name_is_trimmed_and_never_has_a_domain()
    {
        var account = ConnectionAccount.CreateNew("  deploy ", "CORP");
        var entry = Ssh() with { UserName = " root ", Domain = "CORP", Accounts = [account] };
        Assert.Equal("root", entry.SshUserNameFor(null));
        Assert.Equal("deploy", entry.SshUserNameFor(account));
        Assert.Null((Ssh() with { UserName = "  " }).SshUserNameFor(null));
        Assert.Null(Ssh().SshUserNameFor(null));
    }

    [Fact]
    public void Smart_groups_call_the_kind_ssh()
    {
        Assert.Equal("SSH", SmartGroups.KindValue(EntryKind.Ssh));
        var rule = new SmartGroupRule { Field = SmartGroupField.Kind, Operator = SmartGroupOperator.Is, Value = "ssh" };
        Assert.True(SmartGroups.Matches(rule, Ssh()));
        Assert.False(SmartGroups.Matches(rule, ConnectionEntry.CreateNew("r")));
    }
}
