# LocModel 3.9 与下载器 v3.3.0 假设的差异表（阶段 1 取证）

日期：2026-12-24
基线：`temp\repo300\v3.3.0`（已复制为 `temp\repo300\v3.4.0`）
目标版本：下载器 v3.4.0

## 0. 冻结内核核对

| 文件 | v3.2.0 基线 | v3.3.0 | v3.4.0 副本 | 结论 |
|---|---|---|---|---|
| `Downloader.cs` | 15B04B10A3D0 | 15B04B10A3D0 | 15B04B10A3D0 | 一致，不改 |
| `SiteProbe.cs` | 1915B5167DD4 | 1915B5167DD4 | 1915B5167DD4 | 一致，不改 |

注：skill 文档记录的 `Downloader.cs = 313DC3B74651` 是 v2.2.1 时期的值；v3.2.0 基线已是 15B04B10A3D0，本项目以 v3.2.0/v3.3.0 实测值作为冻结基准。

## 1. 本机 LocModel 3.9 实测

| 项 | 值 |
|---|---|
| exe | `D:\Users\jiasi\AppData\Local\LocModel\LocModel.exe` |
| 大小 | 32,897,848 B |
| FileVersion / ProductVersion | 3.9.0 / 3.9.0 |
| mtime | 2026-12-22 22:13:20 |
| 注册表 | DisplayName=LocModel、DisplayVersion=3.9.0、InstallLocation=`d:\Users\jiasi\AppData\Local\LocModel` |
| 数据目录 | `C:\Users\jiasi\AppData\Local\LocModelData` |

## 2. settings.json / catalog.json：无结构变化

| 项 | 3.8 时（v3.3.0 假设） | 3.9 实测 | 结论 |
|---|---|---|---|
| settings 字段数 | 40 | 40（同一批字段名，无 strata/magnitude 新字段） | 无变化，能力位不变 |
| catalog 大小/字段 | 8033 B / 19 字段 / 16 文本模型 | 8033 B / 19 字段 / 16 文本模型（m1、m2、get 三端点一致，version=20261027） | 无变化 |

结论：3.9 的版本差异**不在**文本模型层，而在**引擎子系统**（strata / magnitude）与少量新子系统位。

## 3. exe 内嵌特征串对比（3.9 vs 3.8）

### 3.1 strata：安装与运行方式全变

| 维度 | 3.8（v3.3.0 实现） | 3.9 实测 |
|---|---|---|
| 安装 | 官方 `install.ps1` + `STRATA_FEED` 环境变量（v0.2.29） | 同机制，但 feed 变 **signed feed**：出现 `strata update` / `update feed` / `signed feed` / `update source is older` / `这台电脑上的 Strata 版本旧了，正在自动更新到最新版` |
| 引擎包来源 | 硬编码 release 资产名（q4-lite 一族） | 由 `strata-feed.json` 驱动，多**家族（shape）× 后端（backend）**矩阵 |
| 启动参数 | `--model-path --port --access --yes --no-tui` | 扩展：`--context --no-api-key --restart --feed --parallel --tune` |
| 状态查询 | `strata_install` / `strata_launch` / `strata_launch_catalog` / `strata_progress` / `strata_log` | 新增 `strata_installed`（已安装判定） |
| 专用模型 | 无 | 新增 `strata-engine/Qwen4-35B-A3B-Strata`、`STRATA_QWEN4_SOURCE`、`strata/latest`；界面有 `下载 Strata 专用模型`、三档 Compact / Balanced / Ultra |
| 首启开销 | 下载推理核心 | 下载推理核心 + **显卡调优约 20 分钟**（`--tune`），结果缓存 |

### 3.2 magnitude：安装位置与清单来源全变

