#!/usr/bin/env bash
set +x
set -euo pipefail

deploy_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]:-./deploy-vps.sh}")" && pwd)
servers_dir=$(dirname -- "$deploy_dir")
artifacts=
repo=https://github.com/KAYUKI-one/AnimeCS.git
branch= from_github=0
role=all host= data_url= update_url= r2_public="${ANIMECS_R2_PUBLIC_URL:-${R2_PUBLIC_URL:-}}" manifest_pin= open_ufw=0
set_r2=0
install_root=/opt/animecs/services
env_file=/etc/animecs/animecs.env

usage() {
    cat <<'EOF'
Usage: sudo bash Servers/deploy/deploy-vps.sh --role all|data|battle|hotupdate --host HOST
       [--artifacts DIR] [--data-url HTTPS_URL] [--update-url HTTPS_URL]
       [--r2-public-url HTTPS_URL] [--manifest-sha256 SHA256] [--ufw]
       [--from-github [REPO_URL]] [--branch BRANCH]
EOF
}

fail() { printf '%s\n' "$*" >&2; exit 1; }

while (($#)); do
    case "$1" in
        -h|--help) usage; exit 0 ;;
        --ufw) open_ufw=1; shift; continue ;;
        --from-github)
            from_github=1; shift
            if (( $# )) && [[ $1 != --* ]]; then repo=$1; shift; fi
            continue ;;
        --branch|--role|--host|--artifacts|--data-url|--update-url|--r2-public-url|--manifest-sha256)
            (($# >= 2)) && [[ $2 != --* ]] || fail "$1 requires a value" ;;
        *) fail "Unknown option: $1" ;;
    esac
    case "$1" in
        --role) role=$2 ;;
        --branch) branch=$2; from_github=1 ;;
        --host) host=$2 ;;
        --artifacts) artifacts=$2 ;;
        --data-url) data_url=$2 ;;
        --update-url) update_url=$2 ;;
        --r2-public-url) r2_public=$2; set_r2=1 ;;
        --manifest-sha256) manifest_pin=$2 ;;
    esac
    shift 2
done

case "$role" in
    all) roles=(Data Battle HotUpdate) ;;
    data) roles=(Data) ;;
    battle) roles=(Battle) ;;
    hotupdate) roles=(HotUpdate) ;;
    *) fail "Unknown role: $role" ;;
