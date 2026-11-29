# Cloudflare R2 模型资源

上传范围为 Rover、Lily、LilyMain、Mishty 和 Suomi 的角色目录。上传器逐文件计算 SHA-256，按内容去重，并排除 `.meta`、编辑器缓存和符号链接。每次发布检查资源小于 10 GB，预演显示五个目录的用量。旧版本对象和账户其他资源也占用额度，发布前可在 Cloudflare 控制台查账户用量。[R2 定价与免费额度](https://developers.cloudflare.com/r2/pricing/)

## 预演和上传

```sh
python3 Servers/AssetR2/upload_models_r2.py --dry-run
```

```powershell
./Servers/AssetR2/upload-models-r2.ps1 -DryRun
```

准备 Standard 存储桶，配置独立的公开 HTTPS 域名，并创建限定到该桶的对象读写凭据。通过进程环境设置 [.env.example](.env.example) 中的变量。上传器也支持读取同目录下已有的 `.env`，进程环境优先。将 `R2_ENDPOINT` 设为 S3 API 地址，将 `R2_PUBLIC_URL` 设为公开桶域名。去掉 `--dry-run` 或 `-DryRun` 即可上传。预演打印完整清单，上传成功后在 `Servers/deploy/output/models-manifest.json` 保存相同结构的清单。[Cloudflare R2 S3 接入文档](https://developers.cloudflare.com/r2/get-started/s3/)

资源对象使用 `v1/blobs/<sha256>`，清单同时发布到 `models-manifest.json` 和 `v1/manifest`。现有客户端可以将 `animecs-services.json` 的 `updateUrl` 指向桶的公开域名，并用上传完成后输出的 `updateManifestSha256` 固定清单。`r2PublicUrl` 记录公开资源地址。若使用 Cloudflare 缓存规则，为 `v1/manifest` 和 `models-manifest.json` 配置绕过缓存。
