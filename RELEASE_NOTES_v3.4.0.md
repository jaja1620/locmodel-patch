# LocModel 模型下载器 v3.4.0

适配 LocModel 3.9，承接 v3.3.0 的引擎子系统框架，把 **strata / magnitude 两条引擎链路整体升级到 3.9 实际使用版本**，并新增 **Strata 专用模型面板**（Qwen4-35B-A3B-Strata 五档下载 + 路径分析）。下载内核（分片 / 续传 / 校验 / 站点回落）与站点探测内核零改动。

## 一、版本适配

| 项目 | v3.3.0 | v3.4.0 |
| --- | --- | --- |
| 支持档位 | 3.8 / 3.7.1 / 3.6.5 / 3.6 / 3.5 / 3.3 / 3.1 | **3.9** / 3.8 / 3.7.1 / 3.6.5 / 3.6 / 3.5 / 3.3 / 3.1 |
| 默认档位 | LocModel 3.8（默认） | **LocModel 3.9（默认）** |
| 引擎子系统（strata / magnitude） | 已纳管（按 3.8 清单） | **按 3.9 清单重建 + 家族矩阵 + 专用模型** |
| 有声视频（H3）子系统 | 已纳管 | 已纳管 |
| 对口型（InfiniteTalk）子系统 | 已纳管 | 已纳管 |
| 程序数据目录 | `%LOCALAPPDATA%\LocModelData` | 同（旧 `LocModel` 兜底不变） |

档位判定：`Normalize()` 把 `3.9.x` / `v3.9` / `3.9.0-beta` 归一为 `3.9`，并把未知高版本（如 `9.9`）兜底到 `3.9`；`Detect()` 先按 exe 版本号命中 3.9，版本号缺失时按新增内嵌特征串兜底判定，且 `STRATA_QWEN4_SOURCE` / `strata_installed` / `Qwen4-35B-A3B` 三条串**优先于** 3.8 判定（3.8 也含 `strata_install`，否则会误判）。界面下拉显示「LocModel 3.9（默认）」。

## 二、取证依据（本机 LocModel 3.9.0）

| 项目 | 实测值 |
| --- | --- |
| 主程序 | `D:\Users\jiasi\AppData\Local\LocModel\LocModel.exe` |
| 大小 / 时间 | 32,897,848 B / 2026-12-22 22:13:20 |
| FileVersion / ProductVersion | 3.9.0 / 3.9.0 |
| 注册表 | DisplayName=LocModel、DisplayVersion=3.9.0、InstallLocation=`d:\Users\jiasi\AppData\Local\LocModel` |
| 数据目录 | `C:\Users\jiasi\AppData\Local\LocModelData` |
| `settings.json` | 40 字段，与 3.8 同构，无 strata/magnitude 新增字段 → 能力位不变 |
| `catalog.json` | 8033 B / 19 字段 / 16 文本模型，version=20261027，m1 / m2 / get 三端点一致 → 文本模型层无变化 |

结论：3.9 的差异**不在**文本模型层，全部集中在**引擎子系统**与新增子系统位。完整差异表见仓库 `v3.4.0/evidence/DIFF-v3.9.md`。

## 三、Strata 引擎（`Niko1221/Strata`，tag `v0.2.41`）

v3.3.0 硬编码 v0.2.29 / control 0.1.78，已整体过期。v3.4.0 按 3.9 的 signed feed 事实重建清单：

| 项 | v3.3.0 | v3.4.0 |
| --- | --- | --- |
| 版本 / control | v0.2.29 / 0.1.78 | **v0.2.41 / 0.1.93** |
| 资产总数 | 31 | 80（Windows 42+） |
| 家族（shape） | q4-lite 单族 | **engine / q4-lite / dsv41 / glimmer / nemochonk（0.1.93）+ hy4 / inkling2 / ling32（0.1.83）** |
| 后端 | cuda12 / cuda13 / hip / sycl | 同上，每家族 4 后端 |
| 安装脚本 | `install.ps1`（`STRATA_FEED`） | 同机制 + **signed feed**（`strata-feed.json` + `.sig`，schema_version=1、channel=stable、sequence=167） |
| 清单规模 | 10 文件 | **45 文件 / 11 组，合计 2,403,112,779 B（≈2.24 GiB）** |

落盘 `<程序数据目录>\strata`。App 体 103,099,217 B（`Strata-0.2.41-windows-x64-setup.exe`，sha256 前缀 `51fd1e9511`）、control 65,514,340 B，其余为家族引擎包（单包 10 MB–871 MB 区间）。

signed feed 已纳入认知：3.9 会校验 feed 签名并在本机版本过旧时自动更新，因此下载器只提供**当前 tag 的资产**，不再提供旧链资产；`strata-feed.json` 的 `app.sha256` 与 `latest.json` 一致（`51fd1e95…d43de`）。

