// ██╗    ██╗██╗███╗   ██╗██████╗  ██████╗ ████████╗███████╗
// ██║    ██║██║████╗  ██║██╔══██╗██╔═══██╗╚══██╔══╝██╔════╝
// ██║ █╗ ██║██║██╔██╗ ██║██║  ██║██║   ██║   ██║   ███████╗
// ██║███╗██║██║██║╚██╗██║██║  ██║██║   ██║   ██║   ╚════██║
// ╚███╔███╔╝██║██║ ╚████║██████╔╝╚██████╔╝   ██║   ███████║
//  ╚══╝╚══╝ ╚═╝╚═╝  ╚═══╝╚═════╝  ╚═════╝    ╚═╝   ╚══════╝
// Setup.cs - single-file C# port of Setup.ps1
// Run with:  dotnet run Setup.cs -- --all              (everything, elevated)
//            dotnet run Setup.cs -- --symlinks --choco (selected steps)
//            dotnet run Setup.cs -- --all --dry-run    (preview, no elevation needed)
// Steps: --winget --choco --ps-modules --dotnet-tools --cleanup --env --symlinks --bat --startup --powertoys --neovim-nightly
// Neovim: --neovim-nightly [version]  (e.g. 0.13 / 0.14; omit for latest nightly)
// - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -

#:property TargetFramework=net11.0-windows
#:property TreatWarningsAsErrors=true

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

bool HasFlag(string name) => args.Any(a =>
    a.Equals(name, StringComparison.OrdinalIgnoreCase)
    || a.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));

string? GetFlagValue(string name)
{
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                return args[i + 1];
            return null;
        }

        string prefix = name + "=";
        if (args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return args[i][prefix.Length..];
    }

    return null;
}

bool dryRun = HasFlag("--dry-run");
bool all = HasFlag("--all");
bool doWinget = all || HasFlag("--winget");
bool doChoco = all || HasFlag("--choco");
bool doPsModules = all || HasFlag("--ps-modules");
bool doDotnetTools = all || HasFlag("--dotnet-tools");
bool doCleanup = all || HasFlag("--cleanup");
bool doEnv = all || HasFlag("--env");
bool doSymlinks = all || HasFlag("--symlinks");
bool doBat = all || HasFlag("--bat");
bool doStartup = all || HasFlag("--startup");
bool doPowerToys = all || HasFlag("--powertoys");
bool doNeovimNightly = all || HasFlag("--neovim-nightly");
string? neovimVersion = GetFlagValue("--neovim-nightly");

bool anySelected = doWinget || doChoco || doPsModules || doDotnetTools
    || doCleanup || doEnv || doSymlinks || doBat || doStartup || doPowerToys || doNeovimNightly;

if (!anySelected)
{
    Console.WriteLine("No setup steps selected — nothing to do.");
    Console.WriteLine("Pass --all, or one or more of:");
    Console.WriteLine("  --winget --choco --ps-modules --dotnet-tools --cleanup --env --symlinks --bat --startup --powertoys --neovim-nightly");
    Console.WriteLine("Optional: --dry-run (preview only, no elevation required)");
    Console.WriteLine("Optional: --neovim-nightly [version] (e.g. 0.13 or 0.14; omit version for latest nightly)");
    return 0;
}

string scriptRoot = GetScriptRoot();
string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

// Linked Files (Destination => Source). Sources are relative to this script.
(string Destination, string Source)[] symlinks =
[
    (GetPowerShellProfile(),                                                                                       @".\Profile.ps1"),
    (home / "AutoHotKey",                                                                                          @".\AutoHotKey"),
    (home / @"AppData\Local\nvim",                                                                                 @".\nvim"),
    (home / @"AppData\Local\k9s",                                                                                  @".\k9s"),
    (home / @"AppData\Local\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json",            @".\windowsterminal\settings.json"),
    (home / @"AppData\Local\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\InactivePane.hlsl",        @".\windowsterminal\InactivePane.hlsl"),
    (home / ".gitconfig",                                                                                          @".\.gitconfig"),
    (home / @"AppData\Local\lazygit",                                                                              @".\lazygit"),
    (home / @"AppData\Roaming\neovide",                                                                            @".\neovide"),
    (programFiles / @"WezTerm\wezterm_modules",                                                                    @".\wezterm"),
    (home / ".ideavimrc",                                                                                          @".\.ideavimrc"),
    (home / @"AppData\Roaming\yazi\config",                                                                        @".\yazi"),
    (home / @".cursor\hooks.json",                                                                                 @".\cursor\hooks.json"),
    (home / @".cursor\hooks",                                                                                      @".\cursor\hooks"),
    (home / @".cursor\skills",                                                                                     @".\cursor\skills"),
    (home / @".cursor\user-rules",                                                                                 @".\cursor\user-rules"),
    (home / @"AppData\Roaming\Cursor\User\keybindings.json",                                                       @".\cursor\keybindings.json"),
];

