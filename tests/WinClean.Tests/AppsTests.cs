using Microsoft.Win32;
using WinClean.Core.Apps;

namespace WinClean.Tests;

public class AppsTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\uninst.exe\" /S", "C:\\Program Files\\App\\uninst.exe", "/S")]
    [InlineData("C:\\Program Files\\App\\uninst.exe --remove", "C:\\Program Files\\App\\uninst.exe", "--remove")]
    [InlineData("MsiExec.exe /I{12345678-1234-1234-1234-123456789012}", "MsiExec.exe", "/X{12345678-1234-1234-1234-123456789012}")]
    [InlineData("MsiExec.exe /X{12345678-1234-1234-1234-123456789012}", "MsiExec.exe", "/X{12345678-1234-1234-1234-123456789012}")]
    [InlineData("\"C:\\App\\Update.exe\"", "C:\\App\\Update.exe", "")]
    public void Uninstall_command_is_split_into_file_and_arguments(string raw, string file, string arguments)
    {
        var command = UninstallCommand.Parse(raw);

        Assert.NotNull(command);
        Assert.Equal(file, command.FileName);
        Assert.Equal(arguments, command.Arguments);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\"unterminated")]
    public void Bad_uninstall_command_gives_null(string? raw)
    {
        Assert.Null(UninstallCommand.Parse(raw));
    }

    [Fact]
    public void Install_date_is_read_as_yyyyMMdd()
    {
        Assert.Equal(new DateOnly(2026, 3, 14), InstalledProgramReader.ParseInstallDate("20260314"));
        Assert.Null(InstalledProgramReader.ParseInstallDate("14/03/2026"));
        Assert.Null(InstalledProgramReader.ParseInstallDate(null));
    }

    [Fact]
    public void Folder_matches_program_by_install_location()
    {
        var programs = new[]
        {
            Program("Big Game", location: @"D:\Games\BigGame"),
            Program("Editor", location: @"C:\Program Files\Editor"),
        };

        Assert.Equal("Big Game", ProgramMatcher.FindForFolder(@"D:\Games\BigGame", programs)?.Name);
        Assert.Equal("Big Game", ProgramMatcher.FindForFolder(@"D:\Games\BigGame\data\textures", programs)?.Name);
        Assert.Equal("Big Game", ProgramMatcher.FindForFolder(@"D:\Games", programs)?.Name);
    }

    [Fact]
    public void Folder_matches_program_by_name_when_location_is_missing()
    {
        var programs = new[]
        {
            Program("Notepad++ (64-bit x64)", publisher: "Notepad++ Team"),
            Program("Some Tool", publisher: "Contoso"),
        };

        Assert.Equal("Some Tool", ProgramMatcher.FindForFolder(@"C:\Program Files\SomeTool", programs)?.Name);
        Assert.Equal("Some Tool", ProgramMatcher.FindForFolder(@"C:\Program Files\Contoso", programs)?.Name);
        Assert.Equal("Notepad++ (64-bit x64)", ProgramMatcher.FindForFolder(@"C:\Program Files\Notepad++", programs)?.Name);
    }

    [Fact]
    public void Unknown_folder_matches_nothing()
    {
        var programs = new[] { Program("Editor", location: @"C:\Program Files\Editor") };

        Assert.Null(ProgramMatcher.FindForFolder(@"C:\Users\me\Videos", programs));
    }

    [Fact]
    public void Drive_root_as_install_location_is_ignored()
    {
        var programs = new[] { Program("Badly Registered", location: @"C:\") };

        Assert.Null(ProgramMatcher.FindForFolder(@"C:\Users\me\Videos", programs));
    }

    [Fact]
    public void Reader_lists_programs_and_skips_hidden_ones()
    {
        var keyPath = $@"Software\WinCleanTests\{Guid.NewGuid():N}\Uninstall";
        try
        {
            using (var root = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                using (var app = root.CreateSubKey("TestApp"))
                {
                    app.SetValue("DisplayName", "Test App");
                    app.SetValue("Publisher", "Contoso");
                    app.SetValue("DisplayVersion", "1.2.3");
                    app.SetValue("EstimatedSize", 2048, RegistryValueKind.DWord);
                    app.SetValue("InstallDate", "20260314");
                    app.SetValue("InstallLocation", "\"C:\\Program Files\\Test App\"");
                    app.SetValue("UninstallString", "\"C:\\Program Files\\Test App\\uninstall.exe\"");
                }

                using (var hidden = root.CreateSubKey("Hidden"))
                {
                    hidden.SetValue("DisplayName", "Hidden Component");
                    hidden.SetValue("SystemComponent", 1, RegistryValueKind.DWord);
                }

                using (var update = root.CreateSubKey("Update"))
                {
                    update.SetValue("DisplayName", "Update for Test App");
                    update.SetValue("ParentKeyName", "TestApp");
                }

                using (root.CreateSubKey("NoName"))
                {
                }
            }

            var reader = new InstalledProgramReader(
                [new UninstallSource(RegistryHive.CurrentUser, RegistryView.Registry64, keyPath, InstallScope.CurrentUser)]);

            var program = Assert.Single(reader.Read());
            Assert.Equal("Test App", program.Name);
            Assert.Equal("Contoso", program.Publisher);
            Assert.Equal("1.2.3", program.Version);
            Assert.Equal(2048L * 1024, program.SizeBytes);
            Assert.Equal(new DateOnly(2026, 3, 14), program.InstallDate);
            Assert.Equal(@"C:\Program Files\Test App", program.InstallLocation);
            Assert.True(program.CanUninstall);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\WinCleanTests", throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Default_reader_finds_programs_on_this_machine()
    {
        var programs = InstalledProgramReader.CreateDefault().Read();

        Assert.NotEmpty(programs);
        Assert.All(programs, p => Assert.False(string.IsNullOrWhiteSpace(p.Name)));
    }

    private static InstalledProgram Program(string name, string publisher = "", string? location = null) =>
        new(name, name, publisher, "1.0", null, null, location, "uninstall.exe", InstallScope.AllUsers);
}

public class WingetTests
{
    [Fact]
    public void Upgrade_table_is_read_by_column_position()
    {
        string[] output =
        [
            "   - ",
            "Name                         Id                       Version      Available    Source",
            "--------------------------------------------------------------------------------------",
            "Mozilla Firefox (x64 sv-SE)  Mozilla.Firefox.sv-SE    132.0.1      133.0        winget",
            "7-Zip 24.08 (x64)            7zip.7zip                24.08        24.09        winget",
            "Visual Studio Code           Microsoft.VisualStudioC… 1.95.2       1.96.0       winget",
            "3 upgrades available.",
        ];

        var upgrades = WinClean.Core.Apps.WingetClient.ParseUpgradeTable(output);

        Assert.Equal(3, upgrades.Count);
        Assert.Equal("Mozilla Firefox (x64 sv-SE)", upgrades[0].Name);
        Assert.Equal("Mozilla.Firefox.sv-SE", upgrades[0].Id);
        Assert.Equal("132.0.1", upgrades[0].Version);
        Assert.Equal("133.0", upgrades[0].Available);
        Assert.Equal("winget", upgrades[0].Source);
        Assert.True(upgrades[1].HasFullId);
        Assert.False(upgrades[2].HasFullId);
    }

    [Fact]
    public void Translated_headers_and_colour_codes_are_handled()
    {
        string[] output =
        [
            "\u001b[2K-\\|Namn               Id              Version  Tillgänglig Källa",
            "---------------------------------------------------------------------",
            "\u001b[0mNotepad++          Notepad++.Notep… 8.7     8.7.4       winget",
            "",
            "1 uppgraderingar tillgängliga.",
        ];

        var upgrades = WinClean.Core.Apps.WingetClient.ParseUpgradeTable(output);

        var upgrade = Assert.Single(upgrades);
        Assert.Equal("Notepad++", upgrade.Name);
        Assert.Equal("8.7.4", upgrade.Available);
    }

    [Fact]
    public void No_table_gives_no_upgrades()
    {
        Assert.Empty(WinClean.Core.Apps.WingetClient.ParseUpgradeTable(["No installed package found matching input criteria."]));
    }

    [Fact]
    public void Incomplete_id_cannot_be_updated()
    {
        var client = new WinClean.Core.Apps.WingetClient();

        // Thrown before winget starts, so nothing is ever run with a shortened id.
        Assert.Throws<ArgumentException>(() => { _ = client.UpgradeAsync("Microsoft.VisualStudioC…"); });
    }

    [Fact]
    public async Task Missing_winget_is_reported_as_not_found()
    {
        var result = await new WinClean.Core.Apps.WingetClient { FileName = "winget-that-does-not-exist-123" }.ListUpgradesAsync();

        Assert.False(result.Found);
    }
}
