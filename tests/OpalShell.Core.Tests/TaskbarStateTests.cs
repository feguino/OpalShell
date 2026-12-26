using OpalShell.Core;

public class TaskbarStateTests
{
    [Theory]
    [InlineData(0u, 1234)]
    [InlineData(1u, 9)]
    public void Comes_back_from_its_file_unchanged(uint flags, int owner) =>
        Assert.Equal(new TaskbarState(flags, owner), TaskbarState.Parse(new TaskbarState(flags, owner) + "\r\n"));

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("1 2 3")]
    [InlineData("-1 5")]
    [InlineData("\0\0\0\0")]
    public void A_damaged_file_means_a_taskbar_that_is_always_shown(string text) =>
        Assert.Equal(0u, TaskbarState.Parse(text).Flags & TaskbarState.AutoHide);
}
