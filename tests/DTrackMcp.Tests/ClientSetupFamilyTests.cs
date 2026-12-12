using System.Text.Json.Nodes;
using DTrackMcp.Manager.Core.Clients;
using DTrackMcp.Manager.Core.Services;
using DTrackMcp.Manager.Core.ViewModels;

namespace DTrackMcp.Tests;

/// <summary>Change unify-client-setup: Copilot CLI, OpenCode 1.x/2.x and WSL, tool cards with CLI | Desktop toggle.</summary>
public class ClientSetupFamilyTests
{
    private static ClientSetupService Setup(TempDir dir) => new(new ManagerEnvironment
    {
        LocalAppData = Path.Join(dir.Path, "Local"),
        AppData = Path.Join(dir.Path, "Roaming"),
        UserProfile = dir.Path,
        AppDirectory = Path.Join(dir.Path, "Local", "DTrackMcp", "current"),
    });

    [Fact]
    public void Copilot_cli_entry_is_written_and_detected()
    {
        using var dir = new TempDir();
        var s = Setup(dir);
        Assert.Equal(Path.Join(dir.Path, ".copilot", "mcp-config.json"), s.CopilotCliConfig);
        Assert.False(s.Detect(ClientKind.CopilotCli).IsConfigured);

        Directory.CreateDirectory(Path.GetDirectoryName(s.CopilotCliConfig)!);
        File.WriteAllText(s.CopilotCliConfig, """{ "mcpServers": { "other": { "type": "local", "command": "other.exe" } } }""");
        var r = s.WriteCopilotCli();

        var json = JsonNode.Parse(File.ReadAllText(s.CopilotCliConfig))!;
        var entry = json["mcpServers"]!["dependency-track"]!;
        Assert.Equal("local", entry["type"]!.GetValue<string>());
        Assert.Equal(s.ExePath, entry["command"]!.GetValue<string>());
        Assert.Equal("--stdio", entry["args"]![0]!.GetValue<string>());
        Assert.Equal("*", entry["tools"]![0]!.GetValue<string>());
        Assert.Equal("other.exe", json["mcpServers"]!["other"]!["command"]!.GetValue<string>());
        Assert.NotNull(r.BackupPath);
        Assert.True(s.Detect(ClientKind.CopilotCli).IsConfigured);
        Assert.DoesNotContain("http", File.ReadAllText(s.CopilotCliConfig), StringComparison.Ordinal);
    }

    [Fact]
    public void Copilot_cli_command_and_cli_detection()
    {
        using var dir = new TempDir();
        var s = Setup(dir);
        Assert.Equal($"copilot mcp add dependency-track -- \"{s.ExePath}\" --stdio", s.CopilotCliCommand);
        Assert.Null(ClientSetupService.FindCopilotCli(dir.Path));
        File.WriteAllText(Path.Join(dir.Path, "copilot.cmd"), "");
        Assert.Equal(Path.Join(dir.Path, "copilot.cmd"), ClientSetupService.FindCopilotCli(dir.Path));
    }

    [Fact]
    public void Opencode_new_file_gets_format_1x()
    {
        using var dir = new TempDir();
        var s = Setup(dir);
        Assert.Equal(OpenCodeFormat.V1, s.DetectOpenCodeFormat());
        s.WriteOpenCode();
        var json = JsoncEditor.Parse(File.ReadAllText(s.OpenCodeConfig))!;
        Assert.NotNull(json["mcp"]!["dependency-track"]);
        Assert.Null(json["mcp"]!["servers"]);
        var state = s.Detect(ClientKind.OpenCode);
        Assert.True(state.IsConfigured);
        Assert.Equal("format 1.x", state.Detail);
    }