// Winget dependencies (string = install+upgrade; InstallOnly = bootstrap install only)
WingetDep[] wingetDeps =
[
    "7zip.7zip",
    "agilebits.1password.cli",
    "appest.ticktick",
    "autohotkey.autohotkey",
    InstallOnly("chocolatey.chocolatey"),
    "eza-community.eza",
    "ezwinports.make",
    "git.git",
    "github.cli",
    "kitware.cmake",
    "mbuilov.sed",
    "microsoft.dotnet.sdk.10",
    "microsoft.dotnet.sdk.11",
    // "microsoft.dotnet.sdk.preview",
    "microsoft.powershell",
    "microsoft.powertoys",
    "openjs.nodejs.lts",
    "sst.opencode",
    "task.task",
    "jandedobbeleer.ohmyposh",
];

// Chocolatey dependencies
string[] chocoDeps =
[
    "bat",
    "chocolatey",
    "fd",
    "fzf",
    "gawk",
    "haskell-language-server",
    "jq",
    "yq",
    "lazygit",
    "mingw",
    "nerd-fonts-jetbrainsmono",
    "neovim",
    "nircmd",
    "ripgrep",
    "sqlite",
    "wezterm",
    "windirstat",
    "zig",
    "zoxide",
    "yt-dlp",
    "imagemagick",
    "bettertrumpet",
];

// PowerShell Gallery modules (installed via pwsh - no BCL/NuGet equivalent exists)
string[] psModules =
[
    "posh-git",
    "CompletionPredictor",
    "PSScriptAnalyzer",
    "ps-arch-wsl",
    "ps-color-scripts",
];

// dotnet global tools (PackageId, Prerelease)
DotnetTool[] dotnetTools =
[
    "centralisedpackageconverter",
    "config2json",
    "csharpier",
    "csharprepl",
    "dependensee",
    "dotnet-affected",
    "dotnet-config2json",
    "dotnet-ef",
    "dotnet-serve",
    "dotnet-subset",
    "dotnet-suggest",
    "easydotnet",
    "fantomas",
    "fornax",
    "fsautocomplete",
    "midirec",
    "netcoreforce.modelgenerator",
    Prerelease("roslyn-language-server"),
    "scrap",
    "uno.check",
    "upgrade-assistant",
    "wix",
];

// AutoHotkey scripts launched at logon. VimMode2 is an alternate draft and is omitted.
string[] ahkStartupScripts =
[
    "Ignacio.ahk",
];

// Set working directory
Directory.SetCurrentDirectory(scriptRoot);

if (dryRun)
    Console.WriteLine(">> DRY RUN - no changes will be made\n");

if (!dryRun && !IsAdministrator())
{
    Console.Error.WriteLine("This script must be run from an elevated (Administrator) terminal.");
    return 1;
}

