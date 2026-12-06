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
| `src/Link.cs` | 游戏这一侧的逻辑：快捷键、上报房主状态、加入流程、输入法、绘制通知 |
| `src/Panel.cs` | Shift+F3 面板（Terraria 自己的 `UIState`） |
| `src/Toasts.cs` | 通知（仿游戏内成就 / 加入请求弹窗） |
| `src/Bridge.cs`、`BridgeState.cs` | 原生桥子进程和它的行协议 |
| `src/ExitGuard.cs` | 退出兜底：游戏窗口关闭或触发 Exiting 后，最多 8 秒内结束进程；游戏 Main 返回后启动器直接 `Environment.Exit`。日志写在 `game.log` |
| `src/Lang.cs` | 中英文文本 |
| `native/src` | 原生桥 `enderlink-bridge.exe`（x64）：EOS 登录、大厅、P2P 隧道。由 Minecraft 版的 `mc_eos_bridge` 改来：去掉 JNI 和局域网广播，改成独立进程 + stdin/stdout |
| `tml/EnderLink` | tModLoader 模组：`EnderLinkMod.cs` 代替启动器（`Program` / `Boot` / `ExitGuard`），其余游戏侧代码和原版共用（见下面的 [tModLoader 模组](#tmodloader-模组)） |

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

## tModLoader 模组

tModLoader 是 .NET 8 / 64 位 / FNA，游戏代码基于 **Terraria 1.4.4**，原版启动器（net48 x86，AppDomain）拉不起它，所以做成普通模组。`tml/EnderLink/EnderLink.csproj` 链接 `src/` 里的 `Bridge`、`BridgeState`、`Lang`、`Link`、`Panel`、`Toasts`，并定义 `TML`；和 1.4.6 不一样的地方都在 `#if TML` 里：

| 1.4.6（原版） | 1.4.4（tML） |
|---|---|
| `Netplay.IsHostAndPlay` | 没有；看 `Main.menuServer`（只有菜单里的“主持”会设成 true，“加入”会清掉）。不能看 `Main.tServer`：玩家出生时 `ReleaseHostAndPlayProcess` 会把它置空 |
| `Main._pendingCharacterSelect = () => …` | 非 public，类型是 `Main.OnPlayerSelected(PlayerFileData)`，反射 + `Delegate.CreateDelegate` |
| `SelectPlayer` 先 `SetAsActive` 再回调 | 直接回调、不激活角色；回调里要自己 `player.SetAsActive()`，否则连上后 `PlayerLoader.CopyClientState` 空引用崩溃 |
| `Main.LocalModeServer` / `ServerHasRemoteIP` / `ServerHasPassword` | 没有，不设（127.0.0.1:端口 可能会出现在最近服务器列表里） |
| `UIVirtualKeyboard(…, maxLength)` | 没有长度参数，调用方自己截断 |
| `IngameFancyUI.Close(silent)` | `Close()` |
| `SoundEngine.PlaySound(10)` | `SoundID.MenuOpen` 等 `SoundStyle`（`Link.Sound`） |
| `IHaveBackButtonCommand` | 还要实现 `PreviousUIState` |
| `Window.Handle` 是 HWND（XNA） | FNA 的是 SDL 窗口；输入法开关用主线程的 `GetActiveWindow()` |

- **入口**：`EnderLinkMod.Load` 把 `payload/` 里的原生桥、EOS SDK 释放到 `%LOCALAPPDATA%\enderlink\tmodloader\<版本>\`，然后和原版一样 `Link.Attach()`（订阅 `Main.OnTickForThirdPartySoftwareOnly` / `OnPostDraw`）。`Unload` 时必须全部退订，否则旧程序集卸载不掉、新旧两份同时在跑。
- **`side = Client`**：服务器不要求客户端装这个模组，客户端装着它也能进任何服务器。主持并开始游戏的服务器进程（`Main.dedServ`）里什么都不做。
- **模组重载时保住原生桥**：加入的服务器开着别的模组时，tML 会下载、**重载所有模组（包括 EnderLink）**，期间和服务器的 TCP 连接不断开（`ModNet.NetReload`），而这条连接就走在原生桥的隧道上。所以这时（反射读 `ModNet.NetReloadActive`）`Unload` 不停原生桥，而是把它交给下一份模组：`Bridge.Stash` 用 `AppDomain.SetData` 只存框架类型（`Process`、stdin 的 `StreamWriter`、stdout 的 `StreamReader`、正在等的 `ReadLineAsync` 任务、版本、最后一条面板状态），新的一份在 `Bridge.Start` 里接手（版本不同就关掉旧的重开）。为此 stdout 改成了主线程每帧轮询一个 `ReadLineAsync`，不再有跑着我们代码的读线程（它会把旧程序集钉在内存里）。原版也用同样的读法。
- **原版 / tML 房间分开**：模组发 `cfg flavor=tml`，原生桥的房间版本（`RoomVersion()`，大厅 `ver` 属性和隧道握手里都用它）变成 `<版本>-tml`（如 `0.2.0-tml`）。两边能找到对方的房间，但会像版本不一致一样被拒绝，提示里写明对方是 tModLoader 还是原版（`Lang.VersionPair`）。
- tML 的代码分析器不允许和 Terraria 类型同名的类，所以游戏侧主类叫 `Link`（原来是 `Mod`），`BridgeState.Player` 改名为 `Peer`。
- **macOS**：tML 是 .NET 8 + FNA，本身跨平台，C# 部分（IL）不用改；只有原生部分要分平台。`.tmod` 里同时带两套：`enderlink-bridge.exe` + `EOSSDK-Win64-Shipping.dll`，以及 `enderlink-bridge`（arm64 + x86_64 universal，最低 macOS 12，和 .NET 8 一致）+ `libEOSSDK-Mac-Shipping.dylib`。`Boot.NativeFiles()` 按系统只释放本平台那两个（macOS 上放在 `~/Library/Application Support/enderlink/tmodloader/<版本>/`，释放后 `chmod 755`），`Bridge.ExeName` 选可执行文件名。只在 Windows 上做的：job object（macOS 上靠 stdin 关闭让原生桥退出）、输入法开关（imm32）。原生代码本来就有 `platform.h`（和 Minecraft 版同源），macOS 上额外忽略 `SIGPIPE`。**macOS 的主线程必须空出来跑 run loop**：EOS SDK 在主派发队列上完成钥匙串访问，HTTP（`NSURLConnection`）挂在主线程的 run loop 上；主线程阻塞在读 stdin 时登录永远不返回、也不报错。所以 macOS 上读 stdin 放到子线程（读完由它 `_exit`），主线程 `CFRunLoopRun()`（`dispatch_main()` 只处理派发队列，不够）。Minecraft 版在 JVM 里，主线程本来就在跑 AppKit 事件循环，所以没遇到。Linux 不支持（`Boot` 抛 `PlatformNotSupportedException`，面板显示联机组件没在运行）；EOS SDK 有 Linux 版，需要的话照 macOS 的做法加。
- **macOS 钥匙串**：EOS 的设备 ID 存在钥匙串里，第一次 `EOS_Connect_CreateDeviceId` 会弹系统对话框，用户点“允许”之前这个调用一直不返回。所以 `main` 退出时只等 EOS 线程 10 秒，等不到就直接 `_exit`，否则游戏关了原生桥还挂着（和 Minecraft 版 `nativeStop` 的做法一样）。原生桥是 ad-hoc 签名，钥匙串按程序的哈希记“始终允许”，**每次重新编译（也就是每个新版本）都会再问一次**。ssh 会话里没有解锁的钥匙串，直接报 `EOS_UnexpectedError`；在 Mac 上测要从图形会话里启动（例如 `open xxx.command`）。登录各步骤会写进 `bridge.log`（`login: …`），`ENDERLINK_EOS_LOG=verbose` 打开 EOS 自己的详细日志。

## 构建

需要：VS 2022 Build Tools（C++ x64）、.NET SDK 8+（.NET Framework 4.8 引用程序集从 NuGet 取）、EOS C SDK、EOS 凭据；原版要 Steam 版泰拉瑞亚，模组要 Steam 版 tModLoader。

1. EOS SDK：解压到 `third_party/eos/SDK`（或者用 `-EosSdk` 指定；默认也会找 `../Minecraft/third_party/eos/SDK`）。
2. 把 `eos.example.properties` 复制为 `eos.local.properties`（已被 git 忽略），填入 product / sandbox / deployment / client id 和 secret。可以和 Minecraft 版用同一个 EOS 产品（Live 沙盒，客户端策略允许 Lobbies）。
3. `.\build.ps1`（找不到游戏时用 `-TerrariaDir` / `-TmlDir` 指定），产物是 `out\EnderLink.Terraria.exe` 和 `out\EnderLink.tmod`。`-Target vanilla` / `-Target tml` 只构建其中一个；默认两个都试，找不到哪个游戏就跳过哪个。

构建脚本会：编译 x64 原生桥 → 从 `Terraria.exe` 的内嵌资源里取出 `ReLogic.dll` 作为编译期引用 → `dotnet build`（引用 `Terraria.exe`、`ReLogic.dll` 和 GAC 里的 XNA，均不复制）→ 把原生桥、`EOSSDK-Win64-Shipping.dll`、`eos.properties` 嵌进 exe。运行时它们被释放到 `%LOCALAPPDATA%\enderlink\terraria\<版本>\`，日志 `bridge.log`（原生桥）和 `game.log`（游戏这一侧）也在那里。

模组部分：把原生桥、EOS SDK、`eos.properties` 复制到 `tml/EnderLink/payload/`（已被 git 忽略），再加上 macOS 版（见下）→ `dotnet build tml/EnderLink/EnderLink.csproj`。`tMLMod.targets` 负责引用 tModLoader，编译后调用 `dotnet tModLoader.dll -server -build` 打包，`.tmod` 写进 tModLoader 的 `Mods` 文件夹，再复制一份到 `out\`。

**macOS 原生桥**只能在 Mac 上编（需要 Xcode 命令行工具）：`.\build.ps1 -MacHost 用户@Mac地址` 会把 `native/src`、`native/build-mac.sh` 和 EOS SDK 的头文件、`libEOSSDK-Mac-Shipping.dylib` 通过 ssh（要配好免密登录）传到 Mac 的 `~/enderlink-terraria-build`，运行 `sh native/build-mac.sh`，再把结果取回 `out\mac\`，并记下这次用的 `native/src` 的哈希（`out\mac\source.txt`）。不加 `-MacHost` 时：`out\mac` 和当前 `native/src` 对得上就直接用，对不上或者没有就警告，打出来的 `.tmod` 只支持 Windows（不会带上旧的 macOS 原生桥）。**改了 `native/src`（包括改版本号）后发布前必须带 `-MacHost` 重新构建。** `.sh` 在 `.gitattributes` 里固定为 LF。

**版本号**：`native/src/version.h` 的 `kVersion`、`src/Program.cs` 的 `Version`、`tml/EnderLink/build.txt` 的 `version` 必须一致，每次发布都要改（`build.ps1` 会检查）。

## 配置

环境变量 `ENDERLINK_<KEY>`（启动器会转给原生桥）：

| key | 默认值 | 说明 |
|---|---|---|
| `room_code` | 随机 | 固定自己的房间号 |
| `room_password` | 无 | 开房时就设置的房间密码 |
| `join` | – | 启动时就去查找的房间号（逗号分隔，不自动连接） |
| `auto_join` | 1 | 找到房间后自动打开选角色界面 |
| `host_port` / `host_motd` | – | 固定分享某个 TCP 端口（例如本机的 TerrariaServer） |
| `eos_log` | – | `info` / `verbose`：EOS SDK 自己的日志级别（排查连不上时用，写进 `bridge.log`） |
| `debug_new_device` | 0 | **仅测试用**：删除并重建本机的 EOS 设备 ID，让同一台电脑上的两个游戏拿到不同的身份（会让本机之前的匿名身份作废，Minecraft 版也受影响） |

`ENDERLINK_DEBUG_AUTO_PLAYER`（游戏这一侧读，不转给原生桥）：**仅测试用**，自动加入打开选角色界面时直接选名字是这个值的角色（`1` = 第一个）。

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

## 已测 tModLoader（2026-12-06，tModLoader v2026.10.3.1 Steam）

同机两个实例（`-tmlsavedirectory` 各一个，第二个 `ENDERLINK_DEBUG_NEW_DEVICE=1`），房主多开一个 `side = Both` 的空模组，逼加入方走“下载模组 → 重载”：

- 专用服务器（`-server`）不加载 EnderLink；主菜单角落的 EnderLink 入口正常显示。
- 主持并开始游戏后自动开房（房间版本 `0.1.0-tml`）。
- 加入方用房间号找到房间 → 经 EOS P2P（直连）连上 → tML 提示服务器有别的模组 → 下载并继续 → **卸载、重载全部模组，原生桥没有重启**（`bridge.log` 里没有第二次 EOS 登录，隧道一直在）→ `Reload complete, joining` → 进入房主的世界，双方小地图上都能看到对方。
- 实测修掉两个只在 1.4.4 出现的问题：房主识别（`Main.tServer` 出生后被置空，改看 `menuServer`）、加入时 `CopyClientState` 崩溃（`SelectPlayer` 不激活角色）。
- 新路径下的 `enderlink-bridge.exe` 第一次运行时 Windows 防火墙会弹窗；不点“允许”也能直连出去，但会影响入站。

未测（tML）：两台电脑 / 中继路线、房主面板（玩家列表、踢人）、英文界面。

**macOS（2026-12-06，macOS 26.7，Apple 芯片）**：Mac 上没有 tModLoader，用脚本按同样的行协议扮演游戏这一侧，驱动 Mac 版原生桥：钥匙串授权后登录 EOS → 用房间号找到 Windows 上 tML 房主的房间 → EOS P2P 直连 → 经隧道发泰拉瑞亚握手包，Windows 上的 tML 服务器回了“版本不同”的踢出包（说明双向都通）→ stdin 关闭后正常退出；卡在钥匙串对话框时关闭 stdin，约 12 秒后强制退出。实测修掉：主线程不跑 run loop 时登录永远不返回。未测：Mac 上真实的 tModLoader（模组里选文件、`chmod`、启动原生桥这几处 C# 只在 Windows 上编译过）、Intel Mac（universal 里的 x86_64 部分）、Mac 当房主。

## TODO

- 在原版“多人模式”页面里加一个 EnderLink 入口按钮，不只靠 Shift+F3
- tModLoader 模组：两台电脑实测；房主面板的玩家列表、踢人；发布到创意工坊前确认它接受包含 `.exe` 的模组（不接受的话把原生桥编成 DLL，在 64 位的 tML 进程里直接加载）；加 `icon.png`；tML 移植到 1.4.5 / 1.4.6 后去掉 `#if TML` 里的大部分差异
- 支持 Linux / macOS（FNA 版是 64 位，可以直接加载 EOS SDK）