esac
[[ $host =~ ^[A-Za-z0-9][A-Za-z0-9.-]*$ ]] || fail 'Pass an IPv4 address or DNS name with --host'
[[ -z $manifest_pin || $manifest_pin =~ ^[[:xdigit:]]{64}$ ]] || fail 'Invalid manifest SHA-256'
data_url=${data_url:-https://$host/data}
for url in "$data_url" "$update_url" "$r2_public"; do
    [[ -z $url || $url =~ ^https://[A-Za-z0-9.-]+(:[0-9]+)?(/[A-Za-z0-9./_~-]*)?$ ]] || fail 'Public URLs must be HTTPS base URLs'
done
(( EUID == 0 )) || fail 'Run this script with sudo'
umask 022
. /etc/os-release
case "$ID:$VERSION_ID" in
    debian:12|debian:13|ubuntu:22.04|ubuntu:24.04|ubuntu:26.04) ;;
    *) fail 'Supported hosts are Debian 12/13 and Ubuntu 22.04/24.04/26.04' ;;
esac
command -v systemctl >/dev/null && [[ -d /run/systemd/system ]] || fail 'A running systemd is required'

exec 9>/run/lock/animecs-deploy.lock
flock -n 9 || fail 'Another AnimeCS deployment is running'
export DEBIAN_FRONTEND=noninteractive
if (( from_github )) || [[ ! -f $servers_dir/Data/AnimeCS.Data.csproj ]]; then
    [[ $repo =~ ^https://[A-Za-z0-9.-]+/[A-Za-z0-9._/-]+$ ]] || fail 'Use a public HTTPS Git repository URL'
    if ! command -v git >/dev/null; then
        apt-get update && apt-get install -y git ca-certificates </dev/null
    fi
    if [[ -z $branch ]]; then
        if git ls-remote --exit-code --heads "$repo" refs/heads/codex/danbaidong-rp >/dev/null; then
            branch=codex/danbaidong-rp
        else
            branch=main
        fi
    fi
    git check-ref-format --branch "$branch" >/dev/null || fail 'Invalid branch name'
    src=/opt/animecs/src
    install -d /opt/animecs
    if [[ ! -d $src/.git ]]; then
        git clone --depth 1 --filter=blob:none --sparse --no-checkout --branch "$branch" "$repo" "$src"
    else
        [[ $(git -C "$src" remote get-url origin) == "$repo" ]] || fail "Repository mismatch at $src"
        git -C "$src" diff --quiet && git -C "$src" diff --cached --quiet || fail "Local source changes at $src"
    fi
    # Data links four standalone DTO/rules files. Non-cone patterns avoid
    # checking out any models or complete Unity asset directories.
    git -C "$src" sparse-checkout set --no-cone '/Servers/' \
        '/Assets/Scripts/Core/Match/MatchFormat.cs' '/Assets/Scripts/Infrastructure/Accounts/AccountState.cs' \
        '/Assets/Scripts/Infrastructure/Accounts/AccountCredentials.cs' '/Assets/Scripts/Infrastructure/Networking/BattleTicket.cs'
    git -C "$src" fetch --depth 1 --filter=blob:none origin "refs/heads/$branch"
    git -C "$src" checkout --detach FETCH_HEAD
    servers_dir=$src/Servers
fi
artifacts=${artifacts:-$(dirname -- "$servers_dir")/Builds/Debian13}
need_runtime=0 need_sdk=0 need_battle=0
declare -A artifact_sources=()
for service in "${roles[@]}"; do
    if [[ $service == Battle ]]; then
        [[ $(uname -m) == x86_64 ]] || fail 'The Battle release requires Linux x86-64'
        battle_dir=$artifacts/Battle
        if [[ ! -f $battle_dir/AnimeCS.Battle.x86_64 ]]; then battle_dir=$install_root/Battle; fi
        [[ -f $battle_dir/AnimeCS.Battle.x86_64 ]] || fail "Provide a Linux Battle release under $artifacts/Battle"
        artifact_sources[$service]="$battle_dir"
        need_battle=1
    else
        need_runtime=1
        if [[ -x $artifacts/$service/AnimeCS.$service || -f $artifacts/$service/AnimeCS.$service.dll ]]; then
            artifact_sources[$service]="$artifacts/$service"
        else
            [[ -f $servers_dir/$service/AnimeCS.$service.csproj ]] || fail "Missing $service artifacts and source"
            need_sdk=1
        fi
    fi
done

apt-get update
apt-get install -y ca-certificates openssl python3
if (( need_battle )); then
    apt-get install -y libatomic1 libgcc-s1 libstdc++6 libx11-6 libxext6 libxcursor1 libxrandr2 libxi6 libgl1
fi
if (( open_ufw )); then apt-get install -y ufw; fi

dotnet_bin=$(command -v dotnet || true)
[[ -z $dotnet_bin ]] || dotnet_bin=$(readlink -f -- "$dotnet_bin")
has_runtime() { [[ -n $dotnet_bin ]] && "$dotnet_bin" --list-runtimes | grep -E '^Microsoft\.AspNetCore\.App 10\.' >/dev/null; }
has_sdk() { [[ -n $dotnet_bin ]] && "$dotnet_bin" --list-sdks | grep -E '^10\.' >/dev/null; }
if (( need_runtime )) && { ! has_runtime || { (( need_sdk )) && ! has_sdk; }; }; then
    package=aspnetcore-runtime-10.0
    if (( need_sdk )); then package=dotnet-sdk-10.0; fi
    if ! apt-cache show "$package" >/dev/null 2>&1; then
        if [[ $ID == debian ]]; then
            apt-get install -y curl
            feed=$(mktemp --suffix=.deb)
            if ! curl -fsSL "https://packages.microsoft.com/config/debian/$VERSION_ID/packages-microsoft-prod.deb" -o "$feed" ||
               ! dpkg -i "$feed"; then
                rm -f -- "$feed"
                fail 'Could not install the Microsoft .NET apt feed'
            fi
            rm -f -- "$feed"
        else
            apt-get install -y software-properties-common
            add-apt-repository -y ppa:dotnet/backports
        fi
        apt-get update
    fi
    apt-get install -y "$package"
    dotnet_bin=$(readlink -f -- /usr/bin/dotnet)
    has_runtime || fail 'ASP.NET Core 10 runtime is required'
    if (( need_sdk )); then has_sdk || fail '.NET SDK 10 is required to publish source'; fi
fi

install -d -m 0755 "$install_root" "$install_root/releases"
install -d -m 0700 /etc/animecs
env_value() { sed -n "s/^$2=//p" "$1"; }
if [[ ! -e $env_file ]]; then
    legacy=/etc/animecs/battle-key.env
    ticket=$(openssl rand -hex 32)
    if [[ -f $legacy ]]; then
        ticket=$(env_value "$legacy" ANIMECS_BATTLE_SECRET)
        [[ $ticket =~ ^[A-Za-z0-9_+/=-]{32,}$ ]] || fail "Migrate the existing battle secret from $legacy into $env_file"
    fi
    internal_token=$(openssl rand -hex 32)
    admin_password=$(openssl rand -hex 24)
    staging_env=$(mktemp /etc/animecs/animecs.env.XXXXXX)
    {
        printf 'ANIMECS_TICKET_SECRET=%s\n' "$ticket"
        printf 'ANIMECS_INTERNAL_TOKEN=%s\n' "$internal_token"
        printf 'ANIMECS_ADMIN_PASSWORD=%s\n' "$admin_password"
    } > "$staging_env"
    mv -T -- "$staging_env" "$env_file"
fi
chmod 600 "$env_file"
if (( set_r2 )) || [[ -n $r2_public ]]; then
    staging_env=$(mktemp /etc/animecs/animecs.env.XXXXXX)
    sed '/^ANIMECS_R2_PUBLIC_URL=/d' "$env_file" > "$staging_env"
    if [[ -n $r2_public ]]; then printf 'ANIMECS_R2_PUBLIC_URL=%s\n' "${r2_public%/}" >> "$staging_env"; fi
    mv -T -- "$staging_env" "$env_file"
else
    r2_public=$(env_value "$env_file" ANIMECS_R2_PUBLIC_URL)
fi
update_url=${update_url:-${r2_public:-https://$host/updates}}
for key in ANIMECS_TICKET_SECRET ANIMECS_INTERNAL_TOKEN ANIMECS_ADMIN_PASSWORD; do
    [[ $(env_value "$env_file" "$key") =~ ^[A-Za-z0-9_+/=-]{32,}$ ]] || fail "Configure $key in $env_file"
done

stage=$(mktemp -d "$install_root/releases/release.XXXXXX")
chmod 0755 "$stage"
for service in "${roles[@]}"; do
    release="$stage/$service"
    install -d -m 0755 "$release"
    source_dir=${artifact_sources[$service]:-}
    if [[ -n $source_dir ]]; then
        cp -a -- "$source_dir/." "$release/"
    else
        "$dotnet_bin" publish "$servers_dir/$service/AnimeCS.$service.csproj" -c Release --self-contained false \
            -p:UseAppHost=false -o "$release"
    fi
    if [[ $service == Battle ]]; then
        chmod +x "$release/AnimeCS.Battle.x86_64"
        install -m 0755 "$servers_dir/Battle/run-battle.sh" "$release/run-battle.sh"
    fi
done
chown -hR root:root "$stage"

services=()
for service in "${roles[@]}"; do
    name="animecs-${service,,}"
    unit="$name.service"
    unit_file="/etc/systemd/system/$unit"
    link="$install_root/$service"
    ln -s -- "$stage/$service" "$stage/.${service}-link"
    mv -Tf -- "$stage/.${service}-link" "$link"
    if [[ $service == Battle ]]; then
        install -m 0644 "$servers_dir/Battle/$unit" "$unit_file"
    else
        executable="$link/AnimeCS.$service"
        if [[ -x $executable ]]; then command_line="$executable"
        else command_line="\"$dotnet_bin\" $executable.dll"; fi
        if [[ $service == Data ]]; then
            role_env=data
            settings="Environment=ANIMECS_DATA_DIR=/var/lib/$name
Environment=ANIMECS_BATTLE_PUBLIC_HOST=$host"
            command_line="/bin/sh -c 'export ANIMECS_BATTLE_SECRET=\"\$\${ANIMECS_BATTLE_SECRET:-\$\$ANIMECS_TICKET_SECRET}\" ANIMECS_DATA_TOKEN=\"\$\${ANIMECS_DATA_TOKEN:-\$\$ANIMECS_INTERNAL_TOKEN}\"; exec $command_line'"
        else
            role_env=hotupdate
            settings="Environment=ANIMECS_UPDATE_DIR=/var/lib/$name"
        fi
        cat > "$unit_file" <<EOF
[Unit]
Description=AnimeCS $service
After=network.target

[Service]
DynamicUser=yes
StateDirectory=$name
WorkingDirectory=/var/lib/$name
$settings
EnvironmentFile=$env_file
EnvironmentFile=-/etc/animecs/$role_env.env
ExecStart=$command_line
Restart=on-failure
NoNewPrivileges=yes
ProtectSystem=strict
PrivateTmp=yes

[Install]
WantedBy=multi-user.target
EOF
    fi
    services+=("$unit")
done

systemctl daemon-reload
for unit in "${services[@]}"; do
    systemctl enable "$unit"
    systemctl restart "$unit"
done
if (( open_ufw )); then
    for service in "${roles[@]}"; do
        case "$service" in
            Data) ufw allow 27841/tcp ;;
            Battle) ufw allow 27840/udp ;;
            HotUpdate) ufw allow 27842/tcp ;;
        esac
    done
fi

printf '\nService status\n'
failed=0
for unit in "${services[@]}"; do
    status=$(systemctl is-active "$unit") || failed=1
    printf '%s %s\n' "$unit" "$status"
done
printf '\nDeployment credentials stored in %s\n' "$env_file"
printf '\nanimecs-services.json\n'
python3 - "$data_url" "$update_url" "$r2_public" "$manifest_pin" <<'PY'
import json
import sys

data, update, r2, pin = sys.argv[1:]
config = {"dataUrl": data, "updateUrl": update, "r2PublicUrl": r2, "allowPrivateHttp": False}
if pin:
    config["updateManifestSha256"] = pin.lower()
print(json.dumps(config, indent=2))
PY
exit "$failed"
