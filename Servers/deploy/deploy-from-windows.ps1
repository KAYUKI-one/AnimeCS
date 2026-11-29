[CmdletBinding(DefaultParameterSetName='GitHub')]
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9.-]*$')][string]$VpsIp,
    [ValidatePattern('^[a-zA-Z_][a-zA-Z0-9_-]*$')][string]$User = 'root',
    [ValidateSet('all','data','battle','hotupdate')][string]$Role = 'all',
    [ValidatePattern('^https://[A-Za-z0-9.-]+(:[0-9]+)?(/[A-Za-z0-9./_~-]*)?$')][string]$R2PublicUrl,
    [Parameter(ParameterSetName='GitHub')][switch]$FromGithub,
    [Parameter(ParameterSetName='GitHub')][ValidatePattern('^https://[A-Za-z0-9.-]+/[A-Za-z0-9._/-]+$')][string]$RepoUrl = 'https://github.com/KAYUKI-one/AnimeCS.git',
    [Parameter(ParameterSetName='GitHub')][ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._/-]*$')][string]$Branch,
    [Parameter(Mandatory,ParameterSetName='Local')][switch]$UploadLocal
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$key = (Get-Item -LiteralPath (Join-Path $root 'id_vps_mcp')).FullName
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User
$acl = Get-Acl -LiteralPath $key
$acl.SetOwner($sid)
$acl.SetAccessRuleProtection($true, $false)
foreach ($entry in @($acl.Access)) { [void]$acl.RemoveAccessRuleSpecific($entry) }
$acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid, 'FullControl', 'Allow'))
Set-Acl -LiteralPath $key -AclObject $acl

$target = "$User@$VpsIp"
$identity = @('-i', $key, '-o', 'IdentitiesOnly=yes')
function Invoke-Native([string]$Program, [string[]]$Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE" }
}
$stage = Invoke-Native 'ssh' ($identity + @($target, 'mktemp -d /tmp/animecs.XXXXXXXXXX'))
if ($stage -notmatch '^/tmp/animecs\.[A-Za-z0-9]{10}$') { throw 'Could not create remote staging directory' }
$archive = Join-Path ([IO.Path]::GetTempPath()) ("animecs-" + [guid]::NewGuid() + ".tar.gz")
$sudo = if ($User -eq 'root') { '' } else { 'sudo -n ' }
try {
    $deploy = @('--role', $Role, '--host', $VpsIp)
    if ($R2PublicUrl) { $deploy += @('--r2-public-url', $R2PublicUrl) }
    $files = @()
    if ($UploadLocal) {
        # Package only deployment inputs, keeping local environment files out of the archive.
        $files += @('Servers/deploy/deploy-vps.sh','Servers/Directory.Build.props',
                    'Servers/Battle/run-battle.sh','Servers/Battle/animecs-battle.service','Servers/Data/game-catalog.json')
        foreach ($service in 'Data', 'HotUpdate') {
            $files += Get-ChildItem -LiteralPath "$root/Servers/$service" -File |
                Where-Object { $_.Extension -in '.cs','.csproj' } |
                ForEach-Object { "Servers/$service/" + $_.Name }
        }
        $project = [xml](Get-Content -LiteralPath "$root/Servers/Data/AnimeCS.Data.csproj" -Raw)
        foreach ($include in $project.SelectNodes('//Compile[@Include]')) {
            $source = (Resolve-Path -LiteralPath (Join-Path "$root/Servers/Data" $include.Include)).Path
            if (!$source.StartsWith("$root\Assets\Scripts\", [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Unexpected shared source path in Data project'
            }
            $files += $source.Substring($root.Length + 1).Replace('\','/')
        }
        $script = "$stage/Servers/deploy/deploy-vps.sh"
    } else {
        $script = "$stage/deploy-vps.sh"
        Invoke-Native 'scp' ($identity + @("$PSScriptRoot/deploy-vps.sh", "${target}:$script"))
        $deploy += @('--from-github', $RepoUrl)
        if ($Branch) { $deploy += @('--branch', $Branch) }
    }
    if ($Role -in 'all','battle' -and (Test-Path -LiteralPath "$root/Builds/Debian13/Battle/AnimeCS.Battle.x86_64")) {
        $files += 'Builds/Debian13/Battle'
        $deploy += @('--artifacts', "$stage/Builds/Debian13")
    }
    if ($files.Count) {
        Invoke-Native 'tar' (@('-czf', $archive, '-C', $root) + $files)
        Invoke-Native 'scp' ($identity + @($archive, "${target}:$stage/payload.tar.gz"))
        Invoke-Native 'ssh' ($identity + @($target, "tar -xzf $stage/payload.tar.gz -C $stage"))
    }
    # Windows checkouts can use CRLF even for scripts later installed on Linux.
    $scripts = if ($UploadLocal) { "$script $stage/Servers/Battle/run-battle.sh" } else { $script }
    $command = "sed -i 's/\r$//' $scripts && ${sudo}bash $script " + ($deploy -join ' ')
    Invoke-Native 'ssh' ($identity + @($target, $command))
} finally {
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
    & ssh @identity $target "${sudo}rm -rf -- $stage"
}