    [Fact]
    public void Opencode_2x_file_gets_entry_under_servers_and_keeps_others()
    {
        using var dir = new TempDir();
        var s = Setup(dir);
        Directory.CreateDirectory(Path.GetDirectoryName(s.OpenCodeConfig)!);
        File.WriteAllText(s.OpenCodeConfig, """
            {
              // comment stays
              "mcp": {
                "servers": {
                  "other": { "type": "local", "command": ["other"] }
                }
              }
            }
            """);
        Assert.Equal(OpenCodeFormat.V2, s.DetectOpenCodeFormat());

        s.WriteOpenCode();
        var text = File.ReadAllText(s.OpenCodeConfig);
        Assert.Contains("// comment stays", text, StringComparison.Ordinal);
        var json = JsoncEditor.Parse(text)!;
        Assert.Equal(s.ExePath, json["mcp"]!["servers"]!["dependency-track"]!["command"]![0]!.GetValue<string>());
        Assert.NotNull(json["mcp"]!["servers"]!["other"]);
        Assert.Null(json["mcp"]!["dependency-track"]);
        var state = s.Detect(ClientKind.OpenCode);
        Assert.True(state.IsConfigured);
        Assert.Null(state.Warning);
        Assert.Equal("format 2.x", state.Detail);
    }

    [Fact]
    public void Wsl_path_conversion()
    {
        Assert.Equal("/mnt/c/Users/max.muster/AppData/Local/DTrackMcp/current/dtrack-mcp.exe",
            ClientSetupService.ToWslPath(@"C:\Users\max.muster\AppData\Local\DTrackMcp\current\dtrack-mcp.exe"));
        Assert.Equal("/mnt/d/tools/dtrack-mcp.exe", ClientSetupService.ToWslPath(@"D:\tools\dtrack-mcp.exe"));
        Assert.Equal("relative/dtrack-mcp.exe", ClientSetupService.ToWslPath(@"relative\dtrack-mcp.exe"));
    }

