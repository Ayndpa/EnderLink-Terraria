# 开发说明

玩家用法见 [README](../README.md)。这里记录构建方法和实现细节。和 Minecraft 版（`../Minecraft`，`eos` 分支）共用同一套 EOS 隧道协议思路，但两边的房间互不相通（不同的 P2P socket、大厅 bucket 和房间号哈希前缀）。

## 原理

```mermaid
flowchart LR
    subgraph 好友电脑
        FT["好友的 Terraria<br/>（连 127.0.0.1:随机端口）"]
        FB["enderlink-bridge.exe<br/>本机监听端口"]
    end
    subgraph Epic["Epic Online Services"]
        LOBBY[("Lobby<br/>SHA-256(房间号) → 房主 ProductUserId")]
        P2P{{"P2P<br/>直连 / 中继"}}
    end
    subgraph 房主电脑
        HB["enderlink-bridge.exe"]
        HS["TerrariaServer.exe<br/>（主持并开始游戏）127.0.0.1:7777"]
    end
    FT -- TCP --> FB
    FB -. 用房间号查找 .-> LOBBY
    HB -. 开房时创建 .-> LOBBY
    FB <-->|隧道| P2P
    P2P <-->|隧道| HB
    HB -- "TCP（源地址 127.x.y.z）" --> HS
```

| 部分 | 作用 |
|---|---|
| `src/Program.cs` | 启动器（x86，.NET Framework 4.8）：找到 Terraria.exe，释放原生桥，在新的 AppDomain 里**原样**运行 Terraria |
| `src/Boot.cs` | 在 Terraria 的 AppDomain 里、游戏启动前运行：装程序集解析器，订阅一个事件 |
| `src/Mod.cs` | 游戏这一侧的逻辑：快捷键、上报房主状态、加入流程、输入法、绘制通知 |
| `src/Panel.cs` | Shift+F3 面板（Terraria 自己的 `UIState`） |
| `src/Toasts.cs` | 通知（仿游戏内成就 / 加入请求弹窗） |
| `src/Bridge.cs`、`BridgeState.cs` | 原生桥子进程和它的行协议 |
| `src/ExitGuard.cs` | 退出兜底：游戏窗口关闭或触发 Exiting 后，最多 8 秒内结束进程；游戏 Main 返回后启动器直接 `Environment.Exit`。日志写在 `game.log` |
| `src/Lang.cs` | 中英文文本 |
| `native/src` | 原生桥 `enderlink-bridge.exe`（x64）：EOS 登录、大厅、P2P 隧道。由 Minecraft 版的 `mc_eos_bridge` 改来：去掉 JNI 和局域网广播，改成独立进程 + stdin/stdout |

### 为什么原生桥是单独的进程

Terraria（XNA）是 **32 位**程序，而 EOS SDK 1.20 只提供 64 位 Windows 库，32 位进程加载不了。所以 EOS 跑在单独的 64 位进程里，游戏只和它交换控制消息；游戏数据走 `游戏 ⇄ 127.0.0.1 TCP ⇄ 原生桥 ⇄ EOS P2P`，本来就不经过游戏进程。

子进程放进一个 `KILL_ON_JOB_CLOSE` 的 Job 对象，游戏崩溃也会一起退出；正常退出时 stdin 关闭，原生桥先删掉大厅再退出。

行协议（见 `native/src/main.cpp`）：每行一条，字段用 `\t` 分隔，字段内的 `\\ \t \n` 转义。

| 方向 | 消息 |
|---|---|
| 游戏 → 桥 | `cfg key=value`…、`start`，之后是命令：`identity 角色名`、`host 端口 世界名`（房主在世界里时每秒一次）、`unhost`、`join 房间号 [密码]`、`pw 密码`、`lock 0/1`、`newcode`、`kick/ban/unban <ProductUserId>` |
| 桥 → 游戏 | `V 版本`、`L 日志`、`S 面板状态`（`key\tvalue` 多行）、`E 类型 标题 正文`（通知，文字是 `@key\x1f参数` 由游戏翻译）、`J 端口 标题`（要加入的房间找到了） |

### 怎么挂进游戏（不改游戏文件，不用 Harmony）

