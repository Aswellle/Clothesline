# 发布流程

配合 [VERSIONING.md](VERSIONING.md) 使用。以下命令均在仓库根目录执行，
`X.Y.Z` 替换为本次版本号。

## 1. 确定版本

按 [VERSIONING.md](VERSIONING.md) 的提升规则判断。示例：本次包含新功能与修复，
取最高位提升 MINOR。

## 2. 提升版本

```powershell
powershell -ExecutionPolicy Bypass -File build\bump-version.ps1 -Version X.Y.Z
```

脚本要求工作树干净，并同步更新 `Directory.Build.props` 的 `Version`、
`FileVersion` 与 `InformationalVersion`。

## 3. 整理 CHANGELOG

- 把 `## [Unreleased]` 改为 `## [X.Y.Z] - YYYY-MM-DD`。
- 在顶部补一个新的空 `## [Unreleased]`。
- 条目按 Added / Changed / Fixed / Removed / Security 归类；破坏性变更标注 `BREAKING`。

## 4. 验证

```powershell
dotnet build -c Release
dotnet test  -c Release
```

涉及桌面行为时，按 README 的 opt-in 方式跑真实验收（会覆盖系统剪贴板，先退出托盘实例）：

```powershell
$env:CLOTHESLINE_REAL_CLIPBOARD_TESTS = "1"
dotnet test -c Release tests\Clothesline.Windows.Acceptance
```

未实测的桌面行为只能标注「待实机验收」，不得写成通过。

## 5. 构建发行物

```powershell
dotnet publish src\Clothesline.App\Clothesline.App.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishReadyToRun=true -o artifacts\portable\win-x64
artifacts\portable\win-x64\Clothesline.App.exe --smoke-exit

# 安装包：默认自动发现开发证书签名；正式分发使用 OV/EV 证书（见 installer\README.md）
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1

# 便携 ZIP，文件名带版本号
$version = (Select-String -Path Directory.Build.props -Pattern '<Version>([^<]+)</Version>').Matches[0].Groups[1].Value
Compress-Archive -Path artifacts\portable\win-x64\* `
  -DestinationPath "artifacts\Clothesline-$version-win-x64-portable.zip" -Force

# 记录发行物摘要
Get-FileHash "artifacts\Clothesline-$version-win-x64-portable.zip", `
  "artifacts\installer\Clothesline-$version-setup.exe" -Algorithm SHA256
```

## 6. 提交与打 tag

```powershell
git add Directory.Build.props CHANGELOG.md
git commit -m "chore: prepare the X.Y.Z release" -m "提升版本号并整理本版 CHANGELOG。"
git tag -a vX.Y.Z -m "Clothesline X.Y.Z"
```

提交标题使用英文 ASCII、正文用中文说明，不添加优先级或批次字样。

## 7. 推送

```powershell
git push origin main
git push origin vX.Y.Z
```

推送 tag 触发 CI 版本校验；校验失败时不要发布，修好后提升版本重来。

## 8. 创建 GitHub Release

先把本版发布说明写入 `artifacts\release-notes-X.Y.Z.md`（从 CHANGELOG 对应小节整理，
包含本版重点、破坏性变更、已知限制与 SHA-256），然后：

```powershell
gh release create vX.Y.Z `
  --title "Clothesline X.Y.Z" `
  --notes-file "artifacts\release-notes-X.Y.Z.md" `
  "artifacts\installer\Clothesline-X.Y.Z-setup.exe" `
  "artifacts\Clothesline-X.Y.Z-win-x64-portable.zip"
```

## 9. 发布后检查

- CI 与 tag 版本校验均为绿色。
- 从 Release 重新下载两个发行物，核对 SHA-256 与本地一致。
- 在干净环境解压便携 ZIP，运行 `Clothesline.App.exe --smoke-exit`。
- 发现版本号错误或发行物错误时，提升版本重新发布；不要移动或覆盖已发布的 tag。

## 回滚与撤回

- 发行物有问题但代码可用：发布新的 PATCH，在说明中标注取代关系。
- 版本号写错且尚未推送 tag：本地删除 tag 后重新打。
- tag 已推送：不再修改，改为发布下一个版本。
