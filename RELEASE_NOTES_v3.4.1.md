# LocModel 模型下载器 v3.4.1

v3.4.0 的缺陷修复版。修掉 **图像/视频模型清单解析**的三类根因，并补齐 3.9 新增模型在 LocModel 侧的落盘目录对齐。下载内核（分片 / 续传 / 校验 / 站点回落）与站点探测内核零改动，引擎子系统、Strata 专用模型面板、有声视频与对口型子系统保持 v3.4.0 行为。

## 一、缺陷与根因

| # | 缺陷 | 现场表现 | 代码根因 | 受影响模型 |
| --- | --- | --- | --- | --- |
| 1 | 仓库名尾缀被截断 | `realrebelai/KREA-2_GGUFs` 被解析成 `KREA-2_GGUF`，仓库 401，5 个量化档全部「主文件定位失败」 | `TokRepoRx` 尾缀白名单只有 `GGUF/gguf/Repackaged/repack`，懒惰匹配在 `GGUF` 处收口，丢掉复数 `s` | krea-2-turbo |
| 2 | owner 串味 | 依赖仓库解析成 `ggufComfy-Org/Wan_2.1_ComfyUI_repackaged`（401） | 正则起点无边界约束，允许从 `xxx.gguf` 的尾巴起算 owner | krea-2-turbo |
| 3 | 非 GGUF 尾缀主仓库不被识别 | `Comfy-Org/MOSS-Image`、`OpenMOSS-Team/MOSS-Image-Base` 未成 token，其下 VAE 被归并到上一个仓库 `unsloth/Qwen3.5-9B-GGUF`（404），tokenizer 条目整条丢失 | 依赖识仓完全依赖尾缀白名单 | moss-image |
| 4 | 依赖丢子路径 | `InfiniteTalk/xxx.gguf`→`xxx.gguf`、`split_files/vae/xxx`→`xxx`、`vae/flux2-vae`→`flux2-vae` 全部 404 | `FileTokens()` 只保留 basename | moss-image、krea-2-turbo、wan2.1-i2v-14b-480p |
| 5 | 成对粘连未切分 | 依赖名出现 `..._bf16.safetensorslightx2v_..._bf16.safetensors` 这类假文件（404） | exe 内清单为「源路径 + 目标落盘路径」成对粘连，解析未按首个扩展名截断 | wan2.1-i2v-14b-480p |
| 6 | slug 与 LocModel 目录名不一致 | 下载器写 `image\krea-2-gguf\`、`image\moss-image-sft\`，LocModel 只认 `image\krea-2-turbo\`、`image\moss-image\` | `SlugFromRepo` 只剥 `-GGUF`（连字符），对 `_GGUFs` 无效；`SlugFix` 映射表停在 3.5 时代 | krea-2-turbo、moss-image |
| 7 | BASE/TURBO 档位歧义（本次新发现） | 主文件会下成 `Krea-2-Base-Q4_K_M.gguf`（Base 版）而非 Turbo 版 | 仓库同时有 `BASE/`、`TURBO/` 两套同量化档文件，匹配到多个时按「名字最短」取一个，Base 更短 | krea-2-turbo |

## 二、修复内容

| 改动点 | 文件 | 做法 |
| --- | --- | --- |
| 仓库锚点正则 | `CatalogService.cs` | 尾缀补 `GGUFs / Gguf`；起点加后顾断言 `(?<![A-Za-z0-9_\.\-])`，禁止从 `.gguf` 尾巴起算 owner |
| 依赖文件识别 | `CatalogService.cs` | `TokFileRx` 允许仓库内子路径（`a/b/c.gguf`），并把 `json/pth/model` 纳入 |
| 成对粘连切分 | `CatalogService.cs` | 新增 `FirstExtEnd()`，按首个扩展名截断，保留源路径、丢弃目标路径 |
| 子路径保留 | `CatalogService.cs` | `FileTokens()` 不再剥目录 |
| slug 映射 | `CatalogService.cs` | `SlugFix` 补 `krea2ggufs / krea2gguf / krea2turbo → krea-2-turbo`、`mossimagesft / mossimage → moss-image`、`wan21i2v14b480p`、`sulphur3`、`umt5xxlencoder` |
| 权威依赖表 | `CatalogService.cs` | 新增 `DepsFix`：3.9 新增三条模型的依赖逐条写死（表内每项已在 HF 上 HEAD 校验 200），表未覆盖的 15 条老模型行为完全不变 |
| 主文件模板修正 | `CatalogService.cs` | 新增 `MainTplFix`：`realrebelai/KREA-2_GGUFs → TURBO/Krea-2-Turbo-{q}.gguf`，走「精确路径存在性校验」分支锁定 Turbo 版 |
| 依赖落盘目标 | `Models.cs` / `MainForm.cs` | `QuantFile` 增 `TargetRel`；非空时按 LocModel 期望相对路径落 `image\<id>\<TargetRel>`（如 `t5/t5_fp8.safetensors`、`gguf/Wan2_1-InfiniteTalk_Single_Q4_K_M.gguf`），为空仍落 `image\common\` |
| 自检回归 | `MainForm.cs` | 新增 `ImgFix.*` 六项断言：Repo / Slug / Quants / Deps / StrayDep / Tpl |
| 自检噪声 | `MainForm.cs` | 单实例互斥断言在「外部实例已持锁」时记 `SKIP` 而非 `FAIL`（用户开着下载器时跑 `--selftest` 不再误报） |

## 三、全量审计（18 条图像/视频模型）

审计口径：每条模型的 **主仓库存在性 + 每一个量化档的主文件 URL + 每一个依赖 URL** 全部 HEAD 校验，并要求落盘目录与 LocModel 命名一致。

| 时点 | 模型数 | 缺陷模型 | 缺陷明细 |
| --- | --- | --- | --- |
| v3.4.0（改前） | 18 | **3** | krea-2-gguf（repo 401 + 5 档全空 + 依赖 401）、moss-image-sft（VAE 404）、wan2.1-i2v-14b-480p（3 条依赖 404） |
| v3.4.1（改后） | 18 | **0** | — |

改后下载计划共 **110 条**（主文件 + 依赖），URL 全部 200；18 条落盘目录全部与 LocModel 一致：

```
qwen-image-2.1 / z-image-turbo / qwen-image / qwen-image-edit / flux1-schnell / flux2-klein-4b
wan2.1-t2v-1.3b / wan2.2-ti2v-5b / wan2.2-i2v-a14b / ltx-2.3 / minimax-h3 / minimax-h3-image
minimax-h3-ref / wan2.1-i2v-14b-480p / krea-2-turbo / moss-image / umt5-xxl-encoder / sulphur-3
```

关键三条的最终计划（节选）：

| 模型 | 主文件 | 落盘 | 依赖 |
| --- | --- | --- | --- |
| krea-2-turbo | `TURBO/Krea-2-Turbo-Q3_K_M / Q4_K_M / Q5_K_S / Q6_K / Q8_0.gguf` | `image\krea-2-turbo\` | `Qwen/Qwen3-VL-4B-Instruct-GGUF`（common）、`Comfy-Org/Wan_2.1_ComfyUI_repackaged::split_files/vae/wan_2.1_vae`（common） |
| moss-image | `MOSS-Image-SFT-Q3_K / Q4_K / Q6_K / Q8_0.gguf` | `image\moss-image\` | `unsloth/Qwen3.5-9B-GGUF`（common）、`Comfy-Org/MOSS-Image::vae/flux2-vae`（common）、`OpenMOSS-Team/MOSS-Image-Base::tokenizer/tokenizer.json`（common） |
| wan2.1-i2v-14b-480p | `wan2.1-i2v-14b-480p-Q4_K_M.gguf` | `image\wan2.1-i2v-14b-480p\` | `Kijai/WanVideo_comfy_GGUF::InfiniteTalk/...`→`gguf\`、`Kijai/WanVideo_comfy::Lightx2v/...`→平铺、`Comfy-Org/Wan_2.1_ComfyUI_repackaged::split_files/text_encoders/umt5_xxl_fp8_e4m3fn_scaled`→`t5\t5_fp8.safetensors` |

## 四、验证

| 项目 | 结果 |
| --- | --- |
| 编译 | `csc` EXIT=0（零错误零警告） |
| `--selftest` | EXIT=0，`selOk=34 selFail=0 specRows=16 overlap=0` |
| `ImgFix.*` 回归 | Repo / Slug / Quants / Deps / StrayDep / Tpl 六项全 OK |
| 清单基线 | `VerPolicy=OK`、`Detect=3.9`、`EngVersionGate=OK 3.9=True/True/True/True` |
| 按钮态与单实例 | `v312.sum ok=10 fail=0`、`v313.sum ok=8 fail=0`（互斥项因外部实例持锁记 SKIP） |
| GUI | 主窗标题实测「LocModel 模型下载器 v3.4.1」，默认档「LocModel 3.9（默认）」 |
| 冻结内核 | `Downloader.cs=15B04B10A3D0`、`SiteProbe.cs=1915B5167DD4`，与 v3.4.0 逐字节一致 |

## 五、使用提示

1. 若此前用 v3.4.0 下过 krea / moss，文件会落在 `image\krea-2-gguf\`、`image\moss-image-sft\`（LocModel 不扫描）。改用 v3.4.1 重下会自动落到正确目录；已下的 `Krea-2-Turbo-Q*.gguf`、`MOSS-Image-SFT-Q*.gguf` 可直接移动过去复用（`.part` 半成品也能续传，前提是文件名一致）。
2. v3.4.0 会误选 `BASE/` 的 Krea-2-Base 系列，即使放进正确目录 LocModel 也可能起不来；v3.4.1 已锁定 `TURBO/`。
3. `image\common\` 里的文本编码器 / VAE / tokenizer 是跨模型共享，缺失时它会重新下载，不要手工清空。

## 六、防复发约定（下次升级 LocModel 必做）

1. 新版 LocModel 出来后，先跑 `tools\ProbeAudit41.cs`（编译后 `ProbeAudit41.exe <LocModel.exe> <模型目录> <out.json>`）导出全量清单。
2. 对导出的每一条做主仓库 200 / 每个量化档 200 / 每个依赖 200 校验，**任一非 200 视为阻塞项**，不得发布。
3. 新模型的 slug 必须与 LocModel 侧目录命名逐一比对（LocModel 内嵌 id 去下划线换连字符，如 `moss_image → moss-image`、`krea_2_turbo → krea-2-turbo`）。
4. 仓库同时有多个子目录同量化档（如 `BASE/` 与 `TURBO/`）时，必须用带子路径的主文件模板锁定，不能依赖名字启发式。
5. 以上四项已固化为 `--selftest` 的 `ImgFix.*` 六项断言，编译后自检不过就不进打包环节。

## 七、产物

| 文件 | 大小 | SHA-256（前 16 位） |
| --- | --- | --- |
| `LocModel-Downloader-v3.4.1.exe` | 363,008 B | `A4938D352330428C` |
| `locmodel-downloader-v3.4.1-src.zip` | 220,408 B（41 条目：29 个 `.cs` 平铺 + `tools/` 12 个） | `1E68C388266B761B` |

## 八、兼容性

- 支持的 LocModel 档位不变：3.9（默认）/ 3.8 / 3.7.1 / 3.6.5 / 3.6 / 3.5 / 3.3 / 3.1。
- 只读 LocModel 的 `settings.json`，不写回；引擎与专用模型面板只做路径分析，不写任何 LocModel 配置。
- 依赖 `hf-mirror.com`（可在「下载站点」栏位换成自定义站点）；仓库结构一律按运行期 HF 文件清单解析，不硬编码文件名。