1. 启动器 `CreateDomain`，`ApplicationBase` 设为游戏目录，然后 `ExecuteAssemblyByName("Terraria")`：对游戏来说入口程序集仍是 Terraria，`Content/`、原生 DLL、`steam_appid.txt` 都照常找到，Steam 正常初始化。
2. 在那之前，`Boot` 被加载进这个 AppDomain：
   - 先装一个和 `WindowsLaunch.Main` 一样的 `AssemblyResolve`（ReLogic、Steamworks.NET 等都是 Terraria.exe 的内嵌资源），并缓存，保证全程只有一份 ReLogic；
   - 订阅 `LanguageManager.Instance.OnLanguageChanged`。`Program.RunGame` 做的第一件事就是 `SetLanguage`，那时 `Program.SavePath` 已经设好（`Main` 的静态字段要用），我们在这里订阅 `Main` 自带的扩展点 `OnTickForThirdPartySoftwareOnly`（每次 Update，主菜单和游戏内都有）和 `OnPostDraw`。
3. 启动器还会清掉 `NoDefaultCurrentDirectoryInExePath`：主持并开始游戏用相对路径启动 `TerrariaServer.exe`，原版 Terraria.exe 靠“程序所在目录”找到它，我们只能靠当前目录，而这个变量会让 Windows 跳过当前目录。

### 面板：用游戏自己的界面

Minecraft 版自己画面板，是因为低版本有混淆、不同版本差异大；Terraria 的程序集没有混淆，直接编译期引用 `Terraria.exe`，面板就是一个普通的 `UIState`：

- 主菜单里和其他多人页面一样：`menuMode = 888` + `Main.MenuUI.SetState(panel)`；关掉时恢复之前的 `menuMode` / 页面。
- 游戏内和成就、表情页面一样：`IngameFancyUI.OpenUIState(panel)`，Esc 由游戏自己处理。
- 布局、颜色照抄 `UIMultiplayerConnectOptions`：标题页签、深蓝 `UIPanel` + `UIList` + `UIScrollbar`、底部两个大按钮；数值行用角色创建界面的 `CategoryPanel` 贴图；文字输入直接用游戏的 `UIVirtualKeyboard`（就是输 IP / 端口 / 密码的那个界面）。
- 主菜单里 Esc / 手柄返回键走游戏的 `UILinkPointNavigator.Shortcuts.BackButtonCommand`：面板每帧设成 7，并实现 `IHaveBackButtonCommand`，和原版多人页面一致。
- 通知用 `Utils.DrawInvBG` + `Utils.DrawBorderString`，和游戏的成就 / 加入请求弹窗同一个样式；在 `OnPostDraw` 里画，所以主菜单也能看到（游戏内在底部，主菜单在顶部，避开底部按钮）。

**输入法**：ReLogic 的 `IImeService.Disable()` 会连普通字符也一起拦掉，所以没法用它；房间号 / 密码输入框打开时改为 `ImmAssociateContext(hwnd, NULL)` 暂时摘掉窗口的输入法上下文（每帧检查，游戏重新获得焦点时会挂回去），关闭后还原。

### 房主

`!Main.gameMenu && Main.netMode == 1 && Netplay.IsHostAndPlay && Netplay.Connection.IsActive` 时每秒发 `host <Netplay.ListenPort> <Main.worldName>`；原生桥 6 秒没收到就关房。也可以用 `ENDERLINK_HOST_PORT` 固定分享某个端口（例如本机的专用服务器）。

**为什么要从 127.x.y.z 连**：主持并开始游戏的 `TerrariaServer.exe` 带 `-autoshutdown`，它把来自 `127.0.0.1` 的玩家当作“房主”（`TcpAddress.IsLocalHost()`），只要还有这样的玩家就不关服。隧道如果也从 127.0.0.1 连，房主退出后服务器会继续跑。所以原生桥每条隧道先 `bind` 到 `127.<64..191>.x.y`（由 ProductUserId 算出，每个玩家固定、互不相同），服务器日志和 IP 封禁也能区分玩家。

**角色名**：隧道建立时客户端报上自己的角色名；房主端再从客户端发出的第一个 `PlayerInfo`（消息 4：`u8 槽位, u8 皮肤, u8 声音, f32 音高, u8 发型, string 名字…`）里读出实际进游戏的角色名，“加入了你的世界”的通知等它读到再弹。

### 加入

面板发 `join 房间号 [密码]`；原生桥找到房间后回 `J 端口`。游戏在主菜单时就走和原版“多人模式 → 加入”一样的流程：`Main.menuMultiplayer = true`，`Main._pendingCharacterSelect = 连接`，`menuMode = 1` 打开选角色界面；选好角色后 `Netplay.SetRemoteIP("127.0.0.1")`、`ListenPort = 端口`、`Main.StartClientGameplay()`。连 127.0.0.1 时游戏只走 TCP（不会再开 GNS/UDP 的那条连接）；`LocalModeServer = true`，不会把这个随机端口记进最近服务器列表。正在别的世界里时只弹提示，回到主菜单后再自动加入（2 分钟内有效）。