if (doWinget)
{
    Console.WriteLine("Installing/upgrading winget dependencies...");
    string installedWinget = dryRun ? "" : RunCapture("winget", "list --accept-source-agreements");
    string outdatedWinget = dryRun ? "" : RunCapture("winget", "upgrade --accept-source-agreements");
    string userWinget = dryRun ? "" : RunCapture("winget", "list --scope user --accept-source-agreements");
    foreach (var entry in wingetDeps)
    {
        switch (entry)
        {
            case InstallOnly(var dep):
                if (dryRun)
                {
                    Console.WriteLine($"  [winget] would install {dep}");
                    break;
                }

                if (!installedWinget.Contains(dep, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"  [winget] installing {dep}...");
                    RunStream("winget", $"install --id {dep}");
                }
                break;

            case string dep:
                if (dryRun)
                {
                    Console.WriteLine($"  [winget] would install/upgrade {dep}");
                    break;
                }

                if (!installedWinget.Contains(dep, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"  [winget] installing {dep}...");
                    RunStream("winget", $"install --id {dep}");
                }
                else if (outdatedWinget.Contains(dep, StringComparison.OrdinalIgnoreCase))
                {
                    bool isUserScoped = userWinget.Contains(dep, StringComparison.OrdinalIgnoreCase);
                    int RunWinget(string arguments)
                    {
                        if (!isUserScoped)
                            return RunStream("winget", arguments);

                        int rc = RunStreamDeElevated("winget", arguments);
                        if (rc == -1)
                            Console.Error.WriteLine($"  ! Could not de-elevate; run in a non-admin terminal: winget {arguments}");
                        return rc;
                    }

                    Console.WriteLine(isUserScoped
                        ? $"  [winget] upgrading user-scoped package {dep} (de-elevated)..."
                        : $"  [winget] upgrading {dep}...");

                    int exitCode = RunWinget($"upgrade --id {dep}");

                    // Official winget HRESULTs (AppInstallerErrors.h):
                    // 0x8A15008E = install technology mismatch (must uninstall then install)
                    // 0x8A150014 = no installed package matched --id despite appearing in `winget upgrade`
                    const int WingetUpgradeNotSupported = unchecked((int)0x8A15008E);
                    const int WingetNoApplicationsFound = unchecked((int)0x8A150014);

                    if (exitCode == WingetUpgradeNotSupported)
                    {
                        Console.WriteLine($"  [winget] install technology changed for {dep}, reinstalling...");
                        RunWinget($"uninstall --id {dep} --all-versions");
                        RunWinget($"install --id {dep}");
                    }
                    else if (exitCode == WingetNoApplicationsFound)
                    {
                        Console.WriteLine($"  [winget] upgrade could not match installed {dep}, falling back to install...");
                        RunWinget($"install --id {dep}");
                    }
                }
                break;

        }
    }

    // Path refresh so freshly-installed tools (choco, bat, ...) are resolvable
    RefreshPath();
}

if (doChoco)
{
    Console.WriteLine("Installing/upgrading chocolatey dependencies...");
    if (!doWinget)
        RefreshPath();
    var installedChoco = (dryRun ? "" : RunCapture("choco", "list --local --limit-output --id-only"))
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    var outdatedChoco = (dryRun ? "" : RunCapture("choco", "outdated --limit-output"))
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(line => line.Split('|'))
        .Where(parts => parts.Length >= 1 && (parts.Length < 4 || !parts[3].Equals("true", StringComparison.OrdinalIgnoreCase)))
        .Select(parts => parts[0])
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    foreach (var dep in chocoDeps)
    {
        if (dryRun)
        {
            Console.WriteLine($"  [choco] would install/upgrade {dep}");
            continue;
        }

        if (!installedChoco.Contains(dep))
            RunStream("choco", $"install {dep} -y");
        else if (outdatedChoco.Contains(dep))
            RunStream("choco", $"upgrade {dep} -y");
    }
}

if (doPsModules)
{
    Console.WriteLine("Installing PowerShell modules...");
    foreach (var module in psModules)
    {
        if (dryRun)
        {
            Console.WriteLine($"  [pwsh] would ensure module {module}");
            continue;
        }
        RunStream("pwsh", $"-NoProfile -Command \"if (-not (Get-Module -ListAvailable -Name {module})) {{ Install-Module -Name {module} -Force -AcceptLicense -Scope CurrentUser }}\"");
    }
}

if (doDotnetTools)
{
    Console.WriteLine("Installing dotnet tools...");
    foreach (var dotnetTool in dotnetTools)
    {
        var (tool, prerelease) = dotnetTool switch
        {
            string packageId => (packageId, false),
            Prerelease(var p) => (p, true),
            null => throw new UnreachableException(),
        };
        string prereleaseArg = prerelease ? " --prerelease" : "";
        if (dryRun)
            Console.WriteLine($"  [dotnet] would install tool {tool}{prereleaseArg}");
        else
            RunStream("dotnet", $"tool install {tool} -g{prereleaseArg}");
    }
}

if (doCleanup)
{
    // Delete OOTB Nvim shortcuts (including QT)
    string nvimShortcuts = home / @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Neovim";
    if (Directory.Exists(nvimShortcuts))
    {
        if (dryRun)
            Console.WriteLine($"  would remove {nvimShortcuts}");
        else
            DeletePath(nvimShortcuts);
    }
    else if (dryRun)
    {
        Console.WriteLine($"  [cleanup] would remove {nvimShortcuts} (if present)");
    }
}