## 四、Magnitude 引擎（`magnitudedev/magnitude`，tag `@magnitudedev/cli@0.3.51`）

| 项 | v3.3.0 | v3.4.0 |
| --- | --- | --- |
| 版本 | 0.3.28 | **0.3.51** |
| release.json 结构 | `assets` 列表 | **schemaVersion=2：`version / tag / acnRevision / sourceCommit / rpc / plugins / artifacts[35]`** |
| 资产命名依据 | 按 assets 名 | 按 `artifacts[].{id,kind,host,filename,bytes,sha256}` |
| 安装方式 | launcher 直下 | 官方 `https://magnitude.dev/install.ps1`（`MAGNITUDE_RELEASE_BASE_URL` 指向上游） |
| 程序位置 | 仅 `%LOCALAPPDATA%\LocModelData\magnitude` | **并认 `%LOCALAPPDATA%\Programs\Magnitude CLI`** |
| 清单规模 | 6 文件 | **6 文件 / 2 组，合计 920,044,429 B（≈877 MiB）** |

Windows x64（`host=windows-x64-msvc`）关键资产：`magnitude-cli` 41,675,895 B、`magnitude-cli-only`（desktop/cli-only）170,597,852 B、`acn` 128,679,604 B、`icn-base` 189,177,242 B、`magnitude-desktop` 389,903,120 B。

旧命名规则在 0.3.51 下会全部 404，因此 URL 生成改为 artifacts 驱动；同时保留 legacy URL 形态（`EngLegacyUrl` 自检项覆盖）。

## 五、新增：Strata 专用模型面板

3.9 的 strata 必须配 `strata-engine/Qwen4-35B-A3B-Strata` 才能跑（主程序文案：「软件会把模型本体、查表文件和分词器一起下载」）。v3.3.0 完全没有这条链路，v3.4.0 新增独立面板（引擎子系统内「Strata 专用模型…」入口，仅 3.9 档位可用）。

| 档位 | 组成 | 合计 |
| --- | --- | --- |
| tier-compact | `Qwen4-35B-A3B-Compact-v3.strata`（15,262,613,504 B）+ `PLE-Q4.gguf`（11,520,226,288 B）+ tokenizer | 26,800,993,692 B |
| tier-balanced | `Balanced-v3.strata`（24,869,666,816 B）+ `PLE-Q4` + tokenizer | ≈36.4 GB |
| tier-ultra | `Ultra.strata`（28,078,309,376 B）+ `PLE-Q8_0.gguf`（21,760,423,792 B）+ tokenizer | ≈49.9 GB |
| tier-extra | Vision 893,190,144 B、Loop 147,355,424 B、MTP 375,226,368 B、MTP-ptq 375,226,368 B、SHA256SUMS、README、assets | ≈1.79 GB |
| tier-legacy | `Compact.strata`（11,489,329,152 B）、`Balanced.strata`（22,636,199,936 B） | ≈34.1 GB |

- 去重后 **25 个文件**（tokenizer 在三档间重复，原始 38 条，收敛 25），全量 **137,425,942,488 B（≈128 GiB）**。
- 默认**不勾选任何档位**（单档几十 GB，避免误触），SHA256 校验默认开启。
- 落盘 `<程序数据目录>\strata\models\Qwen4-35B-A3B-Strata`，走站点回落（默认 `hf-mirror.com`），URL 形态 `{site}/strata-engine/Qwen4-35B-A3B-Strata/resolve/main/{RelPath}`。
- 路径分析为纯只读四态：`[存在]` / `[缺失]` / `[大小不符]` / 汇总报告，不写任何 LocModel 配置。

## 六、路径分析增强

- 每个引擎同时分析「数据目录根」与「系统安装目录」两处：strata 认 `%LOCALAPPDATA%\Programs\Strata`（官方 setup 默认位，本机未安装），magnitude 认 `%LOCALAPPDATA%\Programs\Magnitude CLI`（**本机实测存在**，`magnitude.exe` 197,424 B）。
- 命中可执行文件时额外记录一行（`命中` + 字节数），并在根目录缺失但系统目录存在时给出结论「未纳入本目录（系统另有安装）」，避免 3.9 下误报「未安装」。
- 运行时痕迹探测：strata 查 `strata.cmd` / `strata-log` / `already on this computer` / 兄弟目录 `locmodel-strata-*`；magnitude 查 `magnitude-launcher.exe` / `magnitude-models.json` / 兄弟目录 `.current-*`、`magnitude-incoming-*`。
- 树内扫描限 4 层、单文件名最多 3 命中，10 万文件目录下不阻塞 UI。

## 七、验证记录

编译：`csc` EXIT=0，仅 `MainForm.cs` 1816–1828 行 13 条 CS0429（不可达代码，自检分支保留，属预期）。