## 构建

需要：VS 2022 Build Tools（C++ x64）、.NET SDK 6+（.NET Framework 4.8 引用程序集从 NuGet 取）、Steam 版泰拉瑞亚、EOS C SDK、EOS 凭据。

1. EOS SDK：解压到 `third_party/eos/SDK`（或者用 `-EosSdk` 指定；默认也会找 `../Minecraft/third_party/eos/SDK`）。
2. 把 `eos.example.properties` 复制为 `eos.local.properties`（已被 git 忽略），填入 product / sandbox / deployment / client id 和 secret。可以和 Minecraft 版用同一个 EOS 产品（Live 沙盒，客户端策略允许 Lobbies）。
3. `.\build.ps1`（找不到游戏时用 `-TerrariaDir` 指定），产物是 `out\EnderLink.Terraria.exe`。

构建脚本会：编译 x64 原生桥 → 从 `Terraria.exe` 的内嵌资源里取出 `ReLogic.dll` 作为编译期引用 → `dotnet build`（引用 `Terraria.exe`、`ReLogic.dll` 和 GAC 里的 XNA，均不复制）→ 把原生桥、`EOSSDK-Win64-Shipping.dll`、`eos.properties` 嵌进 exe。运行时它们被释放到 `%LOCALAPPDATA%\enderlink\terraria\<版本>\`，日志 `bridge.log`（原生桥）和 `game.log`（游戏这一侧）也在那里。

**版本号**：`native/src/version.h` 的 `kVersion` 和 `src/Program.cs` 的 `Version` 必须一致，每次发布都要改。

## 配置

环境变量 `ENDERLINK_<KEY>`（启动器会转给原生桥）：

| key | 默认值 | 说明 |
|---|---|---|
| `room_code` | 随机 | 固定自己的房间号 |
| `room_password` | 无 | 开房时就设置的房间密码 |
| `join` | – | 启动时就去查找的房间号（逗号分隔，不自动连接） |
| `auto_join` | 1 | 找到房间后自动打开选角色界面 |
| `host_port` / `host_motd` | – | 固定分享某个 TCP 端口（例如本机的 TerrariaServer） |
| `debug_new_device` | 0 | **仅测试用**：删除并重建本机的 EOS 设备 ID，让同一台电脑上的两个游戏拿到不同的身份（会让本机之前的匿名身份作废，Minecraft 版也受影响） |

往 `%LOCALAPPDATA%\enderlink\terraria\join.request` 写一行 `房间号 [密码]`，正在运行的游戏就会去加入。

## 测试方法（一台电脑）

两个实例各用一个存档目录，避免动到自己的角色和世界；第二个实例换一个 EOS 身份：

```powershell
.\out\EnderLink.Terraria.exe "<游戏目录>\Terraria.exe" -savedirectory D:\tmp\saveA
$env:ENDERLINK_DEBUG_NEW_DEVICE = 1; .\out\EnderLink.Terraria.exe "<游戏目录>\Terraria.exe" -savedirectory D:\tmp\saveB
```

在两个存档目录的 `config.json` 里把 `WindowBorderless` 改成 `false`、分辨率调小，方便并排。

## 已测（2026-12-03，Terraria 1.4.6.2 Steam）

- 启动器拉起原版游戏，Steam 正常；主菜单、游戏内面板和通知；中文输入法开着也能直接输入房间号。
- 主持并开始游戏后自动开房；同机第二个 EOS 身份用房间号找到房间 → 选角色 → 经 EOS P2P（直连）进入世界。
- 房主面板看到玩家和连接方式；踢出后对方断开并收到“你被房主踢出了”，房主收到离开 / 已踢出通知；被踢后可以重新加入。
- 服务器看到的地址：房主自己 `127.0.0.1`，隧道玩家 `127.88.73.234`（不会被当成房主）。

未测：两台电脑 / 中继路线、密码和锁定的拒绝路径、房主正常退出时服务器自动关闭（地址已验证，流程没走一遍）、英文界面。

## TODO

- 在原版“多人模式”页面里加一个 EnderLink 入口按钮，不只靠 Shift+F3
- 支持 tModLoader（作为普通模组）
- 支持 Linux / macOS（FNA 版是 64 位，可以直接加载 EOS SDK）