if (doEnv)
{
    string weztermConfig = scriptRoot / @"wezterm\wezterm.lua";
    string cliDir = scriptRoot / "CLI";
    if (dryRun)
    {
        Console.WriteLine($"  would set user env WEZTERM_CONFIG_FILE={weztermConfig}");
        Console.WriteLine($"  would add to user PATH: {cliDir}");
    }
    else
    {
        Environment.SetEnvironmentVariable("WEZTERM_CONFIG_FILE", weztermConfig, EnvironmentVariableTarget.User);
        AddToUserPath(cliDir);
    }
}

if (doSymlinks)
{
    Console.WriteLine("Creating Symbolic Links...");
    foreach (var (destination, source) in symlinks)
    {
        string target = Path.GetFullPath(source, scriptRoot);
        Console.WriteLine($"  {destination}  ->  {target}");
        if (!dryRun)
            CreateSymlink(destination, target);
    }
}

if (doBat)
{
    if (dryRun)
    {
        Console.WriteLine("  would run: bat cache --clear && bat cache --build");
    }
    else
    {
        RunStream("bat", "cache --clear");
        RunStream("bat", "cache --build");
    }
}

if (doStartup)
{
    Console.WriteLine("Creating AutoHotkey startup shortcuts...");
    CreateStartupShortcuts();
}

if (doPowerToys)
{
    Console.WriteLine("Configuring PowerToys Keyboard Manager...");
    ConfigureKeyboardManager();
}

if (doNeovimNightly)
    await UpdateNeovimNightlyAsync(dryRun, neovimVersion);

Console.WriteLine(dryRun ? "\nDry run complete." : "\nSetup complete.");
return 0;

// - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -
// Helpers
// - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -

