# WTIO Unified Touch Fix

> **Archived / 已归档** — 本仓库针对 Waylith **0.0.47**，其修复已由开发者内嵌至游戏内的
> `PortUI.Wtio.*`。自 **Waylith 0.0.58** 起，请使用新仓库：
> **https://github.com/SleepSheepQwQ/rimworld-waylith-edge-touchfix**
>
> This repository targets Waylith **0.0.47**; its fixes are embedded into the game as
> `PortUI.Wtio.*`. From **Waylith 0.0.58** onward, use the new repository:
> **https://github.com/SleepSheepQwQ/rimworld-waylith-edge-touchfix**

Runtime Harmony repair layer for **RimWorld 1.7** on **Waylith Android 0.0.47**. Current package: **1.27.4**. Runtime-only; no game DLL is replaced, and file logging is off by default.

### Call chain and fix points

```text
Android touch -> Ports1de.TouchGestureEngine -> Ports1de.TouchSignal
  -> PortUI.MobileTouchInput.Enqueue -> locked queue
  -> MobileTouchInput.Process -> UI / map action
```

- **Menu position:** `FloatMenu.SetInitialSizeAndPosition` normally reads the virtual cursor. Touch-originated menus now use the latest finger point with vanilla offset/clamping; cursor-distance auto-close is disabled so stale touch cursors cannot collapse them.
- **Click-through:** `FloatMenu`/`MainTabWindow` keep `absorbInputAroundWindow=false`. A main-thread guard hit-tests live and recent `Window` rects plus `LegacyMobileControls.UiRegions()`; when UI owns the gesture, PortUI's existing input barrier stops map dispatch.
- **Placement lifecycle:** successful blueprint placement cancels a still-active PortUI `ContextualActionToolbar` with `deselect:false`; direct placement paths cannot leave the toolbar or dragger active, while continuous placement state remains untouched.
- **Other fixes:** tooltips/cursor lifecycle, precise selection, checkboxes, optional IME recovery, developer tools, building double-tap selection, and English / 简体中文 / Русский settings.

