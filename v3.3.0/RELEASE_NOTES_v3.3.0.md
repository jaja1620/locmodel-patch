# LocModel 模型下载器 v3.3.0

适配 LocModel 3.8，新增 **strata / magnitude 引擎子系统**纳管与**逐文件路径分析**。下载内核（分片 / 续传 / 校验 / 站点回落）零改动。

## 一、版本适配

| 项目 | v3.2.0 | v3.3.0 |
| --- | --- | --- |
| 支持档位 | 3.7.1 / 3.6.5 / 3.6 / 3.5 / 3.3 / 3.1 | **3.8** / 3.7.1 / 3.6.5 / 3.6 / 3.5 / 3.3 / 3.1 |
| 默认档位 | LocModel 3.7.1 | **LocModel 3.8（默认）** |
| 引擎子系统（strata / magnitude） | 不识别 | **已纳管 + 路径分析** |
| 有声视频（H3）子系统 | 已纳管 | 已纳管 |
| 对口型（InfiniteTalk）子系统 | 已纳管 | 已纳管 |
| 程序数据目录 | `%LOCALAPPDATA%\LocModelData` | 同（旧 `LocModel` 兜底不变） |

档位判定：`Normalize()` 把 `3.8.x` 归一为 `3.8`；`Detect()` 在版本号缺失时按四条内嵌特征串兜底判档——`strata_install` / `magnitude_install` / `magnitude-launcher` / `strata_launch_catalog`。界面下拉显示「LocModel 3.8（默认）」。

## 二、取证依据（本机 LocModel 3.8.0）

