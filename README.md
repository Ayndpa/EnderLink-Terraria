# EnderLink：和朋友联机玩泰拉瑞亚

不用开服务器，不用端口映射，也不用加 Steam 好友。房主用游戏自带的“主持并开始游戏”进世界，把**房间号**发给朋友，朋友输入房间号就能进来。能直连就直连，连不上会自动走中继（Epic Online Services）。

- 原版泰拉瑞亚（Steam，Windows），1.4.6.2 测试通过。不改游戏文件和存档。
- 也有 **tModLoader 模组版**，Windows 和 macOS 都能用（见下面的 [tModLoader](#tmodloader)）。
- 面板直接用泰拉瑞亚自己的界面（和多人模式菜单同一套样式），跟随游戏语言（简体中文 / English）。
- 不需要 Epic 账号；朋友之间也不需要互加 Steam 好友。

## 下载

到 [Releases](https://github.com/Ayndpa/EnderLink-Terraria/releases/latest) 下载：

| 文件 | 用途 |
|---|---|
| `EnderLink.Terraria.exe` | 原版用的联机本体，房主和朋友用的是同一个文件 |
| `EnderLink.tmod` | tModLoader 用的模组 |

Minecraft Java 版和 Sunrise 版在另一个仓库：[Ayndpa/EnderLink](https://github.com/Ayndpa/EnderLink)（Sunrise 版在 [`sunrise` 分支](https://github.com/Ayndpa/EnderLink/tree/sunrise)）。

## 启动

不用安装。下载下来**双击 `EnderLink.Terraria.exe`** 就会启动泰拉瑞亚（Steam 要开着）。文件放在哪里都行，比如桌面或下载文件夹；泰拉瑞亚装在哪个盘也没关系，它会自己从 Steam 的游戏库里找到。

想恢复原版，直接从 Steam 启动泰拉瑞亚就行，EnderLink 不改任何游戏文件。

进游戏后主菜单左上角会显示 `EnderLink v… · Shift+F3`，按 **Shift+F3** 打开联机面板。

<details>
<summary>想在 Steam 里点“开始游戏”就带上 EnderLink？（可选）</summary>

Steam 库 → 右键泰拉瑞亚 → 属性 → 通用 → **启动选项**，填 `"EnderLink.Terraria.exe 的完整路径" %command%`。完整路径就是你放这个文件的位置：在文件上按住 Shift 右键 →“复制文件地址”，粘贴进去再在后面加上空格和 `%command%`，例如：

```
"C:\Users\你的用户名\Desktop\EnderLink.Terraria.exe" %command%
```

之后别再移动这个文件，否则 Steam 会启动失败；清空启动选项即可恢复原版。

</details>

## 开房（房主）

1. 主菜单 → **多人模式** → 选角色 → **主机** → 选世界 → **开始游戏**（就是原版的“主持并开始游戏”）。
2. 进入世界后会自动开房，屏幕下方弹出房间号。
3. 按 **Shift+F3** → **复制邀请**，发给朋友。

在面板里还可以：

- **设置房间密码**（4–16 位字母或数字，只影响之后加入的人）；
- **踢出**、**封禁**、**解封**玩家；
- **锁定房间**：不再接受新玩家，已经在里面的人不受影响；
- **更换房间号**：旧房间号立刻失效。

房主退出世界后房间自动关闭。

## 加入（朋友）

1. 在主菜单按 **Shift+F3**。
2. 点“房间号”填上房主发来的房间号；有密码就也填上。也可以先复制房主的邀请，再点 **粘贴邀请**，两个框会一起填好。
3. 点 **加入**。找到房间后会打开选角色的界面，选好角色就自动连进去。

有人加入、离开，或者被拒绝（比如密码错误、房间已锁定）时，屏幕上会弹出通知。

## 常见问题

**弹出“Windows 防火墙已阻止此应用的部分功能”？**
原版泰拉瑞亚进多人菜单时也会弹（它会搜索局域网里的服务器）。EnderLink 本身只用本机回环地址和对外连接，点“取消”也能正常联机；想在局域网里被别人直接搜到再点“允许”。

**一直显示“正在连接 EOS”？**
刚启动时要先连上联机服务，网络慢的时候可能要等十几秒到一分钟。这时可以先把房间号填好并点加入，连上之后会自动查找。如果一直连不上，把日志发给房主或开发者：
`%LOCALAPPDATA%\enderlink\terraria\<版本>\bridge.log`（还有同目录下的 `game.log`）。

**提示“EnderLink 版本不一致”？**
房主和所有玩家必须用同一个版本的 EnderLink（版本号显示在面板最下面）。

**能和用原版“通过 IP 加入”“通过 Steam 加入”的人一起玩吗？**
可以。EnderLink 不改游戏的联机方式，房主的世界照样接受 Steam 好友和 IP 连接。

**支持 tModLoader 吗？**
支持，用模组版，见下面的 [tModLoader](#tmodloader)。

## tModLoader

tModLoader 版是一个普通模组，不需要 `EnderLink.Terraria.exe`：

1. 把 `EnderLink.tmod` 放进 tModLoader 的模组文件夹，在“模组”菜单里启用：
   - Windows：`文档\My Games\Terraria\tModLoader\Mods`
   - macOS：`~/Library/Application Support/Terraria/tModLoader/Mods`
2. 开房、加入和原版一样：房主“主持并开始游戏”，朋友在主菜单按 **Shift+F3** 填房间号。

- **仅客户端**：只有用房间号联机的人需要装，服务器不要求装；装了它照样能进别的 tModLoader 服务器。
- 房主开了别的模组，朋友加入时 tModLoader 会照常下载并重载模组，再自动连进去。
- tModLoader 玩家和原版玩家本来就不能一起玩：互相输入房间号时会提示对方是 tModLoader / 原版。
- **Windows 和 macOS 可以互相联机**（同一个 `.tmod`，Apple 芯片和 Intel Mac 都支持）。Linux 暂不支持。
- 日志：Windows 在 `%LOCALAPPDATA%\enderlink\tmodloader\<版本>\`，macOS 在 `~/Library/Application Support/enderlink/tmodloader/<版本>/`。

**macOS 弹出“enderlink-bridge 想要访问钥匙串”？**
第一次联机时 EOS 要在钥匙串里保存本机的匿名身份，点 **始终允许**（可能要输入 Mac 的登录密码）。不点的话会一直显示“正在连接”。更新 EnderLink 版本后可能会再问一次。

**输入房间号时打出来的是中文？**
Windows 上不会：房间号和密码的输入框打开时会暂时关掉输入法，直接打字母就行。macOS 上请先切到英文输入法再输入。

## 开发

构建方法和实现细节见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)。

## 许可

[MIT](LICENSE)。本项目与 Re-Logic、Epic Games、Valve 无关。