| 验证项 | 结果 |
| --- | --- |
| `--selftest` 全量 | **selOk=34 selFail=0**，AllCount=34、image=18、text=16、specRows=16、overlap=0 |
| 版本策略 | VerPolicy=OK，Versions=[3.9,3.8,3.7.1,3.6.5,3.6,3.5,3.3,3.1]、Default=3.9 |
| 引擎版本门控 | EngVersionGate=OK：3.9=True/True/True/True、3.8=True/True/False/False、3.7.1=False/False |
| 引擎清单 | EngCatalog=OK：strata 45 文件/11 组、magnitude 6 文件/2 组、合计 51 |
| 引擎字节 | EngBytes=OK：strataCore=111,290 / strataControl=65,514,340 / strataFamEngine=2,337,487,149 / magnitudeCore=41,686,611 / magnitudeExtra=878,357,818 |
| URL 生成 | EngUrl=OK、EngLegacyUrl=OK |
| 路径分析 | EngAnalyze=OK（strata=未安装/0of45；magnitude=目录存在但清单文件缺失/0of6） |
| 专用模型清单 | EngModels=OK：tiers=5、files=25、defaultOn=0；EngModelsBytes=OK：compact=26,800,993,692、all=137,425,942,488 |
| 3.9 判定 | EngDetect39=OK → 3.9（exe 版本号 3.9.0）；Detect=3.9 |
| 档位回归 | 3.6.5 → selOk=34 selFail=0；3.1 → selOk=28 selFail=0（能力位递减，预期） |
| GUI 冒烟（面板级） | `tools\StrataModelsE2E.cs`：**ok=17 bad=0**，覆盖 Strata 专用模型面板（title / 5 档勾选框 + SHA 校验勾选 / 25 文件 / 默认 0 勾选 / 控件清点 / 截图）与引擎面板（切 strata 生成 11 组勾选、切 magnitude 生成 2 组、含「Strata 专用模型」按钮、截图） |
| 主窗标题 | 进程主窗标题实测 `LocModel 模型下载器 v3.4.0` |

证据：`v3.4.0/evidence/`（selftest-v3.4.0.txt、selftest_3.6.5.txt、selftest_3.1.txt、e2e-strata-models.txt、gui-engines.png、gui-strata-models.png、gui-smoke-v340.txt、DIFF-v3.9.md、两份上游 release JSON）。

## 八、已知局限

1. **Strata 家族矩阵为静态清单**：45 文件按 v0.2.41 时点固化，上游新增 shape 需再发版；feed 自身可在线升级的部分（signed feed 通道）不在下载器职责内。
2. **Strata 专用模型的 tokenizer 去重计数**：自检输出的 `tokenizerDup=18` 与原始条目 38 的差值是三档重复计数的副产物，仅在自检展示层，不影响实际下载集合（25 文件）。
3. **Magnitude `desktop` / `acn` 等大包**：单包最大 389,903,120 B，仍走单文件 Range 续传，不做分片；弱网下恢复点粒度较大。
4. **MLX 子系统**（`mlx_install` / `mlx_download` / `mlx-progress`）为 Apple 平台能力，Windows 侧仅在版本识别层忽略，不建下载入口。
5. **旧版不废弃**：v3.3.0 及更早的目录、资产、Release 全部保留，仅通过新版 Latest 标记切换默认推荐位。

## 九、产物与校验

| 文件 | 大小 | SHA-256 前 16 位 |
| --- | --- | --- |
| `LocModel-Downloader-v3.4.0.exe` | 382,464 B | `2CA9D8CE9EF24F08` |
| `locmodel-downloader-v3.4.0-src.zip` | 211,020 B | `34D54CB02CBD2A5B` |

目录结构：`v3.4.0/`（`src\` 29 个 .cs + `LocModel下载器_v3.4.0.exe` + `tools\` 10 个脚本与端到端程序源码 + `evidence\` + `dist\`）。

源码包内容：29 个 `.cs` 平铺 + `tools/` 下 10 个文件（gui_smoke.ps1、gui_smoke_v340.ps1、gui_shot2.ps1、gui_shot3.ps1、H3E2E.cs、StrataModelsE2E.cs、lip_regress.py、mirror_check.py、range_server.py、segtest_server.py），共 39 个条目。

冻结内核校验：`Downloader.cs` = `15B04B10A3D0`（前 12 位）、`SiteProbe.cs` = `1915B5167DD4`（前 12 位），与 v3.3.0、`baseline-v3.2.0` 完全一致，未改动一行。

回滚：删除 `EnginesCatalog.cs` / `EnginesEngine.cs` / `EnginesForm.cs` / `StrataModelsCatalog.cs` / `StrataModelsForm.cs`，还原 `MainForm.cs` 中 `engines-` 标记块与 `LocModelProfile.cs` 的 3.9 分支，即回到 v3.3.0 行为。