| 维度 | 3.8（v3.3.0 实现） | 3.9 实测 |
|---|---|---|
| 安装 | launcher + `magnitude-release.json` 直下 | 官方 `https://magnitude.dev/install.ps1`（`irm | iex`）+ `MAGNITUDE_RELEASE_BASE_URL`；界面提示「官方安装脚本要能访问 magnitude.dev 和 GitHub」 |
| 程序位置 | `%LOCALAPPDATA%\LocModelData\magnitude`（推断） | **`%LOCALAPPDATA%\Programs\Magnitude CLI`**（实测存在，内含 `magnitude.exe` 197,424 B，mtime 2026-12-12） |
| 版本滚动 | `magnitude-incoming-*` / `magnitude-retired-*` | 新增 `.current-*` 语义 + `magnitude-log` |
| 模型清单 | `magnitude-models.json` | 同文件，界面文案「列表已保存到数据目录的 magnitude-models.json」；新增家族白名单语义「…等家族，其他模型请继续用默认的 llama.cpp 引擎」 |
| 服务 | 127.0.0.1:10100 | 同（`http://127.0.0.1:10100`） |

### 3.3 新增子系统位（Windows 不适用，仅需识别）

`mlx_install` / `mlx_download` / `mlx-progress`：Apple MLX 引擎，Windows 下载器仅在版本识别层忽略，不建下载入口。

## 4. 上游发布事实（2026-12-23 最新）

### 4.1 Niko1221/Strata：v0.2.29 → **v0.2.41**

| 项 | v0.2.29（v3.3.0 硬编码） | v0.2.41（最新） |
|---|---|---|
| 资产总数 | 31 | 80 |
| Windows 资产 | 10 | 42+ |
| App | Strata-0.2.29-windows-x64-setup.exe 104,398,241 B | Strata-0.2.41-windows-x64-setup.exe 103,099,217 B + `.sig` |
| control | strata-control-0.1.78-windows-x86_64.zip 63,667,055 B | strata-control-0.1.93-windows-x86_64.zip 65,514,340 B |
| 引擎家族 | q4-lite 单族 | engine / q4-lite / dsv41 / glimmer / nemochonk（0.1.93）+ hy4 / inkling2 / ling32（0.1.83，tag v0.2.33） |
| 后端 | cuda12 / cuda13 / hip / sycl | 同上，每家族 4 个后端 |
| feed | strata-feed.json 59,231 B | strata-feed.json 83,328 B + `.sig`；schema_version=1、channel=stable、sequence=167 |
| manifest | install-manifest.txt 545 B | 同（内容升级到 control 0.1.93） |

`strata-feed.json` 顶层结构：`app / channel / control / drafters / dsv41 / engine / expires_at / feed / generated_at / schema_version / sequence / shape_engines`。
`shape_engines` 91 包（Windows 37），字段：`shape / backend / archs / build_id / format / size / installed_bytes / sha256 / manifest_sha256 / min_driver / platform / url`。

Windows x64 最新（0.1.93）单包体积区间：engine 65–871 MB、dsv41 455–658 MB、glimmer 20–864 MB、nemochonk 10–836 MB、q4-lite 79–896 MB。

### 4.2 magnitudedev/magnitude：@magnitudedev/cli@0.3.28 → **@magnitudedev/cli@0.3.51**

`magnitude-release.json` 升级到 schemaVersion=2，结构由「assets 列表」改为 `version / tag / acnRevision / sourceCommit / rpc{version,fingerprint} / plugins / artifacts[35]`，artifacts 字段 `id / kind / host / filename / bytes / sha256`。

Windows x64（`host=windows-x64-msvc`）关键资产：

| kind | 文件名 | bytes |
|---|---|---|
| cli | magnitude-cli-windows-x64-msvc.tar.gz | 41,675,895 |
| desktop(cli-only) | magnitude-cli-only-windows-x64-msvc.tar.gz | 170,597,852 |
| acn | magnitude-acn-windows-x64-msvc.tar.gz | 128,679,604 |
| icn-base | magnitude-icn-base-windows-x64-msvc.tar.gz | 189,177,242 |
| desktop | magnitude-desktop-windows-x64-0.3.51.exe | 389,903,120 |