// Resolves the directory of this source file at compile time.
static string GetScriptRoot([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

static bool IsAdministrator()
{
    using var identity = WindowsIdentity.GetCurrent();
    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
}

// Equivalent of $PROFILE.CurrentUserAllHosts; asks pwsh so OneDrive-redirected Documents resolve correctly.
static string GetPowerShellProfile()
{
    string fromPwsh = RunCapture("pwsh", "-NoProfile -Command \"$PROFILE.CurrentUserAllHosts\"").Trim();
    if (!string.IsNullOrWhiteSpace(fromPwsh))
        return fromPwsh;

    string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    return documents / "PowerShell" / "profile.ps1";
}

static void RefreshPath()
{
    string machine = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
    string user = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
    Environment.SetEnvironmentVariable("Path", $"{machine};{user}");
}

// Permanently adds a directory to the current user's PATH (idempotent).
static void AddToUserPath(string directory)
{
    string resolved = Path.GetFullPath(directory).TrimEnd('\\', '/');
    string userPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
    var entries = userPath
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToList();

    if (entries.Any(e => string.Equals(e.TrimEnd('\\', '/'), resolved, StringComparison.OrdinalIgnoreCase)))
    {
        Console.WriteLine($"  Path already present in user PATH: {resolved}");
        return;
    }

    entries.Add(resolved);
    Environment.SetEnvironmentVariable("Path", string.Join(';', entries), EnvironmentVariableTarget.User);

    string processPath = Environment.GetEnvironmentVariable("Path") ?? "";
    if (!processPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(e => string.Equals(e.TrimEnd('\\', '/'), resolved, StringComparison.OrdinalIgnoreCase)))
    {
        Environment.SetEnvironmentVariable("Path", $"{processPath};{resolved}");
    }

    Console.WriteLine($"  Added to user PATH: {resolved}");
}

// Creates symlinks via pwsh so Controlled Folder Access (common on managed laptops)
// sees PowerShell rather than the ephemeral Setup.exe under %TEMP%\dotnet\runfile.
static void CreateSymlink(string destination, string target)
{
    string? parent = Path.GetDirectoryName(destination);
    string script =
        """
        $ErrorActionPreference = 'Stop'
        $dest = '{0}'
        $target = '{1}'
        $parent = '{2}'
        if ($parent) {
            New-Item -ItemType Directory -Force -Path $parent | Out-Null
        }
        if (Test-Path -LiteralPath $dest) {
            $item = Get-Item -LiteralPath $dest -Force
            $isReparse = ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0
            if ($item.PSIsContainer -and -not $isReparse) {
                Remove-Item -LiteralPath $dest -Force -Recurse
            } else {
                Remove-Item -LiteralPath $dest -Force
            }
        }
        New-Item -ItemType SymbolicLink -Path $dest -Target $target | Out-Null
        """
        .Replace("{0}", EscapeForPwshSingleQuoted(destination))
        .Replace("{1}", EscapeForPwshSingleQuoted(target))
        .Replace("{2}", EscapeForPwshSingleQuoted(parent ?? ""));

    string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
    var (exitCode, stderr) = RunCaptureExit("pwsh", $"-NoProfile -EncodedCommand {encoded}");
    if (exitCode != 0)
    {
        string detail = string.IsNullOrWhiteSpace(stderr) ? $"exit code {exitCode}" : stderr.Trim();
        Console.Error.WriteLine($"  ! Failed to link {destination} -> {target}: {detail}");
    }
}

static string EscapeForPwshSingleQuoted(string value) => value.Replace("'", "''");

// Best-effort removal of a file, directory, or reparse point (mirrors Remove-Item -SilentlyContinue).
static void DeletePath(string path)
{
    try
    {
        if (Directory.Exists(path))
        {
            bool isReparse = (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            Directory.Delete(path, recursive: !isReparse);
        }
        else if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
    catch
    {
        // ignore - matches -ErrorAction SilentlyContinue
    }
}

void CreateStartupShortcuts()
{
    string ahkDir = home / "AutoHotKey";
    string startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    string? ahkExe = FindAutoHotkeyExe();

    if (ahkExe is null)
    {
        Console.Error.WriteLine("  ! AutoHotkey v2 not found — install via winget (autohotkey.autohotkey) first");
        return;
    }

    foreach (string scriptName in ahkStartupScripts)
    {
        string scriptPath = ahkDir / scriptName;
        string linkFile = startupDir / Path.ChangeExtension(scriptName, ".lnk");

        if (!dryRun && !File.Exists(scriptPath))
        {
            Console.Error.WriteLine($"  ! Missing script, skipped: {scriptPath}");
            continue;
        }

        if (dryRun)
        {
            Console.WriteLine($"  would create {linkFile}");
            Console.WriteLine($"    -> {ahkExe} \"{scriptPath}\"");
            continue;
        }

        string script =
            """
            $ErrorActionPreference = 'Stop'
            $shell = New-Object -ComObject WScript.Shell
            $shortcut = $shell.CreateShortcut('{0}')
            $shortcut.TargetPath = '{1}'
            $shortcut.Arguments = '{2}'
            $shortcut.WorkingDirectory = '{3}'
            $shortcut.Save()
            """
            .Replace("{0}", EscapeForPwshSingleQuoted(linkFile))
            .Replace("{1}", EscapeForPwshSingleQuoted(ahkExe))
            .Replace("{2}", EscapeForPwshSingleQuoted($"\"{scriptPath}\""))
            .Replace("{3}", EscapeForPwshSingleQuoted(ahkDir));

        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var (exitCode, stderr) = RunCaptureExit("pwsh", $"-NoProfile -EncodedCommand {encoded}");
        if (exitCode == 0)
        {
            Console.WriteLine($"  {linkFile}");
            Console.WriteLine($"    -> {ahkExe} \"{scriptPath}\"");
        }
        else
        {
            string detail = string.IsNullOrWhiteSpace(stderr) ? $"exit code {exitCode}" : stderr.Trim();
            Console.Error.WriteLine($"  ! Failed to create startup shortcut for {scriptName}: {detail}");
        }
    }
}

// Prefer the v2 unicode build; winget may install per-user or machine-wide.
static string? FindAutoHotkeyExe()
{
    string[] candidates =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) / @"Programs\AutoHotkey\v2\AutoHotkey64.exe",
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) / @"AutoHotkey\v2\AutoHotkey64.exe",
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) / @"AutoHotkey\v2\AutoHotkey64.exe",
    ];

    foreach (string candidate in candidates)
    {
        if (File.Exists(candidate))
            return candidate;
    }

    return null;
}