    [Fact]
    public void Wsl_entry_uses_mnt_path()
    {
        using var dir = new TempDir();
        var s = Setup(dir);
        var entry = s.OpenCodeWslEntry();
        Assert.Equal(s.OpenCodeWslExePath, entry["command"]![0]!.GetValue<string>());
        Assert.Equal("--stdio", entry["command"]![1]!.GetValue<string>());
        Assert.True(entry["enabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Page_has_three_tools_with_cli_first()
    {
        await using var m = new ManagerHarness();
        var vm = new ClientsViewModel(m.Ctx);
        Assert.Equal(
            [("Claude Code", "Claude Desktop"), ("Copilot CLI", "VS Code"), ("OpenCode", "OpenCode Desktop")],
            vm.Tools.Select(t => (t.Cli.Name, t.Desktop.Name)));
        Assert.All(vm.Tools, t => Assert.Same(t.Cli, t.Active));
        Assert.All(vm.Tools, t => Assert.Equal(("CLI", "Desktop"), (t.Cli.Badge, t.Desktop.Badge)));

        var claude = vm.Tools[0];
        claude.ShowDesktopCommand.Execute(null);
        Assert.True(claude.IsDesktop);
        Assert.Same(claude.Desktop, claude.Active);
        claude.ShowCliCommand.Execute(null);
        Assert.Same(claude.Cli, claude.Active);
    }

    [Fact]
    public async Task Page_prompt_is_folded_and_copy_works_folded()
    {
        await using var m = new ManagerHarness();
        var vm = new ClientsViewModel(m.Ctx);
        var copilot = vm.Tools[1].Cli;
        Assert.False(copilot.IsPromptOpen);
        Assert.Equal("Show prompt", copilot.PromptToggleText);

        copilot.CopyPromptCommand!.Execute(null);
        Assert.Equal(m.Ctx.Clients.Prompt(ClientKind.CopilotCli), m.Dialogs.Clipboard);

        copilot.TogglePromptCommand.Execute(null);
        Assert.True(copilot.IsPromptOpen);
        Assert.Equal("Hide prompt", copilot.PromptToggleText);
    }

    [Fact]
    public async Task Page_opencode_wsl_switch()
    {
        await using var m = new ManagerHarness();
        var vm = new ClientsViewModel(m.Ctx);
        var openCode = vm.Tools[2].Cli;
        Assert.True(openCode.HasPlatformSwitch);
        Assert.True(openCode.IsWindows);
        Assert.Contains(m.Ctx.Clients.ExePath.Replace("\\", "\\\\", StringComparison.Ordinal), openCode.Snippet, StringComparison.Ordinal);

        openCode.ShowWslCommand!.Execute(null);
        Assert.True(openCode.IsWsl);
        Assert.Contains(m.Ctx.Clients.OpenCodeWslExePath, openCode.Snippet, StringComparison.Ordinal);
        Assert.Equal(m.Ctx.Clients.Prompt(ClientKind.OpenCodeWsl), openCode.Prompt);
        Assert.Equal(["Copy JSON"], openCode.Actions.Select(a => a.Text));
        Assert.Equal("copy to set up", openCode.Status.Text);

        openCode.CopyPromptCommand!.Execute(null);
        Assert.Equal(m.Ctx.Clients.Prompt(ClientKind.OpenCodeWsl), m.Dialogs.Clipboard);

        openCode.ShowWindowsCommand!.Execute(null);
        Assert.Equal("not set up", openCode.Status.Text);
    }

    [Fact]
    public async Task Page_opencode_desktop_has_no_prompt_and_mirrors_status()
    {
        await using var m = new ManagerHarness();
        var vm = new ClientsViewModel(m.Ctx);
        var desktop = vm.Tools[2].Desktop;
        Assert.True(desktop.IsInfoOnly);
        Assert.False(desktop.HasPrompt);
        Assert.Null(desktop.Snippet);
        Assert.Equal(ClientsViewModel.OpenCodeDesktopText, desktop.Location);
        Assert.DoesNotContain(desktop, vm.Cards);
        Assert.Equal(("uses OpenCode config", "n"), (desktop.Status.Text, desktop.Status.Tone));

        m.Ctx.Clients.WriteOpenCode();
        vm.Refresh();
        Assert.Equal(("uses OpenCode config", "g"), (desktop.Status.Text, desktop.Status.Tone));
    }

    [Fact]
    public void Remove_copilot_cli_keeps_the_other_servers()
    {
        using var dir = new TempDir();
        var s = Setup(dir);
        Assert.Null(s.RemoveEntry(ClientKind.CopilotCli));
        s.WriteEntry(s.CopilotCliConfig, ["mcpServers", "other"], s.CopilotCliEntry());
        s.WriteCopilotCli();

        var r = s.RemoveEntry(ClientKind.CopilotCli);

        Assert.NotNull(r!.BackupPath);
        Assert.Contains("dependency-track", File.ReadAllText(r.BackupPath!), StringComparison.Ordinal);
        var servers = JsonNode.Parse(File.ReadAllText(s.CopilotCliConfig))!["mcpServers"]!.AsObject();
        Assert.Equal(["other"], servers.Select(p => p.Key));
        Assert.False(s.Detect(ClientKind.CopilotCli).IsConfigured);
        Assert.Null(s.RemoveEntry(ClientKind.CopilotCli));
    }

    [Fact]
    public void Remove_opencode_clears_both_levels_and_keeps_the_rest()
    {
        using var dir = new TempDir();
        var s = Setup(dir);
        Directory.CreateDirectory(Path.GetDirectoryName(s.OpenCodeConfig)!);
        File.WriteAllText(s.OpenCodeConfig, """
            {
              // comment stays
              "mcp": {
                "dependency-track": { "type": "local", "command": ["dtrack-mcp.exe", "--stdio"] },
                "servers": {
                  "other": { "type": "local", "command": ["other"] },
                  "dependency-track": { "type": "local", "command": ["dtrack-mcp.exe", "--stdio"] }
                }
              }
            }
            """);

        Assert.NotNull(s.RemoveEntry(ClientKind.OpenCode)!.BackupPath);

        var text = File.ReadAllText(s.OpenCodeConfig);
        Assert.Contains("// comment stays", text, StringComparison.Ordinal);
        var mcp = JsoncEditor.Parse(text)!["mcp"]!.AsObject();
        Assert.Equal(["servers"], mcp.Select(p => p.Key));
        Assert.Equal(["other"], mcp["servers"]!.AsObject().Select(p => p.Key));
        Assert.False(s.Detect(ClientKind.OpenCode).IsConfigured);
    }

    [Fact]
    public async Task Remove_on_the_page_asks_first()
    {
        await using var m = new ManagerHarness();
        m.Ctx.Clients.WriteOpenCode();
        var vm = new ClientsViewModel(m.Ctx);
        var openCode = vm.Tools[2].Cli;
        var remove = openCode.Actions.Single(a => a.Text == "Remove");

        m.Dialogs.ConfirmAnswer = false;
        remove.Command.Execute(null);
        Assert.Equal("set up · format 1.x", openCode.Status.Text);

        m.Dialogs.ConfirmAnswer = true;
        remove.Command.Execute(null);
        Assert.Equal("not set up", openCode.Status.Text);
        Assert.All(vm.Cards, c => Assert.Contains(c.Actions, a => a.Text == "Remove"));
    }

    [Fact]
    public async Task Page_shows_a_faulty_file_and_does_not_change_it()
    {
        await using var m = new ManagerHarness();
        var path = m.Ctx.Clients.ClaudeDesktopConfig;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ \"mcpServers\": ");
        var vm = new ClientsViewModel(m.Ctx);
        var desktop = vm.Tools[0].Desktop;
        Assert.Equal(("File faulty", "r"), (desktop.Status.Text, desktop.Status.Tone));
        Assert.Contains("not valid JSON", desktop.Warning);

        desktop.Actions.Single(a => a.Text == "Write to config").Command.Execute(null);
        Assert.StartsWith("error: The file was not changed.", m.Dialogs.Messages[^1], StringComparison.Ordinal);
        Assert.Equal("{ \"mcpServers\": ", File.ReadAllText(path));
    }

    [Fact]
    public async Task Page_writes_copilot_cli_also_without_the_cli()
    {
        await using var m = new ManagerHarness();
        var vm = new ClientsViewModel(m.Ctx);
        var copilot = vm.Tools[1].Cli;
        copilot.Actions.Single(a => a.Text == "Write to config").Command.Execute(null);
        Assert.Equal("set up", copilot.Status.Text);
        Assert.Equal(ClientSetupService.FindCopilotCli() is null ? ClientSetupService.CopilotCliMissing : null, copilot.Warning);
    }

    [Fact]
    public void Vscode_workspace_file_is_written()
    {
        using var dir = new TempDir();
        var s = Setup(dir);
        var r = s.WriteVsCode(Path.Join(dir.Path, "workspace"));
        Assert.Equal(Path.Join(dir.Path, "workspace", ".vscode", "mcp.json"), r.Path);
        Assert.Equal(s.ExePath, JsonNode.Parse(File.ReadAllText(r.Path))!["servers"]!["dependency-track"]!["command"]!.GetValue<string>());
        Assert.False(File.Exists(s.VsCodeUserConfig));
    }

    [Fact]
    public async Task Overview_lists_all_clients()
    {
        await using var m = new ManagerHarness();
        m.Ctx.Clients.WriteCopilotCli();
        m.Log("dtrack_find_affected", Core.Audit.AuditOutcome.Ok, "OK", client: "opencode");
        var vm = new OverviewViewModel(m.Ctx);
        Assert.Equal(["Claude Code", "Claude Desktop", "GitHub Copilot CLI", "VS Code / Copilot", "OpenCode"], vm.Clients.Select(c => c.Name));
        Assert.Equal("set up", vm.Clients.Single(c => c.Kind == ClientKind.CopilotCli).Status.Text);
        Assert.Equal("set up", vm.Clients.Single(c => c.Kind == ClientKind.OpenCode).Status.Text);
        Assert.Equal("not set up", vm.Clients.Single(c => c.Kind == ClientKind.VsCode).Status.Text);
    }
}
