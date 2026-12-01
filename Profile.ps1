# Aliases 🔗
# - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -
Set-Alias -Name cat -Value bat
Set-Alias -Name df -Value Get-Volume
Set-Alias -Name ff -Value Find-File
Set-Alias -Name g -Value lazygit
Set-Alias -Name grep -Value Find-String
Set-Alias -Name l -Value Get-ChildItemPretty
Set-Alias -Name la -Value Get-ChildItemPretty
Set-Alias -Name ll -Value Get-ChildItemPretty
Set-Alias -Name ls -Value Get-ChildItemPretty
Set-Alias -Name rm -Value Remove-ItemExtended
Set-Alias -Name su -Value Update-ShellElevation
Set-Alias -Name touch -Value New-File
Set-Alias -Name up -Value Update-Profile
Set-Alias -Name us -Value Update-Software
Set-Alias -Name vi -Value nvim
Set-Alias -Name vim -Value nvim
Set-Alias -Name vid -Value neovide
Set-Alias -Name which -Value Show-Command
Set-Alias -Name wtadd -Value New-Worktree
Set-Alias -Name wt -Value Set-Location-WorkTree
Set-Alias -Name ag -Value Invoke-Agent
Set-Alias -Name dev -Value Open-Dev

# Putting the FUN in Functions 🎉
# - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -
function y {
	$tmp = (New-TemporaryFile).FullName
	yazi.exe @args --cwd-file="$tmp"
	$cwd = Get-Content -Path $tmp -Encoding UTF8
	if ($cwd -and $cwd -ne $PWD.Path -and (Test-Path -LiteralPath $cwd -PathType Container)) {
		Set-Location -LiteralPath (Resolve-Path -LiteralPath $cwd).Path
	}
	Remove-Item -Path $tmp
}
function em { doom emacs @args }
function vin { & "C:\tools\neovim-nightly\nvim-win64\bin\nvim.exe" @args }
function Invoke-Agent
{
    param(
        [Parameter(ValueFromRemainingArguments = $true)]
        [string[]]$Args
    )
    $updateStamp = Join-Path $env:LOCALAPPDATA 'cursor-agent\.last-bg-update'
    $shouldUpdate = -not (Test-Path $updateStamp) -or
    ((Get-Date) - (Get-Item $updateStamp).LastWriteTime).TotalHours -ge 24
    if ($shouldUpdate)
    {
        $updateCmd = @"
  `$ProgressPreference = 'SilentlyContinue'
  `$uri = 'https://cursor.com/install?win32=true&update=true&channel=prod'
  try { (Invoke-RestMethod -Uri `$uri) | Invoke-Expression } catch {}
"@
        Start-Process -WindowStyle Hidden -FilePath 'powershell.exe' -ArgumentList @(
            '-NoProfile',
            '-ExecutionPolicy', 'Bypass',
            '-Command',
            $updateCmd
        ) | Out-Null
        New-Item -ItemType File -Path $updateStamp -Force | Out-Null
    }
    $cmdsrc = (Get-Command agent -CommandType ExternalScript, Application -ErrorAction Stop) | Where-Object { $_.CommandType -eq "Application" }
    & $cmdsrc --approve-mcps --yolo --trust @Args
}

function ask
{
    & ag --mode ask @args
}
function agc { & ag --continue @args }
function Open-Dev
{
    param(
        [Parameter(Position = 0)]
        [string]$Path = (Get-Location).ProviderPath,

        [switch]$Continue
    )

    if (-not (Test-Path -LiteralPath $Path -PathType Container))
    {
        Write-Error "dev: path not found or not a directory: $Path"
        return
    }

    $targetPath = (Resolve-Path -LiteralPath $Path).ProviderPath
    $folderName = Split-Path -Leaf $targetPath
    # Startup message + ag/agc live on the WT profile commandline so we never override it
    # via wt args (that drops the 8pt font, and --appendCommandLine was unreliable here).
    $aiProfile = if ($Continue) {
        '{d9f8e5b2-0c3e-5f6a-b7d4-2e3f4a5b6c7d}' # PowerShell Compact Continue
    } else {
        '{c8e7f4a1-9b2d-4e5f-a6c3-1d2e3f4a5b6c}' # PowerShell Compact
    }

    # -w new is required because windowingBehavior is useAnyExisting.
    # Use & wt.exe (not Start-Process): ArgumentList mangles spaced values like titles / profile names.
    $wtArgs = @(
        '-w', 'new',
        'new-tab', '--title', "$folderName AI", '-d', $targetPath,
        '-p', $aiProfile, '--suppressApplicationTitle',
        ';',
        'split-pane', '--vertical', '--title', "$folderName git", '-d', $targetPath,
        '--suppressApplicationTitle',
        'pwsh.exe', '--nologo', '-NoExit', '-Command', 'g',
        ';',
        'new-tab', '--title', "$folderName shell", '-d', $targetPath,
        '--suppressApplicationTitle',
        ';',
        'new-tab', '--title', "$folderName CODE", '-d', $targetPath,
        '--suppressApplicationTitle',
        'pwsh.exe', '--nologo', '-NoExit', '-Command', 'vin',
        ';',
        'focus-tab', '-t', '0'
    )
    & wt.exe @wtArgs
}
function devc { Open-Dev -Continue @args }
function Set-Location-WorkTree
{
    param(
        [Parameter(ValueFromRemainingArguments)]
        [string[]]$Query
    )

    $filter = ($Query -join ' ').Trim()
    $fzfArgs = @('--preview-window=hidden')
    if ($filter)
    {
        $fzfArgs += '-q', $filter, '-1'
    }

    $path = git worktree list | fzf @fzfArgs | awk '{print $1}'
    if ($path)
    {
        Set-Location $path
    }
}
function New-Worktree
{
    $cwd = (Get-Location).ProviderPath
    $root = [System.IO.Path]::GetPathRoot($cwd).TrimEnd('\')
    if ($cwd.TrimEnd('\') -eq $root)
    {
        Write-Error 'wtadd: current directory is a drive root; cd into a repo folder first.'
        return
    }

    git rev-parse --show-toplevel 2>$null
    if ($LASTEXITCODE -ne 0)
    {
        Write-Error 'wtadd: not in a git repository.'
        return
    }

    $branch = git branch -r | awk '!/HEAD/ { sub(/^[[:space:]]*origin\//, ""); print }' | fzf --preview-window=hidden
    if ([string]::IsNullOrWhiteSpace($branch))
    {
        return
    }
    $branch = $branch.Trim()

    $parent = Split-Path -Parent $cwd
    $dirName = Split-Path -Leaf $cwd
    $branchSegment = ($branch -replace '^feature/', '') -replace '[\\/:*?"<>|]', '-'
    $worktreePath = Join-Path $parent "$dirName-$branchSegment"

    git show-ref --verify --quiet "refs/heads/$branch" 2>$null
    if ($LASTEXITCODE -eq 0)
    {
        git worktree add $worktreePath $branch
    } else
    {
        git worktree add -b $branch $worktreePath "origin/$branch"
    }
    if ($LASTEXITCODE -ne 0)
    {
        return
    }

    $mcpEnv = Join-Path $cwd ".cursor/mcp.local.env"
    if (Test-Path $mcpEnv) {
        $worktreeMcpEnv = Join-Path $worktreePath ".cursor"

        Copy-Item $mcpEnv $worktreeMcpEnv
    }
    Set-Location $worktreePath
}

function Find-WindotsRepository
{
    <#
    .SYNOPSIS
        Finds the local Windots repository.
    #>
    [CmdletBinding()]
    param (
        [Parameter(Mandatory = $true, Position = 0)]
        [string]$ProfilePath
    )

    Write-Verbose "Resolving the symbolic link for the profile"
    $profileSymbolicLink = Get-ChildItem $ProfilePath | Where-Object FullName -EQ $PROFILE.CurrentUserAllHosts
    return Split-Path $profileSymbolicLink.Target
}

function Update-Profile
{
    <#
    .SYNOPSIS
        Gets the latest changes from git, reruns the setup script and reloads the profile.
        Note that functions won't be updated, this requires a full PS session restart. Alias: up
    #>
    Write-Verbose "Storing current working directory in memory"
    $currentWorkingDirectory = $PWD

    Write-Verbose "Updating local profile from Github repository"
    Set-Location $ENV:WindotsLocalRepo
    git stash | Out-Null
    git pull | Out-Null
    git stash pop | Out-Null

    Write-Verbose "Rerunning setup script to capture any new dependencies."
    if (Get-Command -Name sudo -ErrorAction SilentlyContinue)
    {
        sudo pwsh ./Setup.ps1
    } else
    {
        Start-Process wezterm -Verb runAs -WindowStyle Hidden -ArgumentList "start --cwd $PWD pwsh -NonInteractive -Command ./Setup.ps1"
    }

    Write-Verbose "Reverting to previous working directory"
    Set-Location $currentWorkingDirectory

    Write-Verbose "Re-running profile script from $($PROFILE.CurrentUserAllHosts)"
    .$PROFILE.CurrentUserAllHosts
}

function Update-Software
{
    <#
    .SYNOPSIS
        Updates all software installed via Winget & Chocolatey. Alias: us
    #>
    Write-Verbose "Updating software installed via Winget & Chocolatey"
    sudo winget upgrade --all --include-unknown --silent --verbose
    sudo choco upgrade all -y
    $ENV:SOFTWARE_UPDATE_AVAILABLE = ""
}

function Find-File
{
    <#
    .SYNOPSIS
        Finds a file in the current directory and all subdirectories. Alias: ff
    #>
    [CmdletBinding()]
    param (
        [Parameter(ValueFromPipeline, Mandatory = $true, Position = 0)]
        [string]$SearchTerm
    )

    Write-Verbose "Searching for '$SearchTerm' in current directory and subdirectories"
    $result = Get-ChildItem -Recurse -Filter "*$SearchTerm*" -ErrorAction SilentlyContinue

    Write-Verbose "Outputting results to table"
    $result | Format-Table -AutoSize
}

function Update-ShellElevation
{
    <#
    .SYNOPSIS
        Elevates the current shell to run as an administrator. Alias: su
    #>
    Write-Verbose "Elevating shell to run as administrator"
    sudo -E pwsh -NoLogo -Interactive -NoExit -c "Clear-Host"
}

function Find-String
{
    <#
    .SYNOPSIS
        Searches for a string in a file or directory. Alias: grep
    #>
    [CmdletBinding()]
    param (
        [Parameter(Mandatory = $true, Position = 0)]
        [string]$SearchTerm,
        [Parameter(ValueFromPipeline, Mandatory = $false, Position = 1)]
        [string]$Directory,
        [Parameter(Mandatory = $false)]
        [switch]$Recurse
    )

    Write-Verbose "Searching for '$SearchTerm' in '$Directory'"
    if ($Directory)
    {
        if ($Recurse)
        {
            Write-Verbose "Searching for '$SearchTerm' in '$Directory' and subdirectories"
            Get-ChildItem -Recurse $Directory | Select-String $SearchTerm
            return
        }

        Write-Verbose "Searching for '$SearchTerm' in '$Directory'"
        Get-ChildItem $Directory | Select-String $SearchTerm
        return
    }

    if ($Recurse)
    {
        Write-Verbose "Searching for '$SearchTerm' in current directory and subdirectories"
        Get-ChildItem -Recurse | Select-String $SearchTerm
        return
    }

    Write-Verbose "Searching for '$SearchTerm' in current directory"
    Get-ChildItem | Select-String $SearchTerm
}

function New-File
{
    <#
    .SYNOPSIS
        Creates a new file with the specified name and extension. Alias: touch
    #>
    [CmdletBinding()]
    param (
        [Parameter(Mandatory = $true, Position = 0)]
        [string]$Name
    )

    Write-Verbose "Creating new file '$Name'"
    New-Item -ItemType File -Name $Name -Path $PWD | Out-Null
}

function Show-Command
{
    <#
    .SYNOPSIS
        Displays the definition of a command. Alias: which
    #>
    [CmdletBinding()]
    param (
        [Parameter(Mandatory = $true, Position = 0)]
        [string]$Name
    )
    Write-Verbose "Showing definition of '$Name'"
    Get-Command $Name | Select-Object -ExpandProperty Definition
}

function Get-OrCreateSecret
{
    <#
    .SYNOPSIS
        Gets secret from local vault or creates it if it does not exist. Requires SecretManagement and SecretStore modules and a local vault to be created.
        Install Modules with:
            Install-Module Microsoft.PowerShell.SecretManagement, Microsoft.PowerShell.SecretStore
        Create local vault with:
            Install-Module Microsoft.PowerShell.SecretManagement, Microsoft.PowerShell.SecretStore
            Set-SecretStoreConfiguration -Authentication None -Confirm:$False

        https://devblogs.microsoft.com/powershell/secretmanagement-and-secretstore-are-generally-available/

    .PARAMETER secretName
        Name of the secret to get or create. It is recommended to use the username or public key / client id as secret name to make it easier to identify the secret later.

    .EXAMPLE
        $password = Get-OrCreateSecret -secretName $username

    .EXAMPLE
        $clientSecret = Get-OrCreateSecret -secretName $clientId

    .OUTPUTS
        System.String
    #>

    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$secretName
    )

    Write-Verbose "Getting secret $secretName"
    $secretValue = Get-Secret $secretName -AsPlainText -ErrorAction SilentlyContinue

    if (!$secretValue)
    {
        $createSecret = Read-Host "No secret found matching $secretName, create one? Y/N"

        if ($createSecret.ToUpper() -eq "Y")
        {
            $secretValue = Read-Host -Prompt "Enter secret value for ($secretName)" -AsSecureString
            Set-Secret -Name $secretName -SecureStringSecret $secretValue
            $secretValue = Get-Secret $secretName -AsPlainText
        } else
        {
            throw "Secret not found and not created, exiting"
        }
    }
    return $secretValue
}

function Get-ChildItemPretty
{
    <#
    .SYNOPSIS
        Runs eza with a specific set of arguments. Plus some line breaks before and after the output.
        Alias: ls, ll, la, l
    .EXAMPLE
        ls
        ls *.ps1
        ls src docs
        ls -R
        ls -T -L 2 CLI
        ls -R *.ps1
    #>
    [CmdletBinding()]
    param (
        [Parameter(Mandatory = $false, Position = 0, ValueFromRemainingArguments = $true)]
        [SupportsWildcards()]
        [string[]]$Path,

        [Alias('R')]
        [switch]$Recurse,

        [Alias('T')]
        [switch]$Tree,

        [Alias('L')]
        [int]$Level
    )

    $hasWildcard = [bool]($Path | Where-Object { $_ -match '[*?]' })
    # eza cannot build a filtered tree from a pre-expanded glob (no stdin/files-from),
    # so refuse -T with wildcards instead of silently falling back to a flat list.
    if ($Tree -and $hasWildcard) {
        $PSCmdlet.ThrowTerminatingError(
            [System.Management.Automation.ErrorRecord]::new(
                [System.ArgumentException]::new(
                    "Tree view (-T) cannot be combined with wildcards. Use -R for recursive glob listing, or -T on a concrete directory."
                ),
                'TreeWildcardNotSupported',
                [System.Management.Automation.ErrorCategory]::InvalidArgument,
                $Path
            )
        )
    }

    # Wildcard + recurse => search the tree for matches (PowerShell-style).
    # Plain paths keep eza's own --recurse/--tree walking.
    $recursiveGlob = $Recurse -and $hasWildcard

    $ezaArgs = [System.Collections.Generic.List[string]]::new()
    [void]$ezaArgs.AddRange([string[]]@('-a', '-l', '--header', '--icons', '--hyperlink', '--time-style', 'relative'))
    if (-not $recursiveGlob) {
        if ($Recurse) { [void]$ezaArgs.Add('--recurse') }
        if ($Tree) { [void]$ezaArgs.Add('--tree') }
        if ($PSBoundParameters.ContainsKey('Level')) {
            [void]$ezaArgs.Add('--level')
            [void]$ezaArgs.Add("$Level")
        }
    }

    Write-Host ""

    # Fast path: no paths, or concrete paths only — let eza do all filesystem work.
    if ($null -eq $Path -or $Path.Count -eq 0) {
        eza @ezaArgs
        Write-Host ""
        return
    }
    if (-not $hasWildcard) {
        eza @ezaArgs @Path
        Write-Host ""
        return
    }

    $cwd = $PWD.ProviderPath.TrimEnd('\', '/')
    $limitDepth = $PSBoundParameters.ContainsKey('Level')
    # Non-recursive globs: expand then one eza call (Unix shell style).
    # Recursive globs: per directory, like eza -R (own header, earlier output).
    $resolved = [System.Collections.Generic.List[string]]::new()

    function Local:To-Relative([string]$FullName) {
        if ($FullName.StartsWith($cwd, [System.StringComparison]::OrdinalIgnoreCase)) {
            $relative = $FullName.Substring($cwd.Length).TrimStart('\', '/')
            if ($relative) { return $relative }
            return '.'
        }
        return $FullName
    }

    foreach ($p in $Path) {
        if ($p -notmatch '[*?]') {
            [void]$resolved.Add($p)
            continue
        }

        $normalized = ($p -replace '/', '\') -replace '\*\*\\', ''
        $parent = Split-Path -Path $normalized -Parent
        $leaf = Split-Path -Path $normalized -Leaf
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq '**') {
            $parent = $cwd
        }
        else {
            try {
                $parent = (Resolve-Path -LiteralPath $parent -ErrorAction Stop).ProviderPath
            }
            catch {
                Write-Error "Cannot find path '$p' because it does not exist."
                continue
            }
        }

        if (-not [System.IO.Directory]::Exists($parent)) {
            Write-Error "Cannot find path '$p' because it does not exist."
            continue
        }

        if (-not $recursiveGlob) {
            $before = $resolved.Count
            try {
                foreach ($entry in [System.IO.Directory]::EnumerateFileSystemEntries(
                        $parent, $leaf, [System.IO.SearchOption]::TopDirectoryOnly)) {
                    [void]$resolved.Add((To-Relative $entry))
                }
            }
            catch [System.UnauthorizedAccessException] { }
            catch [System.Security.SecurityException] { }
            catch [System.IO.IOException] { }

            if ($resolved.Count -eq $before) {
                Write-Error "Cannot find path '$p' because it does not exist."
            }
            continue
        }

        # Recursive glob: walk dir-by-dir (skip denied paths / reparse points), eza each hit.
        $found = $false
        $queue = [System.Collections.Generic.Queue[object]]::new()
        $queue.Enqueue([pscustomobject]@{ Path = $parent; Depth = 0 })

        while ($queue.Count -gt 0) {
            $node = $queue.Dequeue()
            $matches = [System.Collections.Generic.List[string]]::new()

            try {
                foreach ($entry in [System.IO.Directory]::EnumerateFileSystemEntries(
                        $node.Path, $leaf, [System.IO.SearchOption]::TopDirectoryOnly)) {
                    [void]$matches.Add([System.IO.Path]::GetFileName($entry))
                }
            }
            catch [System.UnauthorizedAccessException] { }
            catch [System.Security.SecurityException] { }
            catch [System.IO.IOException] { }

            if ($matches.Count -gt 0) {
                $found = $true
                Write-Host "$(To-Relative $node.Path):"
                Push-Location -LiteralPath $node.Path
                try {
                    # @() keeps a single match as a one-element array (string splat enumerates chars).
                    eza @ezaArgs @($matches.ToArray())
                }
                finally {
                    Pop-Location
                }
            }

            if ($limitDepth -and $node.Depth -ge $Level) { continue }

            try {
                foreach ($child in [System.IO.Directory]::EnumerateDirectories($node.Path)) {
                    try {
                        $attrs = [System.IO.File]::GetAttributes($child)
                        if (($attrs -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                            continue
                        }
                    }
                    catch {
                        continue
                    }

                    $queue.Enqueue([pscustomobject]@{ Path = $child; Depth = ($node.Depth + 1) })
                }
            }
            catch [System.UnauthorizedAccessException] { }
            catch [System.Security.SecurityException] { }
            catch [System.IO.IOException] { }
        }

        if (-not $found) {
            Write-Error "Cannot find path '$p' because it does not exist."
        }
    }

    if ($resolved.Count -gt 0) {
        eza @ezaArgs @($resolved.ToArray())
    }
    Write-Host ""
}

function Remove-ItemExtended
{
    <#
    .SYNOPSIS
        Removes an item and (optionally) all its children. Alias: rm
    #>
    [CmdletBinding()]
    param (
        [Parameter(Mandatory = $false)]
        [switch]$rf,
        [Parameter(Mandatory = $true, Position = 0)]
        [string]$Path
    )

    Write-Verbose "Removing item '$Path' $($rf ? 'and all its children' : '')"
    Remove-Item $Path -Recurse:$rf -Force:$rf
}

function Add-Path
{
    <#
    .SYNOPSIS
        Permanently adds a directory to the current user's PATH environment variable.
    #>
    [CmdletBinding()]
    param (
        [Parameter(Mandatory = $true, Position = 0)]
        [ValidateNotNullOrEmpty()]
        [string]$Path
    )

    $resolvedPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    Write-Verbose "Adding '$resolvedPath' to the current user's PATH"

    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $entries = if ([string]::IsNullOrWhiteSpace($userPath))
    {
        @()
    } else
    {
        $userPath -split ';' | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
    }

    if ($entries | Where-Object { $_.TrimEnd('\') -ieq $resolvedPath.TrimEnd('\') })
    {
        Write-Host "Path already present in user PATH: $resolvedPath"
        return
    }

    $newUserPath = if ($entries.Count -eq 0) { $resolvedPath } else { ($entries + $resolvedPath) -join ';' }
    [Environment]::SetEnvironmentVariable('Path', $newUserPath, 'User')

    if ($env:Path -split ';' | Where-Object { $_.TrimEnd('\') -ieq $resolvedPath.TrimEnd('\') })
    {
        Write-Verbose "Path already present in process PATH"
    } else
    {
        $env:Path = "$env:Path;$resolvedPath"
    }

    Write-Host "Added to user PATH: $resolvedPath"
}


# Environment Variables 🌐
# - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -
$ENV:WindotsLocalRepo = Find-WindotsRepository -ProfilePath $PSScriptRoot
$ENV:_ZO_DATA_DIR = $ENV:WindotsLocalRepo
$ENV:BAT_CONFIG_DIR = "$ENV:WindotsLocalRepo\bat"
$ENV:FZF_DEFAULT_OPTS = '--color=fg:-1,fg+:#ffffff,bg:-1,bg+:#3c4048 --color=hl:#5ea1ff,hl+:#5ef1ff,info:#ffbd5e,marker:#5eff6c --color=prompt:#ff5ef1,spinner:#bd5eff,pointer:#ff5ea0,header:#5eff6c --color=gutter:-1,border:#3c4048,scrollbar:#7b8496,label:#7b8496 --color=query:#ffffff --border="rounded" --border-label="" --preview-window="border-rounded" --height 40% --preview="bat -n --color=always {}"'
$ENV:PAGER = 'bat'

# Prompt & Shell Configuration 🐚
# - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -

# Start background jobs for dotfiles and software update checks
Start-ThreadJob -ScriptBlock {
    Set-Location -Path $ENV:WindotsLocalRepo
    $gitUpdates = git fetch && git status
    if ($gitUpdates -match "behind")
    {
        $ENV:DOTFILES_UPDATE_AVAILABLE = "󱤛 "
    } else
    {
        $ENV:DOTFILES_UPDATE_AVAILABLE = ""
    }
} | Out-Null

Start-ThreadJob -ScriptBlock {
    <#
        This is gross, I know. But there's a noticible lag that manifests in powershell when running the winget and choco commands
        within the main pwsh process. Running this whole block as an isolated job fails to set the environment variable correctly.
        The compromise is to run the main logic of this block within a threadjob and get the output of the winget and choco commands
        via two isolated jobs. This sets the environment variable correctly and doesn't cause any lag (that I've noticed yet).
    #>
    $ENV:SOFTWARE_UPDATE_AVAILABLE = "⌛"
    $wingetUpdatesString = Start-Job -ScriptBlock { winget list --upgrade-available | Out-String } | Wait-Job | Receive-Job
    $chocoUpdatesString = Start-Job -ScriptBlock { choco outdated --limit-output | Out-String } | Wait-Job | Receive-Job
    if ($wingetUpdatesString -match "upgrades available" -or -not [string]::IsNullOrWhiteSpace($chocoUpdatesString))
    {
        $ENV:SOFTWARE_UPDATE_AVAILABLE = "📦 "
    } else
    {
        $ENV:SOFTWARE_UPDATE_AVAILABLE = ""
    }
} | Out-Null

# Enable-TransientPrompt

$colors = @{
    "Operator"         = "`e[35m" # Purple
    "Parameter"        = "`e[36m" # Cyan
    "String"           = "`e[32m" # Green
    "Command"          = "`e[34m" # Blue
    "Variable"         = "`e[37m" # White
    "Comment"          = "`e[38;5;244m" # Gray
    "InlinePrediction" = "`e[38;5;244m" # Gray
}

Set-PSReadLineOption -Colors $colors
if (-not [Console]::IsOutputRedirected)
{
    Set-PSReadLineOption -PredictionSource HistoryAndPlugin
    Set-PSReadLineOption -PredictionViewStyle InlineView
    Set-PSReadLineKeyHandler -Function AcceptSuggestion -Key Alt+l
    Import-Module -Name CompletionPredictor
}
if (-not (Get-Module PSReadLine -ErrorAction SilentlyContinue))
{
    Import-Module PSReadLine -ErrorAction Stop
}

# Things only for interactive shells
if (-not [Environment]::GetCommandLineArgs().Contains("-NonInteractive"))
{
    oh-my-posh init pwsh --config "$ENV:WindotsLocalRepo\ohmyposh\spaceship.omp.yaml" | Invoke-Expression
    # oh-my-posh init pwsh --config "spaceship" | Invoke-Expression

    # dotnet suggest shell start
    if (Get-Command "dotnet-suggest" -errorAction SilentlyContinue)
    {
        $availableToComplete = (dotnet-suggest list) | Out-String
        $availableToCompleteArray = $availableToComplete.Split([Environment]::NewLine, [System.StringSplitOptions]::RemoveEmptyEntries)

        Register-ArgumentCompleter -Native -CommandName $availableToCompleteArray -ScriptBlock {
            param($wordToComplete, $commandAst, $cursorPosition)
            $fullpath = (Get-Command $commandAst.CommandElements[0]).Source

            $arguments = $commandAst.Extent.ToString().Replace('"', '\"')
            dotnet-suggest get -e $fullpath --position $cursorPosition -- "$arguments" | ForEach-Object {
                [System.Management.Automation.CompletionResult]::new($_, $_, 'ParameterValue', $_)
            }
        }
    } else
    {
        "Unable to provide System.CommandLine tab completion support unless the [dotnet-suggest] tool is first installed."
        "See the following for tool installation: https://www.nuget.org/packages/dotnet-suggest"
    }

    $env:DOTNET_SUGGEST_SCRIPT_VERSION = "1.0.2"
    # dotnet suggest script end
    function OnViModeChange
    {
        if ($args[0] -eq 'Command')
        {
            # Set the cursor to a steady block.
            Write-Host -NoNewline "`e[2 q"
        } else
        {
            # Set the cursor to a steady line.
            Write-Host -NoNewline "`e[6 q"
        }
    }
    Write-Host -NoNewline "`e[6 q"
    # Set-PSReadLineOption -EditMode vi -ViModeIndicator Cursor
    Set-PSReadLineOption -EditMode vi -ViModeIndicator Script -ViModeChangeHandler $Function:OnViModeChange
}

function Set-EnvVars
{
    $p = $executionContext.SessionState.Path.CurrentLocation
    $osc7 = ""
    if ($p.Provider.Name -eq "FileSystem")
    {
        $ansi_escape = [char]27
        $provider_path = $p.ProviderPath -Replace "\\", "/"
        $osc7 = "$ansi_escape]7;file://${env:COMPUTERNAME}/${provider_path}${ansi_escape}\"
    }
    $env:OSC7=$osc7
    $repo = git rev-parse --show-toplevel 2>$null
    if ($LASTEXITCODE -eq 0)
    {
        $repo = Split-Path -Leaf $repo
        $repo = "🧰 $repo"
    } else
    {
        $repo = Split-Path -Leaf (Get-Location)
    }
    $env:GITREPO = $repo
}

New-Alias -Name 'Set-PoshContext' -Value 'Set-EnvVars' -Scope Global -Force
$Env:CC="gcc"

Invoke-Expression (& { ( zoxide init powershell | Out-String ) })

Invoke-Expression (& { ( zoxide init powershell | Out-String ) })
