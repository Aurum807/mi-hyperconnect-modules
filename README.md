# Mi HyperConnect Modules (`Aurum807/mi-hyperconnect-modules`)

本仓库为 [**小米互联轻量版 (RS)**](https://github.com/Aurum807/mi-hyperconnect-lite) 的独立可选模块仓库，与主程序仓库完全隔离。

主程序保持轻量免安装、零官方二进制；用户可在主程序内「功能与设置 → 模块下载与管理」按需从本仓库 Releases 下载安装扩展模块（支持 GitHub 直连与国内加速镜像 `gh-proxy.com`）。

## 可选模块目录

| 模块 ID | 名称 | 当前版本 | Release Tag | 接口版本 | 最低宿主版本 | 平台 |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: |
| `mi-mirror` | 妙享桌面模块 | `1.0.0` | `mi-mirror-v1.0.0` | `mirror-ipc-v1` | `>= v2.6.0` | Windows x64 |

## 合规与本地提取说明

- **本仓库及所有 Release 压缩包均不包含任何小米官方闭源二进制文件**（`MiScreenShare.exe`、`libmirror.dll`、`avcodec.dll`、`avutil.dll`、`DuiLib.dll`、`MiDropTransfer.dll`、`SDL2.dll` 等）。
- 用户须自行从小米官方渠道获取安装包后，通过随模块附带的零外部依赖离线提取工具 **`mi-mirror-extract.exe`**（纯 Rust `sevenz-rust2` 实现，**绝不执行官方安装包**）在本机完成提取与校验（Authenticode 数字签名 `北京小米智能科技有限公司`、PE `FileVersion` 与 SHA-256）。

## 本地构建

在 Windows（已安装 Rust 工具链与系统内置 .NET Framework 4.x `csc.exe`）下执行：

```powershell
.\modules\mi-mirror\build-module.ps1
```

产物默认输出到 `dist\modules-mi-mirror\`：
- `mi-mirror-win64.zip`：独立插件与内置提取器压缩包
- `mi-mirror-extract-win64.zip`：独立离线提取工具压缩包
- `mi-mirror-SHA256SUMS.txt`：SHA-256 校验文件

## 仓库目录规范

后续新增可选模块统一放置于 `modules/<module-id>/` 下，并配备独立的 `manifest.template.json`、`build-module.ps1` 与 `.github/workflows/module-<module-id>.yml`，使用 `<module-id>-v<version>` Tag 独立发布 Release。

## License

[MIT](LICENSE) · 第三方许可详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
