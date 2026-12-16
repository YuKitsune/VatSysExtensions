using Microsoft.Extensions.Logging;
using Shouldly;

namespace VatSysExtensionHost.Tests;

public class ExtensionLogTests
{
    [Fact]
    public void GetEntries_FromZero_ReturnsAllTheEntries()
    {
        var log = new ExtensionLog();
        log.Add(LogLevel.Information, "Test", "First");
        log.Add(LogLevel.Warning, "Test", "Second");

        var (entries, nextIndex) = log.GetEntries(0);

        entries.Select(e => e.Message).ShouldBe(new[] { "First", "Second" });
        nextIndex.ShouldBe(2);
    }

    [Fact]
    public void GetEntries_FromTheNextIndex_ReturnsOnlyTheNewEntries()
    {
        var log = new ExtensionLog();
        log.Add(LogLevel.Information, "Test", "First");
        var (_, nextIndex) = log.GetEntries(0);
        log.Add(LogLevel.Information, "Test", "Second");

        var (entries, _) = log.GetEntries(nextIndex);

        entries.ShouldHaveSingleItem().Message.ShouldBe("Second");
    }

    [Fact]
    public void Add_MoreThanTheMaximum_RemovesTheOldestEntries()
    {
        var log = new ExtensionLog();
        for (var i = 0; i < ExtensionLog.MaxEntries + 10; i++)
            log.Add(LogLevel.Information, "Test", i.ToString());

        var (entries, nextIndex) = log.GetEntries(0);

        entries.Count.ShouldBe(ExtensionLog.MaxEntries);
        entries[0].Message.ShouldBe("10");
        nextIndex.ShouldBe(ExtensionLog.MaxEntries + 10);
    }

    [Fact]
    public void Clear_RemovesTheEntries_AndKeepsTheIndex()
    {
        var log = new ExtensionLog();
        log.Add(LogLevel.Information, "Test", "First");
        log.Add(LogLevel.Information, "Test", "Second");

        log.Clear();
        log.Add(LogLevel.Information, "Test", "Third");
        var (entries, nextIndex) = log.GetEntries(0);

        entries.ShouldHaveSingleItem().Message.ShouldBe("Third");
        nextIndex.ShouldBe(3);
    }
}