对比 0.3.28：cli 41,656,576→41,675,895；cli-only 95,609,871→170,597,852；acn 53,701,834→128,679,604；icn-base 177,761,719→189,177,242；desktop 254,737,472→389,903,120。

### 4.3 strata 专用模型：`strata-engine/Qwen4-35B-A3B-Strata`（HF，lastModified 2026-12-10）

| 文件 | 字节 | 用途 |
|---|---|---|
| Qwen4-35B-A3B-Compact.strata | 11,489,329,152 | 三档之 Compact |
| Qwen4-35B-A3B-Compact-v3.strata | 15,262,613,504 | Compact v3 |
| Qwen4-35B-A3B-Balanced.strata | 22,636,199,936 | Balanced |
| Qwen4-35B-A3B-Balanced-v3.strata | 24,869,666,816 | Balanced v3 |
| Qwen4-35B-A3B-Ultra.strata | 28,078,309,376 | Ultra |
| Qwen4-35B-A3B-PLE-Q4.gguf | 11,520,226,288 | PLE 查表（Q4） |
| Qwen4-35B-A3B-PLE-Q8_0.gguf | 21,760,423,792 | PLE 查表（Q8_0） |
| Qwen4-35B-A3B-Loop.safetensors | 147,355,424 | 辅助 |
| Qwen4-35B-A3B-Vision.strata | 893,190,144 | 视觉 |
| Qwen4-35B-A3B-MTP.strata | 375,226,368 | MTP |
| tokenizer/{tokenizer.json, tiktoken.model, chat_template.jinja, tokenizer_config.json, generation_config.json} | 18,254,482（合计） | 分词器 5 文件 |

仓库自带 `SHA256SUMS.txt`（8 条权重）+ `tokenizer/SHA256SUMS.txt`，可用于校验。

## 5. 磁盘现场（本机）

| 路径 | 状态 |
|---|---|
| `C:\Users\jiasi\AppData\Local\LocModelData` | 存在（comfyui / convert / engines / h3video / lipsync / magnitude / skills） |
| `...\LocModelData\strata` | **不存在**（本机未安装 strata） |
| `...\LocModelData\magnitude\downloads` | 存在但为空 |
| `C:\Users\jiasi\AppData\Local\Programs\Magnitude CLI\magnitude.exe` | 存在（197,424 B） |
| `...\LocModelData\engines` | b12099-cpu、b12100-cpu、b12647-cpu、b12647-vulkan、b13171-cpu、downloads、sd、engine.json |

## 6. v3.3.0 在 3.9 上的实际缺陷

1. **版本识别**：`Detect` 无 3.9 分支，exe 版本号 3.9.0 无法命中任何已知档位（`Normalize("3.9")` 落到默认 3.8），特征串判定也会把 3.9 认成 3.8（同样含 `strata_install` / `magnitude_install`）。
2. **strata 清单过期**：硬编码 v0.2.29 / control 0.1.78；实际最新 v0.2.41 / control 0.1.93，且单族模型已扩到 5 个家族 × 4 后端。
3. **strata 专用模型缺位**：v3.3.0 完全没有 Qwen4-35B-A3B 三档模型的下载与校验能力，而 3.9 的 strata 必须配该模型才能跑（界面文案「软件会把模型本体、查表文件和分词器一起下载」）。
4. **magnitude 清单过期**：硬编码 0.3.28 且按「assets 列表」命名；0.3.51 已改为 `artifacts` + `kind/host` 结构，旧命名规则会全部 404。
5. **magnitude 路径分析错位**：v3.3.0 认定根目录为 `%LOCALAPPDATA%\LocModelData\magnitude`；3.9 实际程序落在 `%LOCALAPPDATA%\Programs\Magnitude CLI`，只认旧路径会误报「未安装」。
6. **signed feed 无感知**：3.9 会校验 feed 签名并在版本过旧时自动更新，下载器若按旧 tag 提供资产，装完会被主程序再升一次。
