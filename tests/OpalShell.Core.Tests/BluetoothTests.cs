using Xunit;

namespace OpalShell.Core.Tests;

public class BluetoothTests
{
    static BluetoothEntry Device(string address, string name = "", bool paired = false, bool connected = false, bool low = false, BluetoothKind kind = BluetoothKind.Other) =>
        new((low ? "le-" : "classic-") + address, address, name, kind, low, paired, connected);

    [Theory]
    [InlineData(1, 3, BluetoothKind.Computer)]
    [InlineData(2, 3, BluetoothKind.Phone)]
    [InlineData(4, 1, BluetoothKind.Headphones)]
    [InlineData(4, 6, BluetoothKind.Headphones)]
    [InlineData(4, 5, BluetoothKind.Speaker)]
    [InlineData(5, 0x10, BluetoothKind.Keyboard)]
    [InlineData(5, 0x20, BluetoothKind.Mouse)]
    [InlineData(5, 0x30, BluetoothKind.Keyboard)] // with a touchpad
    [InlineData(5, 0x02, BluetoothKind.Controller)]
    [InlineData(6, 0, BluetoothKind.Other)]
    [InlineData(-1, -1, BluetoothKind.Other)]
    public void The_class_tells_the_kind(int major, int minor, BluetoothKind kind) => Assert.Equal(kind, new BluetoothClues(major, minor).Kind);

    [Theory]
    [InlineData(15, 1, BluetoothKind.Keyboard)]
    [InlineData(15, 2, BluetoothKind.Mouse)]
    [InlineData(15, 4, BluetoothKind.Controller)]
    [InlineData(37, 1, BluetoothKind.Headphones)]
    [InlineData(3, 0, BluetoothKind.Other)]
    public void Without_a_class_the_appearance_does(int look, int part, BluetoothKind kind) => Assert.Equal(kind, new BluetoothClues(Look: look, LookPart: part).Kind);

    [Fact]
    public void A_device_found_both_ways_is_listed_once()
    {
        var one = Assert.Single(BluetoothEntry.Join([Device("AA", "Buds", low: true, kind: BluetoothKind.Headphones), Device("aa")]));
        Assert.Equal(("classic-aa", "Buds", BluetoothKind.Headphones), (one.Id, one.Name, one.Kind));
    }

    [Fact]
    public void A_paired_device_is_not_nearby_as_well()
    {
        var one = Assert.Single(BluetoothEntry.Join([Device("aa", "Keys"), Device("aa", "Keys", paired: true, connected: true, low: true)]));
        Assert.Equal((true, true, "le-aa"), (one.Paired, one.Connected, one.Id));
    }

    [Fact]
    public void Connected_devices_come_first_and_those_nearby_keep_their_order() =>
        Assert.Equal(["Mouse", "Buds", "Phone", "Zoo", "Ant"], BluetoothEntry.Join([Device("1", "Zoo"), Device("2", "Phone", paired: true), Device("3", "Ant"), Device("4", "Buds", paired: true), Device("5", "Mouse", paired: true, connected: true)]).Select(e => e.Name));

    [Fact]
    public void Devices_without_an_address_are_not_mixed_up() => Assert.Equal(2, BluetoothEntry.Join([Device("") with { Id = "a" }, Device("") with { Id = "b" }]).Count);
}