| 项目 | 实测值 |
| --- | --- |
| 主程序 | `D:\Users\jiasi\AppData\Local\LocModel\LocModel.exe` |
| 大小 / 时间 | 30,401,848 B / 2026-12-11 14:50:08 |
| FileVersion / ProductVersion | 3.8.0 / 3.8.0 |
| 内嵌特征串命中（UTF-8 计数） | `strata`=29、`magnitude`=37、`STRATA`=3、`MAGNITUDE`=1 |
| 内嵌源路径 | `src\strata.rs`、`src\magnitude.rs`、`src\imagegen.rs`、`src\server.rs`、`src\lib.rs`、`src\responses.rs`、`src\mcp.rs`、`src\h3video.rs`、`src\comfyui.rs` 等 |
| 程序数据目录 | `%LOCALAPPDATA%\LocModelData`（另有 `strata\`、`magnitude\` 目录；`magnitude\downloads` 为空，说明尚未下载过 CLI） |
| `settings.json` | 1,422 B，3.8 未新增引擎相关字段，故引擎判定走 exe 特征串与版本号 |

## 三、新增：引擎子系统面板

入口：主界面「**引擎子系统**」按钮（新增 `EnginesCatalog.cs` / `EnginesEngine.cs` / `EnginesForm.cs` 三个文件，主界面只加一个入口按钮）。档位低于 3.8 时按钮给出切换提示，不静默失效（能力位 `HasStrataEngine` / `HasMagnitudeEngine`）。

### Strata 引擎（仓库 `Niko1221/Strata`，tag `v0.2.29`，落盘 `<数据目录>\strata`）

| 组 | 文件 | 大小 | 落点 |
| --- | --- | --- | --- |
| 核心组 | `install.ps1` | 16,236 B | 根目录 |
| 核心组 | `install-manifest.txt` | 545 B | 根目录 |
| 核心组 | `latest.json` | 2,110 B | 根目录 |
| 核心组 | `SHA256SUMS.txt` | 3,083 B | 根目录 |
| 核心组 | `strata-feed.json` | 59,231 B | 根目录 |
| 核心组 | `strata-control-0.1.78-windows-x86_64.zip` | 63,667,055 B | `control\` |
| App 安装器 | `Strata-0.2.29-windows-x64-setup.exe` | 104,398,241 B | 根目录 |
| 引擎包 | `strata-q4-lite-0.1.77-...-cuda-cuda13.tar.gz` | 694,765,674 B | `engine\` |
| 引擎包 | `strata-q4-lite-0.1.77-...-cuda-cuda12.tar.gz` | 1,165,028,368 B | `engine\` |
| 引擎包 | `strata-q4-lite-0.1.78-...-sycl-port.tar.gz` | 66,768,826 B | `engine\` |

核心组合计 63,748,260 B（约 60.8 MB）；引擎三档按显卡二选一，合计 1,926,562,868 B（约 1.79 GB）。

### Magnitude 引擎（仓库 `magnitudedev/magnitude`，tag `@magnitudedev/cli@0.3.28`，落盘 `<数据目录>\magnitude`）

| 组 | 文件 | 大小 | 落点 |
| --- | --- | --- | --- |
| 核心组 | `magnitude-release.json` | 9,143 B | 根目录 |
| 核心组 | `magnitude-cli-windows-x64-msvc.tar.gz` | 41,656,576 B | `downloads\` |
| 可选组件 | `magnitude-cli-only-windows-x64-msvc.tar.gz` | 95,609,871 B | `downloads\` |
| 可选组件 | `magnitude-acn-windows-x64-msvc.tar.gz` | 53,701,834 B | `downloads\` |
| 可选组件 | `magnitude-icn-base-windows-x64-msvc.tar.gz` | 177,761,719 B | `downloads\` |
| 可选组件 | `magnitude-desktop-windows-x64-0.3.28.exe` | 254,737,472 B | 根目录 |

核心组合计 41,665,719 B；可选组合计 581,810,896 B。

### 下载链路

- 台账与绝对地址由 `EnginesCatalog.cs` 单一来源生成，不硬编码在界面层；URL 为首个站点不可用时的兜底。
- 资产下载复用既有内核（`Downloader.cs` / `DownloadSeg.cs`，分片 / 续传 / 校验 / 站点回落语义完全一致），未新增线路。
- `User-Agent` 统一升级为 `LocModelDownloader/3.3.0`。

## 四、新增：路径分析

对给定引擎根目录逐文件核对，输出四态与统计：

| 状态 | 判据 |
| --- | --- |
| 未安装 | 根目录不存在 |
| 目录存在但清单文件缺失 | 根目录存在，清单内文件 0 命中 |
| 部分安装 | 命中数 > 0 且 < 清单数，或存在大小不符项 |
| 完整 | 全部文件存在且大小一致 |

逐项结果标记「已存在 / 缺失 / 大小不符」（含期望大小与实际大小），并支持把缺失清单导出为文本，便于对照 `install.ps1` / `magnitude-release.json` 补件。路径分析为纯只读，不创建、不改写任何文件，不触碰 `settings.json`。

## 五、验证记录

| 项目 | 结果 |
| --- | --- |
| 编译 | `csc.exe`（.NET Framework 4.x，`/target:winexe`）零错误零警告，产出 334,848 B（327 KB） |
| `--selftest` | **exit=0，selOk=34 / selFail=0**，specRows=16，overlap=0 |
| 引擎自检 7 段 | `EngVersionGate=OK`（3.8 双能力位 True / 3.7.1 双 False）、`EngCatalog=OK`（strata 10 文件 3 组、magnitude 6 文件 2 组）、`EngBytes=OK`（63,748,260 / 41,665,719 / 1,926,562,868 / 581,810,896）、`EngUrl=OK`（GitHub 绝对地址拼装正确）、`EngRoot=OK`（`...\strata`、`...\magnitude`）、`EngAnalyze=OK`（两引擎均不抛异常，四态与命中统计正确）、`EngDetect38=OK → 3.8` |
| 版本档位切换 | 切 3.6.5 → exit=0 / selFail=0；切 3.1 → exit=0 / selFail=0（selOk 随能力位减少为 28，预期）；测试用 `LocModel下载器_版本配置.txt` 已删除 |
| 历史回归 | v3.1.2 用例 10/10、v3.1.3 用例 9/9 全过 |
| 下载内核字节一致性 | `Downloader.cs` SHA-256 前 12 位 `15B04B10A3D0`、`SiteProbe.cs` `1915B5167DD4`，与 v3.2.0 **逐字节一致** |
| GUI 冒烟 | 截图核验：窗口标题 `LocModel 模型下载器 v3.3.0`、顶部含「引擎子系统」按钮、版本下拉默认「LocModel 3.8（默认）」 |
| 真实 exe 判定 | 对 `D:\Users\jiasi\AppData\Local\LocModel\LocModel.exe` 判定为 `3.8`（依据 `exe 版本号 3.8.0`） |

## 六、已知局限

1. 引擎包的三个 Strata 变体（cuda13 / cuda12 / sycl-port）合计 1.79 GB，本版**未做全量真实下载**，仅完成地址拼装、大小台账与路径分析断言；下载链路复用已回归过的内核。
2. Strata 官方安装脚本 `install.ps1` 由 LocModel 主程序以 `powershell -File` 调用，本下载器**只负责把文件放到正确位置**，不代为执行安装、不修改系统环境。
3. 引擎根目录名（`strata` / `magnitude`）中，`magnitude` 为实测目录确认，`strata` 为按内嵌串 `locmodel-strata-` / `strata.cmd` 与数据目录现状推断；如后续 LocModel 变更目录名，改 `EnginesCatalog.RootDirName` 一处即可。
4. 本版不涉及代理、不绕地域限制，站点不可用时按既有内核语义如实报错。

## 七、产物与校验

| 文件 | 大小 | SHA-256 前 16 位 |
| --- | --- | --- |
| `LocModel-Downloader-v3.3.0.exe` | 334,848 B | `60A449A83E25520E` |
| `locmodel-downloader-v3.3.0-src.zip` | 190,147 B | `C7126B2F9195453B` |

源码 zip 共 35 个条目：27 个 `.cs` 平铺于根（含新增 `EnginesCatalog.cs` / `EnginesEngine.cs` / `EnginesForm.cs`）+ `tools\` 下 8 个辅助脚本与端到端程序源码，可直接按「十、自行编译」段复现构建。旧版本目录、旧 tag、旧 Release 与资产一律保留，仅由本版 `--latest` 接管 Latest 标记。
