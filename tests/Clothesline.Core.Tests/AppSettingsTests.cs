using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class AppSettingsTests
{
    [Fact]
    public void Exclusion_matches_with_exe_suffix_and_case_insensitively()
    {
        var settings = new AppSettings { ExcludedProcesses = new[] { "Notepad.EXE" } };

        Assert.True(settings.IsProcessExcluded("notepad", null));
        Assert.True(settings.IsProcessExcluded("Notepad", "notepad.exe"));
        Assert.True(settings.IsProcessExcluded(null, "NOTEPAD.EXE"));
        Assert.False(settings.IsProcessExcluded("notepad2", null));
        Assert.False(settings.IsProcessExcluded("sublime_text", "sublime_text.exe"));
    }

    [Fact]
    public void Entry_without_exe_suffix_matches_executable_with_suffix()
    {
        var settings = new AppSettings { ExcludedProcesses = new[] { "code" } };

        Assert.True(settings.IsProcessExcluded(null, "Code.EXE"));
        Assert.True(settings.IsProcessExcluded("code", null));
    }

    [Fact]
    public void Empty_list_never_excludes()
    {
        var settings = new AppSettings();

        Assert.False(settings.IsProcessExcluded("notepad", "notepad.exe"));
        Assert.False(settings.IsProcessExcluded(null, null));
    }

    [Fact]
    public void Blank_entries_are_ignored()
    {
        var settings = new AppSettings { ExcludedProcesses = new[] { "  ", "" } };

        Assert.False(settings.IsProcessExcluded("  ", null));
    }
}