**Languages:** [English](#lang-en) · [简体中文](#lang-zh) · [Русский](#lang-ru)

<a id="lang-en" name="lang-en"></a>

## English

### Status

- Target line: Waylith 0.0.47; version `1.27.4`.
- The always-on `ci` workflow builds the mod, runs pure-logic and host-assertion checks, and runs `contract-0047` against the real 0.0.47 DLLs.
- The `headless` workflow boots the real managed host with the mod enabled and checks mod loading and target resolution. Stock CoreCLR does not support MonoMod detours, so actual Harmony patch execution still needs a device.
- Real-device interaction testing is the final acceptance gate before a release. Do not treat the headless host as a device result.

### Package

| item | value |
|---|---|
| Mod name | `WTIO Unified Touch Fix` |
| packageId | `sleepsheep.waylith.wtio` |
| Assembly | `WTIOUnifiedTouchFix.dll` |
| Target | RimWorld 1.7, Waylith Android port `0.0.47` (`com.ports1de.waylith`) |
| Version | `1.27.4` |
| Build | .NET SDK 10, GitHub Actions |
| License | MIT ([LICENSE](LICENSE)) |

### Install

Unpack `WTIOUnifiedTouchFix.zip` into `Mods/` so the package layout is:

```text
Mods/WTIOUnifiedTouchFix/About/About.xml
Mods/WTIOUnifiedTouchFix/Assemblies/WTIOUnifiedTouchFix.dll
Mods/WTIOUnifiedTouchFix/Languages/<English|ChineseSimplified|Russian>/Keyed/WTIO_Unified.xml
```

Enable the mod and restart the game. Disable the original AgentTouchFix and any standalone WTIO modules before enabling this package. No other prerequisite is required; Harmony 3 ships with the game.

### What it fixes

1. **Developer tools respond to touch** — the tapped cell and position are pinned for the armed tool, long press disarms it, and same-frame double firing is blocked.
2. **Legacy two-finger gesture recovery** — the old `RwHost` engine leaves `state = Ignore` in `SecondUp`, so the mod keeps that marker and re-arms the remaining finger as a pan on its next `Move`. Waylith 0.0.47's `PortUI.dll` instead contains an unreferenced `Ports1de.TouchGestureEngine` and receives semantic signals through `MobileTouchInput.Enqueue`; patching that dead copy would be a false fix, so the switch is `N/A` on 0.0.47.
3. **Tooltip suppression** — tooltips are suppressed from semantic touch state: movement stays suppressed, and only a stationary 500 ms hold allows the tip. Waylith 0.0.47 never moves the virtual cursor off screen (preventing off-screen drag-box origins); legacy `RwHost` keeps optional cursor parking.
4. **Touch menus and UI click-through** — touch-originated `FloatMenu` instances are placed from the latest finger point with vanilla offset/clamping, and cursor-distance auto-close cannot collapse them. Live/recent `Window` rects and PortUI UI regions prevent taps on menus, Architect/Animals, bottom-bar buttons or gizmos from being replayed on the map. Native menu transitions, including opening a material-selection menu, remain untouched; tapping or long-pressing outside an open menu calls `FloatMenu.Cancel()` without clicking through.
5. **Precise entity selection** — enabled by default. A tap on an empty cell skips PortUI's 5×5 / 28.8 px radius search and stays on the tapped cell. The optional `.pick` file can override the mode to `port`.
6. **Checkbox interaction fix** — swallows the port's phantom second press that makes checkboxes snap back.
7. **IME text recovery** — experimental and disabled by default. When enabled and the game restarts, a commit from the same window is accepted if the exact field geometry changed.
8. **Building double-tap selection** — a second tap on the same building within 400 ms selects matching buildings on screen.
9. **Legacy input lifecycle fixes** — mouse-button and held-key release on the older `RwHost` host. On 0.0.47 these switches show `N/A` because `WindowInputBridge.OnFocusChanged` resets `InputSystem` upstream.
10. **Opt-in diagnostic logging** — no log file is created, opened, or written by default. Enabling the Mod settings switch writes rotated 1 MB logs to `/data/data/com.ports1de.waylith/files/game/agenttouchfix.log` and a best-effort copy to `/sdcard/Download/agenttouchfix.log`; disabling it closes both writers immediately. A genuine bootstrap patch failure still appears once in RimWorld's error console.

11. **Ghost designation toolbar cleanup** — after placing a building blueprint, direct placement paths (the precision overlay's Place button and a pending map tap) bypass `ContextualActionToolbar.Apply` and never cancel the toolbar, leaving it Active with its drag box up — the "another finger still holding the screen" feel. After any successful single-/multi-cell designation the mod cancels the toolbar (`Cancel(deselect:false)`) when it is still Active, while keeping the designator selected so continuous placement is preserved. Inert on desktop; the normal Apply path already cleans up after itself.

The mod does **not** include texture/memory governor patches, icon/glyph fixes, or a desktop-RimWorld touch layer. Those are separate concerns or were deliberately removed.

### Settings

The in-game settings UI follows the game language and ships with English, Simplified Chinese, and Russian translations through RimWorld's `Languages/<language>/Keyed/` system; other languages fall back to English. In English the category is **Mod settings → WTIO Unified Touch Fix**:

| Switch | State | Notes |
|---|---|---|
| Checkbox interaction fix | ON | Shows N/A if `Verse.Widgets.ToggleInvisibleDraggable` is absent |
| Experimental IME text recovery (restart required) | OFF | Requires a restart; compiled by default |
| Tooltip suppression | ON | Waylith 0.0.47 suppresses tips without moving the cursor; legacy `RwHost` keeps `park` mode |
| Touch UI click-through protection | ON | Hit-tests live/recent `Window` rects and PortUI UI regions; drops matching map commands |
| Touch menu placement and stable opening | ON | Anchors touch `FloatMenu` instances to the finger point; prevents cursor-distance auto-close |
| Multi-touch / pointer recovery | ON / N/A | Legacy `RwHost` only; N/A on 0.0.47 because its `PortUI` engine has no managed caller |
| Developer tool touch input | ON | Developer-tool tap and long-press handling |
| Building double-tap selection | ON | 400 ms double-tap window |
| Legacy mouse button release | ON / N/A | N/A on 0.0.47 |
| Precise entity selection | ON | Exact-cell selection; `agenttouchfix.pick=port` restores PortUI behavior |
| Legacy input lifecycle recovery | ON / N/A | N/A on 0.0.47; upstream resets input on focus loss |
| Diagnostic file logging (off by default) | OFF | Writes rotated logs only while enabled; no diagnostic files are touched while off |

Advanced startup files live in `/data/data/com.ports1de.waylith/files/game/` and are read once at startup. The `agenttouchfix.*` filenames are retained for upgrade compatibility:

| File | Values | Default | Effect |
|---|---|---|---|
| `agenttouchfix.snap` | `auto` / `always` / `off` | `auto` | Developer-tool target snapping |
| `agenttouchfix.tips` | `park` / `suppress` / `off` | `park` | Tip suppression mode; cursor parking is legacy `RwHost` only |
| `agenttouchfix.pick` | `exact` / `port` | `exact` | Exact-cell selection override |
| `agenttouchfix.diag` | file present | absent | Force diagnostic logging on and mirror info lines to the in-game console (CI/device evidence) |
| `agenttouchfix.notoggle` | file present | absent | Disable the checkbox fix (also `AGENTTOUCHFIX_NOTOGGLE=1`) |

### Verification

- **`ci` (always on):** builds the mod, runs the Harmony generic-prefix probe, runs the touch-UI/menu ownership policy test plus the GUI-button/toggle logic probes, runs host static assertions, and runs `contract-0047` which decompiles the 0.0.47 `PortUI.dll`, `RimWorld.dll`, `UnityStubs.dll`, and `Assembly-CSharp.dll` types and asserts the exact enum, `Window`/`FloatMenu`/`FloatMenuMap`, PortUI UI-region/input-barrier contracts, and method signatures used by the mod.
- **`headless`:** assembles the real managed game host on Linux, uses the real 0.0.47 assemblies under `ci/deps/` (CI-only), explicitly creates `agenttouchfix.diag` to opt into file logging, boots with `WTIO Unified Touch Fix` active, and checks the startup log for mod identity, `TouchSignal` resolution, the explicit pointer-recovery `N/A` marker, the InputSystem cursor backend, and runtime resolution attempts for `WindowStack.WindowStackOnGUI`, `FloatMenu.DoWindowContents`, `FloatMenu.PreOptionChosen` and `MobileTouchInput.Process`. On stock .NET 10 CoreCLR, MonoMod has no detour factory, so Harmony patch failures with that exact cause are reported as a known limitation; actual patch execution remains a device gate.
- **Still required before a release:** real Android device runs with base game, fix-only, diagnostic-only, fix+diagnostic, and a production mod set; the headless harness uses no-op shims for the Android-only `WaylithClr` injection/prepatcher layer, so that layer is not covered there; verify cold start, focus loss, native two-finger behavior and the `N/A` presentation, tooltips, selection, checkboxes, IME, native crash/ANR, blueprint/stuff/zone/fold-out menu placement and no click-through, plus Architect/Animals/bottom-bar/gizmo interaction. After explicitly enabling logging, the device log must contain `TouchSignal observed: <Name>` lines proving the external `MobileTouchInput.Enqueue` bridge is live. The headless host does not prove those interactions.

### Limits

- Waylith 0.0.47 is the supported target; earlier `RwHost` builds use the legacy compatibility paths and are not the primary test target.
- Two-finger pointer recovery is not implemented for 0.0.47; the switch is intentionally `N/A` until a live managed-compatible hook is available.
- Measurement tools, classic touch controls, and sequences of three or more fingers are not fully covered.
- The native mouse buffer has a single slot and can collapse a press/release pair before managed code sees it.
- Device lifecycle and touch-interaction claims remain unverified until the device gate is recorded.

### Repository layout

```text
mod/                         mod source and project (built as WTIOUnifiedTouchFix.dll)
ci/                          contract checks, headless harness, DLL fetch script, CI-only dependencies
ci/deps/                       real 0.0.47 game assemblies used only by the headless host
ci/touchui/                    pure touch-UI/menu ownership policies and CI tests
.github/workflows/ci.yml      build + contract + logic + host assertions
.github/workflows/headless.yml real managed host boots, including mod-load gate
host/                         metadata/static assertions over the real game assemblies
tests/HarmonyProbe/           Harmony binding probes
docs/                         historical loading/icon analysis notes
BUILD.md                      current build and verification record
```

### License

MIT. See [LICENSE](LICENSE). Redistribution and derivative works are allowed provided the copyright and permission notice are retained.

---

<a id="lang-zh" name="lang-zh"></a>

## 中文

### 状态

- 当前目标线：Waylith 0.0.47；版本 `1.27.4`。
- 常驻 `ci` 工作流负责构建、纯逻辑探针、宿主静态断言，以及 `contract-0047` 对真实 0.0.47 DLL 的类型和签名契约检查。
- `headless` 工作流会在真实托管游戏宿主中加载本模组，检查模组加载与目标解析。stock CoreCLR 不支持 MonoMod detour，实际 Harmony 补丁执行仍需要真机验证。
- 发布前仍必须在真实 Android 设备上完成交互矩阵验证，不能把无头宿主结果当作设备结果。

### 安装信息

| 项目 | 值 |
|---|---|
| 模组名 | `WTIO Unified Touch Fix` |
| packageId | `sleepsheep.waylith.wtio` |
| 程序集 | `WTIOUnifiedTouchFix.dll` |
| 目标 | RimWorld 1.7，Waylith Android 移植版 `0.0.47`（`com.ports1de.waylith`） |
| 版本 | `1.27.4` |
| 构建 | .NET SDK 10，GitHub Actions |
| 许可 | MIT（[LICENSE](LICENSE)） |

### 安装

将 `WTIOUnifiedTouchFix.zip` 解压到 `Mods/`，使目录结构为：

```text
Mods/WTIOUnifiedTouchFix/About/About.xml
Mods/WTIOUnifiedTouchFix/Assemblies/WTIOUnifiedTouchFix.dll
Mods/WTIOUnifiedTouchFix/Languages/<English|ChineseSimplified|Russian>/Keyed/WTIO_Unified.xml
```

启用模组并重启游戏。启用前请禁用原版 AgentTouchFix 和独立的 WTIO 模组。不需要额外前置，Harmony 3 随游戏提供。

### 修复内容

1. **开发者工具支持触控**——工具会使用点击的格子和地图位置，长按卸下工具，并防止同帧重复触发。
2. **旧版 `RwHost` 双指手势恢复**——旧引擎在 `SecondUp` 后停留在 `state = Ignore`，模组保留这个标记并在下一次 `Move` 时把剩余手指重新挂成 pan。Waylith 0.0.47 的 `PortUI.dll` 里虽然有同名 `Ports1de.TouchGestureEngine`，但没有任何托管调用方，语义信号实际通过 `MobileTouchInput.Enqueue` 从外部送入；给无调用方的副本打补丁属于假修复，所以该开关在 0.0.47 上明确显示 `N/A`。
3. **提示框抑制**——根据语义触控状态抑制提示框：发生拖动/平移时保持抑制，只有静止按住 500 ms 才允许显示。Waylith 0.0.47 不再把虚拟光标移到屏幕外，避免产生从屏幕外开始的拖拽框；旧 `RwHost` 保留可选的光标停车。
4. **触控菜单与界面防穿透**——触控打开的 `FloatMenu` 直接按最近手指坐标定位，并使用原版的 4 px 偏移和屏幕边界限制；触控菜单不再因虚拟光标距离而自动收起。当前/刚绘制的 `Window` 矩形与 PortUI UI 区域共同阻止菜单、建筑/动物面板、底栏按钮和 gizmo 的点击穿透到地图；包括材料选择菜单在内的原生菜单切换流程保持不变。在菜单外点按或长按会调用 `FloatMenu.Cancel()` 取消，且不会穿透到地图。
5. **精确实体选择**——默认开启。点击空格子时跳过 PortUI 的 5×5 / 28.8 px 搜索，停留在实际点击格。可用 `.pick` 文件强制切回 `port`。
6. **复选框修复**——吞掉移植层重复发送的第二次按下，避免复选框自己弹回。
7. **IME 文本恢复**——实验功能，默认关闭；启用后需要重启。精确字段匹配失败时，接受同窗口的一次输入法提交。
8. **建筑双击多选**——同一建筑 400 ms 内第二次点击会选中屏幕内同类建筑。
9. **旧版输入生命周期修复**——旧 `RwHost` 宿主上的鼠标键/按键释放。0.0.47 的 `WindowInputBridge.OnFocusChanged` 已在上游调用 `InputSystem.ResetAllInput`，因此相关开关显示 `N/A`。
10. **可选的诊断日志**——默认不创建、不打开、不写入任何日志文件。在设置中开启后，日志写到 `/data/data/com.ports1de.waylith/files/game/agenttouchfix.log`，并尽力镜像到 `/sdcard/Download/agenttouchfix.log`；两份文件都按 1 MB 轮转，关闭开关会立即关闭写入句柄。真正的启动补丁失败仍会在游戏错误控制台显示一次。

11. **幽灵设计工具条清理**——放置建筑蓝图后，直接落图路径（精准面板的“放置”按钮与待处理的地图点击）会绕过 `ContextualActionToolbar.Apply` 且从不取消工具条，使其保持 Active、拖框仍在屏幕上，产生“像另一根手指一直按着屏幕”的感觉。任何成功单格/多格落图后，模组会在工具条仍 Active 时取消它（`Cancel(deselect:false)`），同时保留设计器选中以维持连续放置。桌面端 inert；正常 Apply 路径本就会自清。

本模组不包含纹理/内存治理补丁、图标/字形修复或桌面版触控层；那些是独立问题或已被明确移除。

### 设置

游戏内设置界面自动跟随游戏语言，内置简体中文、英文和俄文翻译（其他语言回退英文），在简体中文下位于 **Mod settings → WTIO 统一触控修复**。按钮状态显示“开 / 关 / 不可用”，以下名称与游戏内一致：

| 设置项 | 状态 | 说明 |
|---|---|---|
| 触控界面防穿透 | 开 | 检查当前/刚绘制的 `Window` 与 PortUI UI 区域；丢弃同一次触控对应的地图命令 |
| 触控菜单定位与防误关闭 | 开 | 按最近手指坐标定位触控 `FloatMenu`；阻止虚拟光标距离造成误关闭 |
| 复选框交互修复 | 开 | 目标不存在时显示“不可用” |
| 实验性输入法文本恢复（需重启） | 关 | 需要重启；默认编译进程序集 |
| 提示框抑制 | 开 | Waylith 0.0.47 抑制提示框时不移动光标；旧 `RwHost` 保留 `park` 模式 |
| 多指手势 / 指针恢复 | 开 / 不可用 | 仅旧版 `RwHost`；0.0.47 的 `PortUI` 引擎没有托管调用方，因此显示“不可用” |
| 开发者工具触控 | 开 | 开发者工具触控和长按 |
| 建筑双击选择 | 开 | 400 ms 窗口 |
| 旧版鼠标按键释放 | 开 / 不可用 | 0.0.47 上为“不可用” |
| 精确实体选择 | 开 | 精确格子选择；写入 `agenttouchfix.pick=port` 可恢复移植层行为 |
| 旧版输入生命周期恢复 | 开 / 不可用 | 0.0.47 上为“不可用”，焦点失焦由上游重置 |
| 写入诊断日志（默认关闭） | 关 | 开启后才写轮转日志；关闭时不会创建或触碰诊断文件 |

高级启动文件位于 `/data/data/com.ports1de.waylith/files/game/`，只在启动时读取一次；`agenttouchfix.*` 文件名为了兼容旧版本而保留：

| 文件 | 取值 | 默认 | 作用 |
|---|---|---|---|
| `agenttouchfix.snap` | `auto` / `always` / `off` | `auto` | 开发者工具吸附 |
| `agenttouchfix.tips` | `park` / `suppress` / `off` | `park` | 提示框抑制模式；光标停车仅用于旧版 `RwHost` |
| `agenttouchfix.pick` | `exact` / `port` | `exact` | 精确选择覆盖 |
| `agenttouchfix.diag` | 文件存在 | 不存在 | 强制开启诊断日志，并把信息行镜像到游戏控制台（用于 CI/设备取证） |
| `agenttouchfix.notoggle` | 文件存在 | 不存在 | 关闭复选框修复（也支持 `AGENTTOUCHFIX_NOTOGGLE=1`） |

### 验证

- **`ci`：** 构建模组、运行 Harmony 通用前缀探针、菜单所有权策略测试、GUI 复选框/拖动逻辑测试、宿主静态断言，并运行 `contract-0047`：反编译真实 0.0.47 的 `PortUI.dll`、`RimWorld.dll`、`UnityStubs.dll` 和 `Assembly-CSharp.dll`，校验模组依赖的枚举、`FloatMenu` / `FloatMenuMap`、PortUI 输入屏障和签名。
- **`headless`：** 在 Linux 上组装真实托管宿主，使用 `ci/deps/` 中的真实 0.0.47 程序集（仅 CI 使用），显式创建 `agenttouchfix.diag` 以启用文件日志，在启用 `WTIO Unified Touch Fix` 的情况下启动，并检查模组身份、`TouchSignal` 解析、明确的指针恢复 `N/A` 标记、InputSystem 光标后端，以及 `WindowStack.WindowStackOnGUI`、`FloatMenu.DoWindowContents`、`FloatMenu.PreOptionChosen`、`MobileTouchInput.Process` 目标在游戏运行时的解析尝试。stock .NET 10 CoreCLR 的 MonoMod 没有 detour factory，因此会将该原因导致的 Harmony 失败识别为已知限制；实际补丁执行仍属于设备验证门槛。
- **发布前仍需完成：** 在真实 Android 设备上分别运行基础游戏、仅修复模组、仅诊断、修复+诊断以及正式模组组合；headless 对 Android 专属的 `WaylithClr` 注入/预补丁层使用了 no-op shim，因此该层不在 headless 覆盖范围内；验证冷启动、失焦、原生双指行为与 `N/A` 展示、提示框、选择、复选框、IME、原生崩溃/ANR，以及蓝图/材质/区域/折叠菜单的定位与防穿透、建筑/动物面板、底栏和 gizmo 交互。显式开启日志后，设备日志必须出现实际触发过的 `TouchSignal observed: <Name>` 行，以证明外部 `MobileTouchInput.Enqueue` 入口在真机上生效。无头宿主不能证明这些交互。

### 边界

- 主要支持 Waylith 0.0.47；旧 `RwHost` 构建保留兼容路径，但不是当前主要验证目标。
- 0.0.47 尚未实现双指后的剩余手指恢复；在出现真实可用的托管兼容入口前，该开关明确显示 `N/A`。
- 测量工具、经典触控模式、三指及以上手势未完整覆盖。
- 原生鼠标缓冲只有单槽，可能在托管代码看到前折叠按下/抬起事件。
- 在设备验收记录完成前，触控交互和设备生命周期结论仍属于未验证。

### 仓库结构

```text
ci/touchui/                   触控 UI / 菜单所有权纯逻辑及 CI 单测
mod/                         模组源码与工程（编译为 WTIOUnifiedTouchFix.dll）
ci/                          契约检查、无头宿主、DLL 下载与 CI 专用依赖
ci/deps/                      仅 headless 使用的真实 0.0.47 游戏程序集
.github/workflows/ci.yml      构建 + 契约 + 逻辑 + 宿主断言
.github/workflows/headless.yml 真实托管宿主启动（含模组加载门禁）
host/                        针对真实游戏程序集的静态断言
tests/HarmonyProbe/          Harmony 绑定探针
docs/                        历史加载/图标分析记录
BUILD.md                     当前构建与验证记录
```

### 许可

MIT，见 [LICENSE](LICENSE)。允许再分发和修改，但必须保留版权与许可声明。

---

<a id="lang-ru" name="lang-ru"></a>

## Русский

### Статус

- Целевая линия: Waylith 0.0.47; версия `1.27.4`.
- Постоянный workflow `ci` собирает мод, запускает логические проверки, статические проверки хоста и `contract-0047` по реальным DLL 0.0.47.
- Workflow `headless` загружает мод в реальном управляемом хосте и проверяет загрузку мода и разрешение целей. На штатном CoreCLR нет MonoMod detour, поэтому выполнение Harmony-патчей всё ещё требует устройства.
- Перед релизом обязательно тестирование на реальном Android-устройстве: результаты headless не доказывают поведение на устройстве.

### Пакет и установка

| Параметр | Значение |
|---|---|
| Мод | `WTIO Unified Touch Fix` |
| packageId | `sleepsheep.waylith.wtio` |
| Сборка | `WTIOUnifiedTouchFix.dll` |
| Цель | RimWorld 1.7, Waylith Android `0.0.47` (`com.ports1de.waylith`) |
| Версия | `1.27.4` |
| Лицензия | MIT ([LICENSE](LICENSE)) |

Распакуйте `WTIOUnifiedTouchFix.zip` в `Mods/`:

```text
Mods/WTIOUnifiedTouchFix/About/About.xml
Mods/WTIOUnifiedTouchFix/Assemblies/WTIOUnifiedTouchFix.dll
Mods/WTIOUnifiedTouchFix/Languages/<English|ChineseSimplified|Russian>/Keyed/WTIO_Unified.xml
```

Включите мод и перезапустите игру. Отключите исходный AgentTouchFix и отдельные WTIO-моды. Harmony 3 уже поставляется с игрой.

### Что исправлено

1. **Инструменты разработчика:** касание запускает выбранный инструмент, долгое нажатие снимает его, подавляется повторный запуск в том же кадре.
2. **Восстановление после двух пальцев (только старый `RwHost`):** старое ядро оставляет `state = Ignore` после `SecondUp`, поэтому мод сохраняет маркер и при следующем `Move` снова включает оставшийся палец как pan. В Waylith 0.0.47 в `PortUI.dll` есть неиспользуемая копия `Ports1de.TouchGestureEngine` без управляемых вызовов, а семантические сигналы поступают через `MobileTouchInput.Enqueue` из внешнего контура; патчить мёртвую копию было бы ложным исправлением, поэтому переключатель в 0.0.47 явно показывает `N/A`.
3. **Подавление подсказок:** подсказки подавляются по семантическому состоянию касания; перемещение остаётся подавленным, только неподвижное удержание 500 мс показывает подсказку. Waylith 0.0.47 не уводит виртуальный курсор за экран (это исключает появление рамки выделения из-за экрана); старый `RwHost` сохраняет опциональную парковку.
4. **Сенсорные меню и защита от проникновения ввода:** `FloatMenu`, открытый касанием, размещается по последней точке пальца с исходным смещением 4 px и ограничением экрана; автозакрытие по расстоянию курсора отключено. Проверка активных/недавних `Window` и областей PortUI не позволяет нажатиям на меню, Architect/Animals, нижнюю панель и gizmo повторяться на карте. Штатные переходы меню, включая открытие выбора материала, не изменяются; касание или удержание вне меню вызывает `FloatMenu.Cancel()` без проникновения на карту.
5. **Точный выбор:** по умолчанию пропускается поиск PortUI в радиусе 28,8 px; файл `.pick` может вернуть режим `port`.
6. **Флажки:** подавляется фантомное второе нажатие, из-за которого флажок отскакивал.
7. **IME:** экспериментальное восстановление текста, по умолчанию выключено; требуется перезапуск.
8. **Двойное нажатие по постройке:** выбор всех таких построек на экране в пределах 400 мс.
9. **Старые исправления жизненного цикла:** только для `RwHost`; в 0.0.47 соответствующие переключатели показывают `N/A`, так как `WindowInputBridge.OnFocusChanged` уже сбрасывает `InputSystem`.
10. **Диагностический журнал по выбору:** по умолчанию файл не создаётся, не открывается и не записывается. Включение в настройках пишет журналы с ротацией 1 МБ в `/data/data/com.ports1de.waylith/files/game/agenttouchfix.log` и пытается вести копию в `/sdcard/Download/agenttouchfix.log`; выключение сразу закрывает оба потока. Реальная ошибка установки патча при запуске всё равно один раз появляется в консоли ошибок RimWorld.

11. **Очистка «призрачной» панели назначения** — после постановки чертежа здания прямые пути постановки (кнопка «Установить» в точной панели и отложенное нажатие по карте) обходят `ContextualActionToolbar.Apply` и никогда не отменяют панель, оставляя её Active с рамкой перетаскивания — ощущение «как будто палец всё ещё давит на экран». После любого успешного назначения одной/нескольких клеток мод отменяет панель (`Cancel(deselect:false)`), пока она Active, сохраняя selection инструмента для непрерывного размещения. На ПК inert; обычный путь Apply сам очищается.

Мод не содержит патчей управления текстурной памятью, исправлений иконок/глифов или настольного слоя ввода.

### Настройки

Интерфейс настроек автоматически следует языку игры; включены английский, упрощённый китайский и русский переводы, а для остальных языков используется английский. В русской локали категория называется **Mod settings → WTIO — единое исправление сенсорного ввода**, кнопки показывают `Вкл` / `Выкл` / `Н/Д`. Доступны: `Исправление флажков`, `Экспериментальное восстановление текста IME (нужен перезапуск)`, `Подавление подсказок`, `Защита сенсорного интерфейса от проникновения ввода`, `Размещение сенсорных меню и защита от автозакрытия`, `Мультитач / восстановление указателя` (в 0.0.47 — `Н/Д`), `Инструменты разработчика`, `Двойное нажатие по постройкам`, `Старое освобождение кнопок мыши`, `Точный выбор объектов`, `Старое восстановление жизненного цикла` и `Запись диагностического журнала (по умолчанию выкл.)`.

Файлы в `/data/data/com.ports1de.waylith/files/game/`: `.snap` (`auto`/`always`/`off`), `.tips` (`park`/`suppress`/`off`), `.pick` (`exact`/`port`), `.diag`, `.notoggle`; они читаются один раз при запуске. `.diag` — явное принудительное включение журнала и зеркалирования в консоль для CI/диагностики на устройстве; обычный запуск без него и с выключенным переключателем не создаёт файл журнала.

### Проверка и ограничения

- `ci` проверяет сборку, Harmony-пробы, тест политики владения контекстным меню, логические тесты, статические утверждения и реальные контракты `PortUI`/`RimWorld`/`UnityStubs`/`Assembly-CSharp` для 0.0.47, включая `FloatMenu`/`FloatMenuMap` и входной барьер PortUI.
- `headless` использует реальные сборки 0.0.47 из `ci/deps/` (только для CI), явно создаёт `agenttouchfix.diag` для включения файлового журнала, загружает мод и проверяет стартовые маркеры, `TouchSignal`, явный маркер `N/A` для восстановления жестов и попытки разрешения целей `WindowStack.WindowStackOnGUI`, `FloatMenu.DoWindowContents`, `FloatMenu.PreOptionChosen` и `MobileTouchInput.Process`; на штатном CoreCLR ошибки Harmony detour классифицируются как известное ограничение. Для Android-only слоя `WaylithClr` используются документированные no-op shims из `ci/headlessshim/`, поэтому этот слой не проверяется headless.
- Перед релизом нужна проверка на Android-устройстве: базовый запуск, только мод, диагностика, комбинация и продакшн-набор модов; проверить фокус, нативное поведение двух пальцев и отображение `N/A`, подсказки, выбор, флажки, IME, отсутствие нативных падений и ANR, расположение и отсутствие проникновения для меню построек, материалов, зон и вложенных меню, а также панели Architect/Animals, нижнюю панель и gizmo. После явного включения журнала в журнале устройства должны быть строки `TouchSignal observed: <Name>` для реально выполненных сигналов, доказывающие работу внешнего входа `MobileTouchInput.Enqueue`. Реальное выполнение Harmony-патчей и Android-инъекций остаётся обязательным device gate.
- Восстановление после двух пальцев в 0.0.47 не реализовано; переключатель намеренно показывает `N/A`, пока не появится реальная управляемая точка подключения.
- Измерения, классическое сенсорное управление и жесты тремя и более пальцами покрыты не полностью. Ограничение одного слота нативного указателя сохраняется.

### Лицензия

MIT, см. [LICENSE](LICENSE). Распространение и производные работы разрешены при сохранении уведомления об авторских правах и лицензии.
