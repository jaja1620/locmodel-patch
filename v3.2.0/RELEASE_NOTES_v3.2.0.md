# LocModel 模型下载器 v3.2.0

适配 LocModel 3.7.1。本版仅扩下载器自身适配层，下载内核（分片 / 续传 / 校验 / 站点回落）零改动。

## 一、版本适配

| 项目 | v3.1.5 | v3.2.0 |
| --- | --- | --- |
| 支持档位 | 3.6.5 / 3.6 / 3.5 / 3.3 / 3.1 | 3.7.1 / 3.6.5 / 3.6 / 3.5 / 3.3 / 3.1 |
| 默认档位 | LocModel 3.6.5 | LocModel 3.7.1（默认） |
| 程序数据目录 | `%LOCALAPPDATA%\LocModel` | `%LOCALAPPDATA%\LocModelData`（旧目录兜底） |
| 有声视频子系统 | 无 | 已纳管 |
| 3.7.1 新增配置字段 | 不识别 | 只读展示 |

档位判定：exe 版本号 3.7.x 归一为 3.7.1，界面下拉显示「LocModel 3.7.1（默认）」。

## 二、修复项

1. **数据目录读取（D1）**：3.7.1 起数据目录由 `LocModel` 更名为 `LocModelData`，旧版只认旧路径，导致 models_dir / hf_mirror / accel_lines / lipsync_variant 全部读不到并显示「默认目录未知」。现候选顺序为 `LocModelData` → 旧 `LocModel` → 各盘同级路径，并支持 `portable.txt` 便携模式与 `.migrated` 迁移来源标注。
2. **对口型根目录（D2）**：由硬编码 `%LOCALAPPDATA%\LocModel\lipsync` 改为跟随实际程序数据目录。
3. **档位表（D3）**：新增 3.7.1 档与能力位（HasLipsync / HasH3Video / DataDirName）。
4. **配置只读查看（D4）**：新增「程序数据目录 / 便携模式 / 迁移来源」三行，并单列「3.7.1 新增字段」段（perf_fa、perf_kv、perf_spec、auto_restart、gpu_override、gpu_devices、custom_args、safe_levels、no_fit、no_spec、imported、account_extra、tps_records、tps_cal_v、ui_zoom、lan_access、img_remote 等，只读）。
5. **半成品扫描（D6）**：扫描范围覆盖 `LocModelData\h3video`。
6. **模型快照（D7）**：文本模型快照同步 3.7.1 实测 slug。

## 三、新增：有声视频模型面板

- 入口：主界面「有声视频模型」按钮。档位不支持时按钮给出切换提示，不静默失效。
- 权重来源：HuggingFace `nihui-szyl/h3-ncnn`，经「下载站点」栏位下载，镜像不可用时由内核站点回落处理。
- 分档下载：
  - 核心组 11 个文件，约 67 GB（MiniMax-H3 ref2va 主链路）；
  - 完整组 43 个文件，约 192 GB（追加 text_encoder、vae decoder、fl2va、vision、processor 等）。
- 程序包：`h3-ncnn-vulkan-20261127-windows.zip`（13,267,952 字节），来源 GitHub release `nihui/h3-ncnn-vulkan` tag `20261127`。国内镜像地址仅做运行期探测，探测不通过自动回退官方源并在日志标注原因；不硬编码失效地址。程序包只下载不解包。
- 面板能力：权重目录 / 程序包目录浏览、档位选择、勾选下载、结构自检、进度与逐文件大小比对（[有] / [缺] / [不完整]）、残留 `.part` 提示。
- 落盘位置：权重 `{模型保存位置}\h3video\h3\...`，程序包 `{程序数据目录}\h3video\`。

## 四、验证

- 自检：`--selftest` 退出码 0，`selOk=31 selFail=0`，历史用例 `v3.1.2 10/10`、`v3.1.3 9/9` 全部通过。档位切到 3.6.5、3.1 后各自退出码 0。
- 端到端（本地 HTTP 服务模拟 HF 与 GitHub，14 项断言全部通过）：权重多文件下载、服务端断流后的 Range 续传（起点 4,194,365 字节）、`.part` 清理、程序包大小校验、大小不符时保留文件、全源不可用时返回失败不抛异常、重复运行幂等、清单 core=11 / full=43。
- 界面核对：窗口标题 `LocModel 模型下载器 v3.2.0`，按钮含「有声视频模型」，档位下拉默认 `LocModel 3.7.1（默认）`。
- 内核冻结：`Downloader.cs`、`SiteProbe.cs` 与 v3.1.5 逐字节一致（SHA-256 前 12 位 `15B04B10A3D0` / `1915B5167DD4`）。

## 五、已知限制

- 有声视频权重体积大（完整组约 192 GB），下载前请确认目标盘剩余空间；推荐先下核心组。
- 国内镜像对 `nihui-szyl/h3-ncnn` 存在 308 重定向，实际走官方域名；速度受网络影响。
- modelscope 上该子系统的镜像目录已被源方删除，本版不做硬编码，仅在运行期探测。
- 本下载器不改写 LocModel 的 `settings.json`、`comfy_dir`、`images_dir`；版本选择只写 exe 同目录的 `LocModel下载器_版本配置.txt`。

## 六、回滚

- 删除 `H3Catalog.cs` / `H3Engine.cs` / `H3Form.cs`，还原 `MainForm.cs` 内 `// ===== v3.2.0 h3-begin … h3-end =====` 标记块，即可退回到无有声视频面板的状态。
- 整体回退：直接用 v3.1.5 目录内的 exe 覆盖即可，两版互不依赖。

## 七、资产

| 资产 | 说明 |
| --- | --- |
| `LocModel-Downloader-v3.2.0.exe` | 主程序（.NET Framework 4.x，单文件） |
| `locmodel-downloader-v3.2.0-src.zip` | 完整源码与回归脚本 |
