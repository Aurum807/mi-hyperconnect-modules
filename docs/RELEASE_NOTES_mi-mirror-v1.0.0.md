# Release Notes — `mi-mirror-v1.0.0`

- **仓库**：`Aurum807/mi-hyperconnect-modules`（与主程序 `Aurum807/mi-hyperconnect-lite` 独立隔离）
- **模块 ID**：`mi-mirror`
- **接口版本**：`mirror-ipc-v1`
- **宿主版本要求**：`>= v2.6.0`（`<= v2.99.99`）
- **支持平台**：Windows 10/11 x64
- **状态**：本地已构建与校验完成，**尚未推送 GitHub 或创建正式 Release**。

## 包含内容

- `mi-mirror.exe`：独立进程官方投屏桥接与高 DPI 悬浮底部导航栏（后台 / 主页 / 返回）。
  - 双向 HMAC-SHA256 认证的 `mirror-ipc-v1` 本机回环 IPC + Job Object（`KILL_ON_JOB_CLOSE`）。
  - 后台独立 IPC 读取线程、动态 `screen_update` 旋转/缩放转发、命名管道 `ERROR_MORE_DATA` 消息重组、高频空转悬停过滤与 `WriteFile` 短重试。
  - Per-Monitor V2 高 DPI 与混合 DPI 多显示器物理工作区计算、顶部栏双点命中探测同步显隐。
- `mi-mirror-extract.exe`：零外部依赖的官方安装包离线提取与校验工具（基于纯 Rust `sevenz-rust2`，Apache-2.0）。
  - **绝不执行官方安装包**，仅以只读方式解析 PE Overlay 中的 7z 载荷。
  - 逐一校验全部 15 个组件的 Authenticode 数字签名（`北京小米智能科技有限公司`）、PE `FileVersion` 与 SHA-256。
  - 支持 `--verify-only`、`--allow-signed-newer`、`--json`。
- `module-manifest.json`、`README.md`、`LICENSE`、`THIRD_PARTY_NOTICES.md`。

## 合规声明

**本模块压缩包不包含任何小米官方闭源二进制文件**（`MiScreenShare.exe`、`libmirror.dll`、`avcodec.dll`、`avutil.dll`、`DuiLib.dll`、`MiDropTransfer.dll`、`SDL2.dll` 等）。用户须自行准备小米官方安装包，通过内置 `mi-mirror-extract.exe` 或 `提取官方依赖.bat` 在本机完成提取与校验。

## 发布产物

- `mi-mirror-win64.zip`：`538,842` 字节 · SHA-256 `737c733afa4120f2bb32653a1e315a10718fbb729e47d831a6a0230bc4926f2b`
- `mi-mirror-extract-win64.zip`：`520,597` 字节 · SHA-256 `be965080e4108e03f694497092f48ab496f62f3a8cac2de072c78658c20f99a7`
- `mi-mirror-SHA256SUMS.txt`
