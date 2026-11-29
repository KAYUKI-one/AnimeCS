# Battle 战斗服

Battle 监听 UDP `27840`，使用与 Data 相同的 `ANIMECS_TICKET_SECRET` 签发体系来验证入场票据，并向 `ANIMECS_BATTLE_DATA_ENDPOINT` 回传任务与结算。两台主机各自部署时，通过受信渠道将相同的票据密钥写入两端权限为 `0600` 的 `/etc/animecs/animecs.env`。在 Battle 主机的 `/etc/animecs/battle.env` 配置 Data 的 HTTPS 地址。在 Data 主机的 `/etc/animecs/data.env` 配置 Battle 公网地址。角色配置样例见 [.env.example](.env.example)。

## 构建和部署

在构建机安装 Unity `6000.5.5f1` 的 Linux Dedicated Server Build Support、.NET 10 SDK 和 Python 3。仓库已有构建入口，地图要与 Data 端的 `ANIMECS_BATTLE_MAP` 一致。

```powershell
./Servers/build.ps1 -Platform Debian13 -UnityEditor '<Unity 安装目录>/Editor/Unity.exe' -BattleMap map.dust2
```

将 `Builds/Debian13/Battle/` 完整复制到 VPS 上的构件目录，或把 `AnimeCS-Battle-debian13-x64.tar.gz` 解包到该目录，使其包含 `Battle/AnimeCS.Battle.x86_64` 和同目录的配套文件。部署脚本会一并安装启动包装脚本和 systemd 单元。

```sh
sudo bash Servers/deploy/deploy-vps.sh --role battle --host battle.example.com --artifacts /srv/animecs-artifacts --ufw
```

systemd 从 `/etc/animecs/animecs.env` 和可选的 `/etc/animecs/battle.env` 读取配置。`run-battle.sh` 将票据密钥映射到 Battle 现有的环境变量，并从发布目录启动专用服务器。结算暂存目录为 `/var/lib/animecs-battle/results`。