// Applies powertoys\keyboard-manager.json through the PowerToys DSC CLI.
// `set` replaces the whole profile, so it only runs when no remappings exist yet;
// if the current remappings differ from the file, report an error and change nothing.
void ConfigureKeyboardManager()
{
    const string resourceArgs = "--resource profile --module KeyboardManager";
    string profilePath = scriptRoot / @"powertoys\keyboard-manager.json";
    string? dscExe = FindPowerToysDscExe();

    if (dscExe is null)
    {
        if (dryRun)
            Console.WriteLine($"  [powertoys] not installed yet; would apply {profilePath}");
        else
            Console.Error.WriteLine("  ! PowerToys.DSC.exe not found - install via winget (microsoft.powertoys) first");
        return;
    }

    JsonNode? desired;
    JsonNode? current;
    try
    {
        desired = JsonNode.Parse(File.ReadAllText(profilePath))?["profile"];
        current = JsonNode.Parse(RunCapture(dscExe, $"export {resourceArgs}"))?["profile"];
    }
    catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException)
    {
        Console.Error.WriteLine($"  ! Failed to read Keyboard Manager profile: {ex.Message}");
        return;
    }

    if (desired is null || current is null)
    {
        Console.Error.WriteLine($"  ! Missing 'profile' in {(desired is null ? profilePath : "PowerToys export output")}");
        return;
    }

    if (SameEntries(desired["keys"], current["keys"]) && SameEntries(desired["shortcuts"], current["shortcuts"]))
    {
        Console.WriteLine("  [powertoys] Keyboard Manager already matches, nothing to do");
        return;
    }

    bool hasRemappings = current["keys"] is JsonArray { Count: > 0 } || current["shortcuts"] is JsonArray { Count: > 0 };
    if (hasRemappings)
    {
        Console.Error.WriteLine($"  ! Keyboard Manager remappings differ from {profilePath}; nothing was changed.");
        Console.Error.WriteLine($"    current: {current.ToJsonString()}");
        Console.Error.WriteLine($"    file:    {desired.ToJsonString()}");
        Console.Error.WriteLine("    To keep the current remappings, run in pwsh:");
        Console.Error.WriteLine($"      & '{dscExe}' export {resourceArgs} | Set-Content '{profilePath}'");
        Console.Error.WriteLine("    To overwrite them with the file, run in pwsh:");
        Console.Error.WriteLine($"      & '{dscExe}' set {resourceArgs} --input (Get-Content -Raw '{profilePath}')");
        return;
    }

    if (dryRun)
    {
        Console.WriteLine($"  [powertoys] would apply {profilePath}");
        return;
    }

    string input = new JsonObject { ["profile"] = desired.DeepClone() }.ToJsonString();
    try
    {
        // Argument list (not a string) so the JSON quotes are escaped correctly.
        using var process = Process.Start(new ProcessStartInfo(dscExe,
            ["set", "--resource", "profile", "--module", "KeyboardManager", "--input", input]));
        process!.WaitForExit();
        if (process.ExitCode == 0)
            Console.WriteLine($"  [powertoys] applied {profilePath}");
        else
            Console.Error.WriteLine($"  ! Failed to apply Keyboard Manager profile: exit code {process.ExitCode}");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"  ! Failed to apply Keyboard Manager profile: {ex.Message}");
    }
}

// Compares two JSON arrays ignoring element order; a missing array equals an empty one.
static bool SameEntries(JsonNode? left, JsonNode? right)
{
    var a = left as JsonArray ?? [];
    var remaining = (right as JsonArray ?? []).ToList();
    if (a.Count != remaining.Count)
        return false;

    foreach (var item in a)
    {
        int index = remaining.FindIndex(other => JsonNode.DeepEquals(item, other));
        if (index < 0)
            return false;
        remaining.RemoveAt(index);
    }

    return true;
}

// PowerToys can be installed machine-wide or per-user.
static string? FindPowerToysDscExe()
{
    string[] candidates =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) / @"PowerToys\PowerToys.DSC.exe",
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) / @"PowerToys\PowerToys.DSC.exe",
    ];

    return candidates.FirstOrDefault(File.Exists);
}

// Downloads Neovim next to stable (C:\tools\neovim), for use via `vin`.
// With no version: latest nightly. With e.g. "0.13" / "0.14": latest build in that series
// (nightly when it is still on that line, otherwise the newest matching release tag).
static async Task UpdateNeovimNightlyAsync(bool dryRun, string? version)
{
    string dest = @"C:\tools\neovim-nightly";
    string nvimExe = dest / @"nvim-win64\bin\nvim.exe";
    const string assetName = "nvim-win64.zip";

    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("WinDots-Setup");
    http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

    string uri;
    string label;
    try
    {
        (uri, label) = await ResolveNeovimDownloadAsync(http, version, assetName);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"  ! Failed to resolve Neovim download: {ex.Message}");
        return;
    }

    if (dryRun)
    {
        Console.WriteLine($"  [neovim-nightly] would download {label}");
        Console.WriteLine($"  [neovim-nightly] would download {uri}");
        Console.WriteLine($"  [neovim-nightly] would extract to {dest}");
        return;
    }

    Console.WriteLine($"Updating Neovim ({label})...");
    string zip = Path.GetTempPath() / "nvim-nightly.zip";
    try
    {
        await using (var fs = File.Create(zip))
        {
            await using var stream = await http.GetStreamAsync(uri);
            await stream.CopyToAsync(fs);
        }

        if (Directory.Exists(dest))
            Directory.Delete(dest, recursive: true);

        Directory.CreateDirectory(dest);
        ZipFile.ExtractToDirectory(zip, dest);

        if (File.Exists(nvimExe))
            RunStream(nvimExe, "--version");
        else
            Console.Error.WriteLine($"  ! Expected binary missing: {nvimExe}");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"  ! Failed to update Neovim: {ex.Message}");
    }
    finally
    {
        try { File.Delete(zip); } catch { /* ignore */ }
    }
}

static async Task<(string Uri, string Label)> ResolveNeovimDownloadAsync(
    HttpClient http, string? version, string assetName)
{
    const string nightlyUri = "https://github.com/neovim/neovim/releases/download/nightly/nvim-win64.zip";

    if (string.IsNullOrWhiteSpace(version))
        return (nightlyUri, "nightly");

    string requested = version.Trim().TrimStart('v', 'V');
    using var response = await http.GetAsync(
        "https://api.github.com/repos/neovim/neovim/releases?per_page=100");
    response.EnsureSuccessStatusCode();

    await using var stream = await response.Content.ReadAsStreamAsync();
    using var doc = await JsonDocument.ParseAsync(stream);

    string? nightlyUriForVersion = null;
    string? nightlyLabel = null;
    string? bestTag = null;
    Version? bestVersion = null;

    foreach (var release in doc.RootElement.EnumerateArray())
    {
        string? tag = release.GetProperty("tag_name").GetString();
        if (string.IsNullOrEmpty(tag) || tag is "stable")
            continue;

        if (tag.Equals("nightly", StringComparison.OrdinalIgnoreCase))
        {
            string body = release.TryGetProperty("body", out var bodyEl)
                ? bodyEl.GetString() ?? ""
                : "";
            if (TryGetNvimVersionFromBody(body, out string nightlyVer)
                && VersionSeriesMatches(nightlyVer, requested))
            {
                nightlyUriForVersion =
                    $"https://github.com/neovim/neovim/releases/download/nightly/{assetName}";
                nightlyLabel = $"nightly ({nightlyVer})";
            }

            continue;
        }

        if (!tag.StartsWith('v'))
            continue;

        string tagVer = tag[1..];
        if (!VersionSeriesMatches(tagVer, requested))
            continue;

        // Prefer the highest numeric version among matching release tags.
        string numeric = tagVer.Split('-', 2)[0];
        if (!Version.TryParse(numeric, out var parsed))
            continue;

        if (bestVersion is null || parsed > bestVersion)
        {
            bestVersion = parsed;
            bestTag = tag;
        }
    }

    // Nightly wins when it is still developing the requested series.
    if (nightlyUriForVersion is not null)
        return (nightlyUriForVersion, nightlyLabel!);

    if (bestTag is not null)
    {
        string uri = $"https://github.com/neovim/neovim/releases/download/{bestTag}/{assetName}";
        return (uri, bestTag);
    }

    throw new InvalidOperationException(
        $"No Neovim release found matching version '{requested}'.");
}

static bool TryGetNvimVersionFromBody(string body, out string version)
{
    version = "";
    const string marker = "NVIM v";
    int start = body.IndexOf(marker, StringComparison.Ordinal);
    if (start < 0)
        return false;

    start += marker.Length;
    int end = start;
    while (end < body.Length)
    {
        char c = body[end];
        if (char.IsLetterOrDigit(c) || c is '.' or '-')
            end++;
        else
            break;
    }

    if (end == start)
        return false;

    version = body[start..end];
    return true;
}

// "0.13" matches 0.13 / 0.13.0 / 0.13.0-dev-1; "0.1" does not match 0.13.
static bool VersionSeriesMatches(string releaseVersion, string requested)
{
    string core = releaseVersion.Split('-', 2)[0];
    return core.Equals(requested, StringComparison.Ordinal)
        || core.StartsWith(requested + ".", StringComparison.Ordinal);
}

// Runs a command, streaming its output to the console; returns the exit code.
static int RunStream(string fileName, string arguments)
{
    try
    {
        using var process = Process.Start(new ProcessStartInfo(fileName, arguments) { UseShellExecute = false });
        if (process is null)
            return -1;
        process.WaitForExit();
        return process.ExitCode;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"  ! Failed to run '{fileName} {arguments}': {ex.Message}");
        return -1;
    }
}

// Runs a command and returns its captured standard output.
static string RunCapture(string fileName, string arguments)
{
    try
    {
        using var process = Process.Start(new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        });
        if (process is null)
            return "";
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"  ! Failed to run '{fileName} {arguments}': {ex.Message}");
        return "";
    }
}

// Runs a command and returns exit code + stderr (stdout discarded).
static (int ExitCode, string Stderr) RunCaptureExit(string fileName, string arguments)
{
    try
    {
        using var process = Process.Start(new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        });
        if (process is null)
            return (-1, "failed to start process");
        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        _ = stdoutTask.GetAwaiter().GetResult();
        string stderr = stderrTask.GetAwaiter().GetResult();
        return (process.ExitCode, stderr);
    }
    catch (Exception ex)
    {
        return (-1, ex.Message);
    }
}

// Runs a command using the non-elevated Explorer shell token so user-scoped winget upgrades work from an admin terminal.
static int RunStreamDeElevated(string fileName, string arguments) =>
    NativeDeElevate.Run(fileName, arguments);

static InstallOnly InstallOnly(string packageName) => new(packageName);
static Prerelease Prerelease(string packageName) => new(packageName);

// Winget package that should be installed if missing but never upgraded via winget.
record InstallOnly(string PackageName);


union WingetDep(string, InstallOnly);

// Dotnet tool that requires prerelease.
record Prerelease(string PackageName);

union DotnetTool(string, Prerelease);

static class PathExtensions
{
    extension(string)
    {
        public static string operator /(string left, string right) => Path.Combine(left, right);
    }
}

static class NativeDeElevate
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint TOKEN_DUPLICATE = 0x0002;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint TOKEN_ASSIGN_PRIMARY = 0x0001;
    private const uint TOKEN_ADJUST_DEFAULT = 0x0080;
    private const uint TOKEN_ADJUST_SESSIONID = 0x0100;
    private const int SecurityImpersonation = 2;
    private const int TokenPrimary = 1;
    private const uint INFINITE = 0xFFFFFFFF;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize;
        public int dwXCountChars, dwYCountChars;
        public int dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public nint lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public nint hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint ProcessHandle, uint DesiredAccess, out nint TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(
        nint hExistingToken, uint dwDesiredAccess, nint lpTokenAttributes,
        int ImpersonationLevel, int TokenType, out nint phNewToken);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithTokenW(
        nint hToken, uint dwLogonFlags, string? lpApplicationName, string lpCommandLine,
        uint dwCreationFlags, nint lpEnvironment, string? lpCurrentDirectory,
        ref STARTUPINFO lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(nint hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint hObject);

    public static int Run(string fileName, string arguments)
    {
        nint shellHwnd = GetShellWindow();
        if (shellHwnd == 0)
            return -1;

        _ = GetWindowThreadProcessId(shellHwnd, out uint shellPid);
        if (shellPid == 0)
            return -1;

        nint hShellProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, shellPid);
        if (hShellProcess == 0)
            return -1;

        nint hShellToken = 0;
        nint hPrimaryToken = 0;
        PROCESS_INFORMATION pi = default;

        try
        {
            if (!OpenProcessToken(hShellProcess, TOKEN_DUPLICATE, out hShellToken))
                return -1;

            uint access = TOKEN_QUERY | TOKEN_DUPLICATE | TOKEN_ASSIGN_PRIMARY
                | TOKEN_ADJUST_DEFAULT | TOKEN_ADJUST_SESSIONID;
            if (!DuplicateTokenEx(hShellToken, access, 0, SecurityImpersonation, TokenPrimary, out hPrimaryToken))
                return -1;

            var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>() };
            string cmdLine = $"{fileName} {arguments}";
            if (!CreateProcessWithTokenW(hPrimaryToken, 0, null, cmdLine, 0, 0, null, ref si, out pi))
                return -1;

            WaitForSingleObject(pi.hProcess, INFINITE);
            return GetExitCodeProcess(pi.hProcess, out uint exitCode) ? (int)exitCode : -1;
        }
        finally
        {
            if (pi.hThread != 0) CloseHandle(pi.hThread);
            if (pi.hProcess != 0) CloseHandle(pi.hProcess);
            if (hPrimaryToken != 0) CloseHandle(hPrimaryToken);
            if (hShellToken != 0) CloseHandle(hShellToken);
            CloseHandle(hShellProcess);
        }
    }
}
